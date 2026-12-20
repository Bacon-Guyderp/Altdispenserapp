/*
 * citro3d renderer: lightmapped world, brush entities, simple engine-drawn
 * shapes, and see-through portals (stencil + user clip plane).
 */
#include <3ds.h>
#include <citro3d.h>
#include <stdlib.h>
#include "render.h"
#include "../core/vtf.h"
#include "world_shbin.h"

#define CLEAR_COLOR 0x0E1114FF
#define DISPLAY_TRANSFER_FLAGS                                                                    \
    (GX_TRANSFER_FLIP_VERT(0) | GX_TRANSFER_OUT_TILED(0) | GX_TRANSFER_RAW_COPY(0) |              \
     GX_TRANSFER_IN_FORMAT(GX_TRANSFER_FMT_RGBA8) | GX_TRANSFER_OUT_FORMAT(GX_TRANSFER_FMT_RGB8) | \
     GX_TRANSFER_SCALING(GX_TRANSFER_SCALE_NO))

#define SHAPE_CAP 12288 /* vertices per frame half */

render_settings g_render_settings = { { 0x20D0C0, 0xE040B0 }, 62.0f };
bool g_clip_flip = false;

static C3D_RenderTarget *s_top;
static DVLB_s *s_dvlb;
static shaderProgram_s s_prog;
static int u_proj, u_mv, u_tint;
static C3D_Tex *s_tex, *s_lm;
static u32 s_ntex, s_nlm;
static const world *s_w;
static whm_vertex *s_shapes;
static u32 s_shape_base, s_shape_n;
static int s_frame;

typedef enum { BUF_NONE, BUF_WORLD, BUF_SHAPES } bufsel;
static bufsel s_buf;
static enum { ENV_NONE, ENV_WORLD, ENV_FLAT } s_env;
static int s_bound_tex = -1, s_bound_lm = -1;

static C3D_Mtx s_proj, s_proj_far;
static mat4 s_projm;

/* ------------------------------------------------------------------------ */

static void to_c3d(const mat4 *m, C3D_Mtx *o)
{
    for (int i = 0; i < 4; i++) {
        o->r[i].x = m->m[i * 4 + 0];
        o->r[i].y = m->m[i * 4 + 1];
        o->r[i].z = m->m[i * 4 + 2];
        o->r[i].w = m->m[i * 4 + 3];
    }
}

static void from_c3d(const C3D_Mtx *c, mat4 *o)
{
    for (int i = 0; i < 4; i++) {
        o->m[i * 4 + 0] = c->r[i].x;
        o->m[i * 4 + 1] = c->r[i].y;
        o->m[i * 4 + 2] = c->r[i].z;
        o->m[i * 4 + 3] = c->r[i].w;
    }
}

static void view_matrix(mat4 *v, vec3 e, vec3 f, vec3 l, vec3 u)
{
    float *m = v->m;
    m[0] = -l.x; m[1] = -l.y; m[2] = -l.z; m[3] = v3_dot(l, e);
    m[4] = u.x;  m[5] = u.y;  m[6] = u.z;  m[7] = -v3_dot(u, e);
    m[8] = -f.x; m[9] = -f.y; m[10] = -f.z; m[11] = v3_dot(f, e);
    m[12] = 0; m[13] = 0; m[14] = 0; m[15] = 1;
}

static void set_tint(float r, float g, float b, float a)
{
    C3D_FVUnifSet(GPU_VERTEX_SHADER, u_tint, r, g, b, a);
}

static void set_tint_rgb(u32 rgb, float a, float scale)
{
    set_tint(((rgb >> 16) & 255) / 255.0f * scale, ((rgb >> 8) & 255) / 255.0f * scale, (rgb & 255) / 255.0f * scale, a);
}

static void use_buffer(bufsel b)
{
    if (s_buf == b) return;
    s_buf = b;
    C3D_BufInfo *bi = C3D_GetBufInfo();
    BufInfo_Init(bi);
    BufInfo_Add(bi, b == BUF_WORLD ? (void *)s_w->verts : (void *)s_shapes, sizeof(whm_vertex), 3, 0x210);
}

static void use_env(int mode)
{
    if (s_env == mode) return;
    s_env = mode;
    C3D_TexEnv *e0 = C3D_GetTexEnv(0), *e1 = C3D_GetTexEnv(1);
    C3D_TexEnvInit(e0);
    C3D_TexEnvInit(e1);
    if (mode == ENV_WORLD) {
        C3D_TexEnvSrc(e0, C3D_RGB, GPU_TEXTURE0, GPU_TEXTURE1, 0);
        C3D_TexEnvFunc(e0, C3D_RGB, GPU_MODULATE);
        C3D_TexEnvScale(e0, C3D_RGB, GPU_TEVSCALE_2);
        C3D_TexEnvSrc(e0, C3D_Alpha, GPU_TEXTURE0, 0, 0);
        C3D_TexEnvFunc(e0, C3D_Alpha, GPU_REPLACE);
        C3D_TexEnvSrc(e1, C3D_Both, GPU_PREVIOUS, GPU_PRIMARY_COLOR, 0);
        C3D_TexEnvFunc(e1, C3D_Both, GPU_MODULATE);
    } else {
        C3D_TexEnvSrc(e0, C3D_Both, GPU_PRIMARY_COLOR, 0, 0);
        C3D_TexEnvFunc(e0, C3D_Both, GPU_REPLACE);
    }
}

static void set_mv(const mat4 *view, vec3 ofs)
{
    mat4 t, mv;
    mat4_identity(&t);
    t.m[3] = ofs.x;
    t.m[7] = ofs.y;
    t.m[11] = ofs.z;
    mat4_mul(&mv, view, &t);
    C3D_Mtx c;
    to_c3d(&mv, &c);
    C3D_FVUnifMtx4x4(GPU_VERTEX_SHADER, u_mv, &c);
}

static void set_proj(const C3D_Mtx *p) { C3D_FVUnifMtx4x4(GPU_VERTEX_SHADER, u_proj, p); }

/* --- frustum --- */
typedef struct { float p[5][4]; } frustum;

static void make_frustum(frustum *fr, const mat4 *pv)
{
    const float *m = pv->m;
    for (int k = 0; k < 4; k++) {
        fr->p[0][k] = m[12 + k] + m[k];
        fr->p[1][k] = m[12 + k] - m[k];
        fr->p[2][k] = m[12 + k] + m[4 + k];
        fr->p[3][k] = m[12 + k] - m[4 + k];
        fr->p[4][k] = m[12 + k]; /* in front of the camera */
    }
}

static bool aabb_visible(const frustum *fr, const float *mn, const float *mx, vec3 ofs)
{
    for (int i = 0; i < 5; i++) {
        const float *p = fr->p[i];
        float x = (p[0] >= 0 ? mx[0] : mn[0]) + ofs.x;
        float y = (p[1] >= 0 ? mx[1] : mn[1]) + ofs.y;
        float z = (p[2] >= 0 ? mx[2] : mn[2]) + ofs.z;
        if (p[0] * x + p[1] * y + p[2] * z + p[3] < 0) return false;
    }
    return true;
}

/* --- shapes (engine-drawn geometry in a per-frame buffer) --- */

static u32 shape_begin(void) { return s_shape_base + s_shape_n; }

static void shape_v(vec3 p)
{
    if (s_shape_n >= SHAPE_CAP) return;
    whm_vertex *v = &s_shapes[s_shape_base + s_shape_n++];
    v->pos[0] = p.x;
    v->pos[1] = p.y;
    v->pos[2] = p.z;
    v->uv[0] = v->uv[1] = v->lm[0] = v->lm[1] = 0;
}

static void shape_draw(u32 start)
{
    u32 end = s_shape_base + s_shape_n;
    if (end <= start) return;
    use_buffer(BUF_SHAPES);
    use_env(ENV_FLAT);
    C3D_DrawArrays(GPU_TRIANGLES, (int)start, (int)(end - start));
}

#define OVAL_SEG 24

static void shape_oval(const portal *p, float scale, float push)
{
    vec3 c = v3_mad(p->o, p->n, push);
    for (int i = 0; i < OVAL_SEG; i++) {
        float a0 = 2 * (float)M_PI * i / OVAL_SEG, a1 = 2 * (float)M_PI * (i + 1) / OVAL_SEG;
        vec3 q0 = v3_mad(v3_mad(c, p->l, cosf(a0) * PORTAL_HW * scale), p->u, sinf(a0) * PORTAL_HH * scale);
        vec3 q1 = v3_mad(v3_mad(c, p->l, cosf(a1) * PORTAL_HW * scale), p->u, sinf(a1) * PORTAL_HH * scale);
        shape_v(c);
        shape_v(q0);
        shape_v(q1);
    }
}

static void shape_ring(const portal *p, float s0, float s1, float push)
{
    vec3 c = v3_mad(p->o, p->n, push);
    for (int i = 0; i < OVAL_SEG; i++) {
        float a0 = 2 * (float)M_PI * i / OVAL_SEG, a1 = 2 * (float)M_PI * (i + 1) / OVAL_SEG;
        vec3 d0 = v3_add(v3_scale(p->l, cosf(a0) * PORTAL_HW), v3_scale(p->u, sinf(a0) * PORTAL_HH));
        vec3 d1 = v3_add(v3_scale(p->l, cosf(a1) * PORTAL_HW), v3_scale(p->u, sinf(a1) * PORTAL_HH));
        vec3 i0 = v3_mad(c, d0, s0), o0 = v3_mad(c, d0, s1), i1 = v3_mad(c, d1, s0), o1 = v3_mad(c, d1, s1);
        shape_v(i0); shape_v(o0); shape_v(o1);
        shape_v(i0); shape_v(o1); shape_v(i1);
    }
}

static void shape_box(vec3 mn, vec3 mx, int faces_mask)
{
    vec3 c[8];
    for (int i = 0; i < 8; i++) c[i] = v3(i & 1 ? mx.x : mn.x, i & 2 ? mx.y : mn.y, i & 4 ? mx.z : mn.z);
    static const int F[6][4] = { { 0, 2, 3, 1 }, { 4, 5, 7, 6 }, { 0, 1, 5, 4 }, { 2, 6, 7, 3 }, { 0, 4, 6, 2 }, { 1, 3, 7, 5 } };
    for (int f = 0; f < 6; f++) {
        if (!(faces_mask & (1 << f))) continue;
        shape_v(c[F[f][0]]); shape_v(c[F[f][1]]); shape_v(c[F[f][2]]);
        shape_v(c[F[f][0]]); shape_v(c[F[f][2]]); shape_v(c[F[f][3]]);
    }
}

/* ------------------------------------------------------------------------ */

bool render_init(void)
{
    C3D_Init(C3D_DEFAULT_CMDBUF_SIZE * 4);
    s_top = C3D_RenderTargetCreate(240, 400, GPU_RB_RGBA8, GPU_RB_DEPTH24_STENCIL8);
    if (!s_top) return false;
    C3D_RenderTargetSetOutput(s_top, GFX_TOP, GFX_LEFT, DISPLAY_TRANSFER_FLAGS);

    s_dvlb = DVLB_ParseFile((u32 *)world_shbin, world_shbin_size);
    shaderProgramInit(&s_prog);
    shaderProgramSetVsh(&s_prog, &s_dvlb->DVLE[0]);
    C3D_BindProgram(&s_prog);
    u_proj = shaderInstanceGetUniformLocation(s_prog.vertexShader, "projection");
    u_mv = shaderInstanceGetUniformLocation(s_prog.vertexShader, "modelView");
    u_tint = shaderInstanceGetUniformLocation(s_prog.vertexShader, "tint");

    C3D_AttrInfo *ai = C3D_GetAttrInfo();
    AttrInfo_Init(ai);
    AttrInfo_AddLoader(ai, 0, GPU_FLOAT, 3);
    AttrInfo_AddLoader(ai, 1, GPU_FLOAT, 2);
    AttrInfo_AddLoader(ai, 2, GPU_FLOAT, 2);

    s_shapes = linearAlloc(sizeof(whm_vertex) * SHAPE_CAP * 2);
    if (!s_shapes) return false;
    C3D_CullFace(GPU_CULL_NONE);
    return true;
}

void render_unload_world(void)
{
    for (u32 i = 0; i < s_ntex; i++) C3D_TexDelete(&s_tex[i]);
    for (u32 i = 0; i < s_nlm; i++) C3D_TexDelete(&s_lm[i]);
    free(s_tex);
    free(s_lm);
    s_tex = s_lm = NULL;
    s_ntex = s_nlm = 0;
    s_w = NULL;
    s_buf = BUF_NONE;
    s_bound_tex = s_bound_lm = -1;
}

void render_exit(void)
{
    render_unload_world();
    if (s_shapes) linearFree(s_shapes);
    shaderProgramFree(&s_prog);
    DVLB_Free(s_dvlb);
    C3D_RenderTargetDelete(s_top);
    C3D_Fini();
}

bool render_load_world(const world *w, char *err, size_t errlen)
{
    render_unload_world();
    s_w = w;
    s_tex = calloc(w->ntex ? w->ntex : 1, sizeof(C3D_Tex));
    s_lm = calloc(w->lm_pages ? w->lm_pages : 1, sizeof(C3D_Tex));
    if (!s_tex || !s_lm) { snprintf(err, errlen, "out of memory"); return false; }
    FILE *f = fopen(w->path, "rb");
    if (!f) { snprintf(err, errlen, "cannot reopen %s", w->path); return false; }
    bool ok = true;
    for (u32 i = 0; i < w->ntex && ok; i++) {
        const whm_texture *t = &w->tex[i];
        GPU_TEXCOLOR fmt = t->fmt == WH_TEX_RGBA4444 ? GPU_RGBA4 : GPU_RGB565;
        if (!C3D_TexInit(&s_tex[i], t->w, t->h, fmt)) { ok = false; break; }
        s_ntex = i + 1;
        if (fseek(f, (long)t->data_ofs, SEEK_SET) || fread(s_tex[i].data, 1, t->data_size, f) != t->data_size) ok = false;
        C3D_TexFlush(&s_tex[i]);
        C3D_TexSetFilter(&s_tex[i], GPU_LINEAR, GPU_NEAREST);
        C3D_TexSetWrap(&s_tex[i], GPU_REPEAT, GPU_REPEAT);
    }
    u32 lm_bytes = WHM_LM_SIZE * WHM_LM_SIZE * 2;
    for (u32 i = 0; i < w->lm_pages && ok; i++) {
        if (!C3D_TexInit(&s_lm[i], WHM_LM_SIZE, WHM_LM_SIZE, GPU_RGB565)) { ok = false; break; }
        s_nlm = i + 1;
        u32 ofs = w->hdr.s[WHM_S_LIGHTMAPS].offset + i * lm_bytes;
        if (fseek(f, (long)ofs, SEEK_SET) || fread(s_lm[i].data, 1, lm_bytes, f) != lm_bytes) ok = false;
        C3D_TexFlush(&s_lm[i]);
        C3D_TexSetFilter(&s_lm[i], GPU_LINEAR, GPU_LINEAR);
        C3D_TexSetWrap(&s_lm[i], GPU_CLAMP_TO_EDGE, GPU_CLAMP_TO_EDGE);
    }
    fclose(f);
    if (!ok) {
        snprintf(err, errlen, "not enough memory for this map's textures (try a smaller texture size in settings.txt)");
        render_unload_world();
        return false;
    }
    GSPGPU_FlushDataCache(w->verts, w->nverts * sizeof(whm_vertex));
    return true;
}

/* ------------------------------------------------------------------------ */

static void state_opaque(void)
{
    C3D_DepthTest(true, GPU_GREATER, GPU_WRITE_ALL);
    C3D_AlphaBlend(GPU_BLEND_ADD, GPU_BLEND_ADD, GPU_ONE, GPU_ZERO, GPU_ONE, GPU_ZERO);
    C3D_AlphaTest(false, GPU_ALWAYS, 0);
}

static void draw_model(const frustum *fr, const mat4 *view, int model, vec3 ofs, bool translucent)
{
    const whm_model *m = &s_w->models[model];
    if (!m->num_batches) return;
    if (!aabb_visible(fr, m->mins, m->maxs, ofs)) return;
    set_mv(view, ofs);
    use_buffer(BUF_WORLD);
    use_env(ENV_WORLD);
    for (u32 i = m->first_batch; i < m->first_batch + m->num_batches; i++) {
        const whm_batch *b = &s_w->batches[i];
        const whm_texture *t = &s_w->tex[b->tex];
        bool tr = (t->flags & WHM_TF_TRANSLUCENT) != 0;
        if (tr != translucent || !b->count) continue;
        if (!aabb_visible(fr, b->mins, b->maxs, ofs)) continue;
        if (s_bound_tex != b->tex) { C3D_TexBind(0, &s_tex[b->tex]); s_bound_tex = b->tex; }
        if (s_bound_lm != b->lm) { C3D_TexBind(1, &s_lm[b->lm]); s_bound_lm = b->lm; }
        if (tr) {
            if (t->flags & WHM_TF_ADDITIVE)
                C3D_AlphaBlend(GPU_BLEND_ADD, GPU_BLEND_ADD, GPU_SRC_ALPHA, GPU_ONE, GPU_ONE, GPU_ZERO);
            else
                C3D_AlphaBlend(GPU_BLEND_ADD, GPU_BLEND_ADD, GPU_SRC_ALPHA, GPU_ONE_MINUS_SRC_ALPHA, GPU_ONE, GPU_ZERO);
        }
        bool at = (t->flags & WHM_TF_ALPHATEST) != 0;
        if (at) C3D_AlphaTest(true, GPU_GREATER, 127);
        C3D_DrawArrays(GPU_TRIANGLES, (int)b->first, (int)b->count);
        if (at) C3D_AlphaTest(false, GPU_ALWAYS, 0);
    }
}

static void draw_props(const game *g, const mat4 *view)
{
    vec3 zero = v3(0, 0, 0);
    set_mv(view, zero);
    float spin = g->time * 90.0f * (float)M_PI / 180.0f;
    for (int i = 0; i < g->nents; i++) {
        const ent *e = &g->ents[i];
        if (e->removed || !e->enabled) continue;
        if (ent_is_box(e)) {
            vec3 mn = v3_sub(e->origin, v3(16, 16, 16)), mx = v3_add(e->origin, v3(16, 16, 16));
            u32 s = shape_begin();
            shape_box(mn, mx, 0x02);
            set_tint(0.78f, 0.80f, 0.82f, 1);
            shape_draw(s);
            s = shape_begin();
            shape_box(mn, mx, 0x3C);
            set_tint(0.55f, 0.57f, 0.60f, 1);
            shape_draw(s);
            s = shape_begin();
            shape_box(mn, mx, 0x01);
            set_tint(0.35f, 0.36f, 0.38f, 1);
            shape_draw(s);
        } else if (!strcmp(e->cls, "prop_floor_button") || !strcmp(e->cls, "prop_floor_cube_button")) {
            u32 s = shape_begin();
            shape_box(v3_add(e->origin, v3(-36, -36, 0)), v3_add(e->origin, v3(36, 36, e->touching ? 2 : 6)), 0x3E);
            if (e->touching) set_tint(0.25f, 0.65f, 0.35f, 1);
            else set_tint(0.60f, 0.22f, 0.20f, 1);
            shape_draw(s);
        } else if (!strcmp(e->cls, "prop_button") || !strcmp(e->cls, "prop_under_button")) {
            u32 s = shape_begin();
            shape_box(v3_add(e->origin, v3(-6, -6, 0)), v3_add(e->origin, v3(6, 6, 40)), 0x3E);
            set_tint(0.5f, 0.5f, 0.52f, 1);
            shape_draw(s);
            s = shape_begin();
            shape_box(v3_add(e->origin, v3(-9, -9, 40)), v3_add(e->origin, v3(9, 9, 46)), 0x3F);
            set_tint(0.70f, 0.25f, 0.22f, 1);
            shape_draw(s);
        } else if (!strcmp(e->cls, "weapon_portalgun")) {
            /* A spinning marker where the portal device can be picked up. */
            vec3 c = v3_add(e->origin, v3(0, 0, 20 + 4 * sinf(g->time * 2)));
            float ca = cosf(spin) * 10, sa = sinf(spin) * 10;
            u32 s = shape_begin();
            vec3 p0 = v3_add(c, v3(ca, sa, 0)), p1 = v3_add(c, v3(-sa, ca, 0)), p2 = v3_add(c, v3(-ca, -sa, 0)),
                 p3 = v3_add(c, v3(sa, -ca, 0)), top = v3_add(c, v3(0, 0, 12)), bot = v3_add(c, v3(0, 0, -12));
            vec3 ring[5] = { p0, p1, p2, p3, p0 };
            for (int k = 0; k < 4; k++) {
                shape_v(top); shape_v(ring[k]); shape_v(ring[k + 1]);
                shape_v(bot); shape_v(ring[k + 1]); shape_v(ring[k]);
            }
            set_tint_rgb(g_render_settings.portal_color[0], 1, 1);
            shape_draw(s);
        }
    }
}

/* Everything except portal interiors. skip_portal: portal whose surface is the
 * clip plane of this view (its oval is not drawn). */
static void draw_scene(const game *g, const mat4 *view, const mat4 *pv, int skip_portal, bool portal_fill)
{
    frustum fr;
    make_frustum(&fr, pv);
    vec3 zero = v3(0, 0, 0);
    state_opaque();
    draw_model(&fr, view, 0, zero, false);
    for (int i = 0; i < g->nents; i++) {
        int model;
        vec3 ofs;
        if (ent_draw_model(g, i, &model, &ofs)) draw_model(&fr, view, model, ofs, false);
    }
    draw_props(g, view);
    if (portal_fill) {
        /* Seen from inside a portal view, other portals are drawn as flat ovals. */
        set_mv(view, zero);
        for (int i = 0; i < MAX_PORTALS; i++) {
            const portal *p = &g->portals[i];
            if (!p->open || i == skip_portal) continue;
            u32 s = shape_begin();
            shape_oval(p, 1.0f, 0.3f);
            set_tint_rgb(g_render_settings.portal_color[p->slot], 1, 0.45f);
            shape_draw(s);
        }
    }
    /* Translucent pass */
    C3D_DepthTest(true, GPU_GREATER, GPU_WRITE_COLOR);
    draw_model(&fr, view, 0, zero, true);
    for (int i = 0; i < g->nents; i++) {
        int model;
        vec3 ofs;
        if (ent_draw_model(g, i, &model, &ofs)) draw_model(&fr, view, model, ofs, true);
    }
    state_opaque();
}

static void set_clip_plane(bool on, const float *p)
{
    if (!on) {
        GPUCMD_AddWrite(GPUREG_FRAGOP_CLIP, 0);
        return;
    }
    u32 d[4];
    float s = g_clip_flip ? -1.0f : 1.0f;
    for (int i = 0; i < 4; i++) d[i] = f32tof24(p[i] * s);
    GPUCMD_AddWrite(GPUREG_FRAGOP_CLIP, 1);
    GPUCMD_AddIncrementalWrites(GPUREG_FRAGOP_CLIP_DATA0, d, 4);
}

static void draw_crosshair(const game *g)
{
    C3D_Mtx ortho;
    Mtx_OrthoTilt(&ortho, 0.0f, 400.0f, 0.0f, 240.0f, 0.0f, 1.0f, true);
    set_proj(&ortho);
    mat4 id;
    mat4_identity(&id);
    set_mv(&id, v3(0, 0, 0));
    C3D_DepthTest(false, GPU_ALWAYS, GPU_WRITE_COLOR);
    C3D_AlphaBlend(GPU_BLEND_ADD, GPU_BLEND_ADD, GPU_SRC_ALPHA, GPU_ONE_MINUS_SRC_ALPHA, GPU_ONE, GPU_ZERO);
    float cx = 200, cy = 120, z = 0.5f;
    u32 s = shape_begin();
    shape_box(v3(cx - 1, cy - 6, z), v3(cx + 1, cy + 6, z), 0x01);
    shape_box(v3(cx - 6, cy - 1, z), v3(cx + 6, cy + 1, z), 0x01);
    set_tint(1, 1, 1, 0.8f);
    shape_draw(s);
    /* Two pips beside the crosshair: one per portal, lit when that portal is open. */
    for (int k = 0; k < 2; k++) {
        if (g->gun < k + 1) continue;
        float x = k == 0 ? cx - 14 : cx + 10;
        bool open = g->portals[k].open;
        bool flash = g->time - g->shot_flash[k] < 0.25f && g->shot_flash[k] > 0;
        s = shape_begin();
        shape_box(v3(x, cy - 2, z), v3(x + 4, cy + 2, z), 0x01);
        set_tint_rgb(flash ? 0xFFFFFF : g_render_settings.portal_color[k], open ? 1.0f : 0.35f, 1);
        shape_draw(s);
    }
}

void render_frame(const game *g)
{
    s_shape_base = (s_frame & 1) ? SHAPE_CAP : 0;
    s_shape_n = 0;
    s_frame++;

    C3D_FrameBegin(C3D_FRAME_SYNCDRAW);
    C3D_RenderTargetClear(s_top, C3D_CLEAR_ALL, CLEAR_COLOR, 0);
    C3D_FrameDrawOn(s_top);
    s_env = ENV_NONE;
    s_buf = BUF_NONE;
    s_bound_tex = s_bound_lm = -1;

    Mtx_PerspTilt(&s_proj, C3D_AngleFromDegrees(g_render_settings.fov), C3D_AspectRatioTop, 3.0f, 8192.0f, false);
    from_c3d(&s_proj, &s_projm);
    s_proj_far = s_proj;
    s_proj_far.r[2].x = s_proj_far.r[2].y = s_proj_far.r[2].z = s_proj_far.r[2].w = 0;

    vec3 eye, f, l, u;
    game_eye(g, &eye, &f, &l, &u);
    mat4 view, pv;
    view_matrix(&view, eye, f, l, u);
    mat4_mul(&pv, &s_projm, &view);
    set_proj(&s_proj);
    C3D_StencilTest(false, GPU_ALWAYS, 0, 0xFF, 0xFF);
    draw_scene(g, &view, &pv, -1, false);

    /* Portals: mark each visible opening in the stencil buffer, then draw the
     * view through it. */
    frustum fr;
    make_frustum(&fr, &pv);
    int ids[MAX_PORTALS], nids = 0;
    for (int i = 0; i < MAX_PORTALS; i++) {
        const portal *p = &g->portals[i];
        if (!p->open || game_portal_partner(g, i) < 0) continue;
        float dist = v3_dot(v3_sub(eye, p->o), p->n);
        if (dist < -2) continue;
        float r = PORTAL_HH + 2;
        float mn[3] = { p->o.x - r, p->o.y - r, p->o.z - r }, mx[3] = { p->o.x + r, p->o.y + r, p->o.z + r };
        if (!aabb_visible(&fr, mn, mx, v3(0, 0, 0))) continue;
        ids[nids++] = i;
    }
    for (int k = 0; k < nids; k++) {
        int i = ids[k];
        const portal *p = &g->portals[i];
        mat4 t, tinv, vview, vpv;
        int partner;
        if (!game_portal_xform(g, i, &t, &partner) || !mat4_inverse(&tinv, &t)) continue;

        /* 1. stencil = i+1 where the opening is visible */
        set_proj(&s_proj);
        set_mv(&view, v3(0, 0, 0));
        C3D_StencilTest(true, GPU_ALWAYS, i + 1, 0xFF, 0xFF);
        C3D_StencilOp(GPU_STENCIL_KEEP, GPU_STENCIL_KEEP, GPU_STENCIL_REPLACE);
        float dist = v3_dot(v3_sub(eye, p->o), p->n);
        float dl = v3_dot(v3_sub(eye, p->o), p->l) / PORTAL_HW, du = v3_dot(v3_sub(eye, p->o), p->u) / PORTAL_HH;
        bool inside = dist < 8 && dl * dl + du * du < 1.0f;
        u32 s = shape_begin();
        if (inside) {
            /* Eye is in the opening: the whole screen looks through it. */
            C3D_DepthTest(true, GPU_ALWAYS, GPU_WRITE_DEPTH);
            vec3 c = v3_mad(eye, f, 6.0f);
            shape_v(v3_add(c, v3_add(v3_scale(l, 40), v3_scale(u, 40))));
            shape_v(v3_add(c, v3_add(v3_scale(l, -40), v3_scale(u, 40))));
            shape_v(v3_add(c, v3_add(v3_scale(l, -40), v3_scale(u, -40))));
            shape_v(v3_add(c, v3_add(v3_scale(l, 40), v3_scale(u, 40))));
            shape_v(v3_add(c, v3_add(v3_scale(l, -40), v3_scale(u, -40))));
            shape_v(v3_add(c, v3_add(v3_scale(l, 40), v3_scale(u, -40))));
        } else {
            C3D_DepthTest(true, GPU_GEQUAL, GPU_WRITE_DEPTH);
            shape_oval(p, 1.0f, 0.25f);
        }
        shape_draw(s);

        /* 2. reset depth inside the opening to "far" */
        C3D_StencilTest(true, GPU_EQUAL, i + 1, 0xFF, 0x00);
        C3D_StencilOp(GPU_STENCIL_KEEP, GPU_STENCIL_KEEP, GPU_STENCIL_KEEP);
        C3D_DepthTest(true, GPU_ALWAYS, GPU_WRITE_DEPTH);
        set_proj(&s_proj_far);
        C3D_DrawArrays(GPU_TRIANGLES, (int)s, (int)(s_shape_base + s_shape_n - s));

        /* 3. the view from the other side, clipped at the exit portal */
        set_proj(&s_proj);
        mat4_mul(&vview, &view, &tinv);
        mat4_mul(&vpv, &s_projm, &vview);
        const portal *b = &g->portals[partner];
        float plane[4] = { b->n.x, b->n.y, b->n.z, -(v3_dot(b->n, b->o) + 0.5f) };
        mat4 inv;
        if (mat4_inverse(&inv, &vpv)) {
            float cp[4];
            for (int j = 0; j < 4; j++)
                cp[j] = inv.m[0 * 4 + j] * plane[0] + inv.m[1 * 4 + j] * plane[1] + inv.m[2 * 4 + j] * plane[2] +
                        inv.m[3 * 4 + j] * plane[3];
            set_clip_plane(true, cp);
        }
        draw_scene(g, &vview, &vpv, partner, true);
        set_clip_plane(false, NULL);
    }
    C3D_StencilTest(false, GPU_ALWAYS, 0, 0xFF, 0xFF);

    /* Rims (and closed openings when the pair isn't complete). */
    set_proj(&s_proj);
    set_mv(&view, v3(0, 0, 0));
    state_opaque();
    C3D_DepthTest(true, GPU_GEQUAL, GPU_WRITE_ALL);
    for (int i = 0; i < MAX_PORTALS; i++) {
        const portal *p = &g->portals[i];
        if (!p->open) continue;
        u32 rgb = g_render_settings.portal_color[p->slot];
        if (game_portal_partner(g, i) < 0) {
            u32 s = shape_begin();
            shape_oval(p, 1.0f, 0.4f);
            set_tint_rgb(rgb, 1, 0.35f);
            shape_draw(s);
        }
        u32 s = shape_begin();
        shape_ring(p, 1.0f, 1.10f, 0.5f);
        set_tint_rgb(rgb, 1, 1.0f);
        shape_draw(s);
    }

    draw_crosshair(g);
    GSPGPU_FlushDataCache(s_shapes + s_shape_base, s_shape_n * sizeof(whm_vertex));
    C3D_FrameEnd(0);
}
