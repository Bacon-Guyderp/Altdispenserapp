/*
 * BSP (Source engine, versions 19-21) -> WHM converter.
 *
 * Reads only from the mounted game filesystem, i.e. the files the user copied
 * from their own installation. Nothing from the game is bundled with the port.
 */
#include "whm.h"
#include "fs.h"
#include "kv.h"
#include "vtf.h"
#include <stdio.h>
#include <stdlib.h>
#include <strings.h>
#include <ctype.h>

/* Lump indices */
enum {
    L_ENTITIES = 0, L_PLANES = 1, L_TEXDATA = 2, L_VERTEXES = 3, L_NODES = 5, L_TEXINFO = 6,
    L_FACES = 7, L_LIGHTING = 8, L_LEAFS = 10, L_EDGES = 12, L_SURFEDGES = 13, L_MODELS = 14,
    L_LEAFBRUSHES = 17, L_BRUSHES = 18, L_BRUSHSIDES = 19, L_DISPINFO = 26, L_DISP_VERTS = 33,
    L_PAKFILE = 40, L_TEXDATA_STRING_DATA = 43, L_TEXDATA_STRING_TABLE = 44, L_LIGHTING_HDR = 53,
    L_FACES_HDR = 58
};

/* texinfo flags */
enum {
    SURF_LIGHT = 0x1, SURF_SKY2D = 0x2, SURF_SKY = 0x4, SURF_WARP = 0x8, SURF_TRANS = 0x10,
    SURF_NOPORTAL = 0x20, SURF_TRIGGER = 0x40, SURF_NODRAW = 0x80, SURF_HINT = 0x100,
    SURF_SKIP = 0x200, SURF_NOLIGHT = 0x400, SURF_BUMPLIGHT = 0x800
};

#pragma pack(push, 1)
typedef struct { float n[3]; float d; s32 type; } d_plane;
typedef struct { float refl[3]; s32 name_id; s32 w, h, vw, vh; } d_texdata;
typedef struct { float tv[2][4]; float lv[2][4]; s32 flags; s32 texdata; } d_texinfo;
typedef struct {
    u16 plane; u8 side, on_node; s32 first_edge; s16 num_edges, texinfo, dispinfo, fog;
    u8 styles[4]; s32 lightofs; float area; s32 lm_mins[2]; s32 lm_size[2];
    s32 orig_face; u16 nprims, first_prim; u32 smoothing;
} d_face;
typedef struct { float mins[3], maxs[3], origin[3]; s32 headnode, first_face, num_faces; } d_model;
typedef struct { s32 first_side, num_sides, contents; } d_brush;
typedef struct { u16 plane; s16 texinfo, dispinfo; u8 bevel, thin; } d_brushside;
typedef struct { s32 plane; s32 children[2]; s16 mins[3], maxs[3]; u16 first_face, num_faces; s16 area, pad; } d_node;
typedef struct { float vec[3]; float dist; float alpha; } d_dispvert;
#pragma pack(pop)

typedef struct {
    wh_file f;
    u32 lofs[64], llen[64], lver[64];
    char *err;
    size_t errlen;
} bsp_reader;

static void *read_lump(bsp_reader *r, int idx, u32 *len)
{
    *len = r->llen[idx];
    if (!r->llen[idx]) return calloc(1, 16);
    u8 *buf = malloc(r->llen[idx] + 16);
    if (!buf) return NULL;
    if (!fs_read(&r->f, r->lofs[idx], r->llen[idx], buf)) { free(buf); return NULL; }
    memset(buf + r->llen[idx], 0, 16);
    if (r->llen[idx] >= 4 && !memcmp(buf, "LZMA", 4)) {
        /* Compressed lumps only appear in console/later builds. */
        free(buf);
        snprintf(r->err, r->errlen, "lump %d is LZMA-compressed (not supported)", idx);
        return NULL;
    }
    return buf;
}

/* ------------------------------------------------------------------------ */
/* Materials                                                                 */
/* ------------------------------------------------------------------------ */

typedef struct {
    char basetex[128];
    char shader[32];
    bool translucent, alphatest, noportal, additive, unlit, nocull, found;
} mat_info;

static void apply_keys(mat_info *mi, kv_node *blk)
{
    for (kv_node *n = blk ? blk->child : NULL; n; n = n->next) {
        if (!n->value) continue;
        const char *k = n->key;
        if (!strcasecmp(k, "$basetexture")) wh_strlcpy(mi->basetex, n->value, sizeof(mi->basetex));
        else if (!strcasecmp(k, "$translucent")) mi->translucent = atoi(n->value) != 0;
        else if (!strcasecmp(k, "$alphatest")) mi->alphatest = atoi(n->value) != 0;
        else if (!strcasecmp(k, "%noportal")) mi->noportal = atoi(n->value) != 0;
        else if (!strcasecmp(k, "$additive")) mi->additive = atoi(n->value) != 0;
        else if (!strcasecmp(k, "$nocull")) mi->nocull = atoi(n->value) != 0;
    }
}

static bool load_material(const char *name, mat_info *mi, int depth)
{
    if (depth > 4) return false;
    char path[300];
    if (!strncasecmp(name, "materials/", 10))
        snprintf(path, sizeof(path), "%s", name);
    else
        snprintf(path, sizeof(path), "materials/%s", name);
    size_t pl = strlen(path);
    if (pl < 4 || strcasecmp(path + pl - 4, ".vmt")) strncat(path, ".vmt", sizeof(path) - pl - 1);
    u32 sz;
    char *txt = fs_load(path, &sz);
    if (!txt) return false;
    kv_node *root = kv_parse(txt, sz);
    free(txt);
    if (!root || !root->child) { kv_free(root); return false; }
    kv_node *blk = root->child;
    if (!strcasecmp(blk->key, "patch")) {
        const char *inc = kv_get(blk, "include");
        bool ok = inc && load_material(inc, mi, depth + 1);
        if (ok) {
            apply_keys(mi, kv_find(blk->child, "insert"));
            apply_keys(mi, kv_find(blk->child, "replace"));
        }
        kv_free(root);
        return ok;
    }
    wh_strlcpy(mi->shader, blk->key, sizeof(mi->shader));
    wh_strlower(mi->shader);
    apply_keys(mi, blk);
    if (!strcmp(mi->shader, "unlitgeneric") || !strcmp(mi->shader, "unlittwotexture")) mi->unlit = true;
    if (!strcmp(mi->shader, "water")) mi->translucent = true;
    mi->found = true;
    kv_free(root);
    return true;
}

/* Cubemap-patched materials are named maps/<map>/<orig>_<x>_<y>_<z>. If the
 * patch file is unavailable, fall back to the original material name. */
static void strip_patch_name(const char *name, char *out, size_t n)
{
    wh_strlcpy(out, name, n);
    if (strncasecmp(out, "maps/", 5)) return;
    char *s = strchr(out + 5, '/');
    if (!s) return;
    memmove(out, s + 1, strlen(s + 1) + 1);
    for (int i = 0; i < 3; i++) {
        char *u = strrchr(out, '_');
        if (!u) break;
        char *p = u + 1;
        if (*p == '-') p++;
        bool num = *p != 0;
        for (; *p; p++) if (!isdigit((unsigned char)*p)) num = false;
        if (!num) break;
        *u = 0;
    }
}

static bool is_tool(const char *name)
{
    return !strncasecmp(name, "tools/", 6);
}

/* ------------------------------------------------------------------------ */
/* Lightmap packing                                                          */
/* ------------------------------------------------------------------------ */

typedef struct {
    u8 *rgba;           /* current page being filled */
    int page;           /* index of the current page */
    int shelf_x, shelf_y, shelf_h;
    FILE *out;
    u32 *page_ofs;      /* file offsets of finished pages */
    int npages, cap;
} lm_packer;

static u8 lux8(const u8 *c, int ch)
{
    float v = (float)c[ch] * ldexpf(1.0f, (s8)c[3]) / 255.0f;
    v = powf(WH_MAX(v, 0.0f), 1.0f / 2.2f) * 0.5f;
    return (u8)WH_CLAMP(v * 255.0f + 0.5f, 0, 255);
}

static bool lm_flush(lm_packer *p)
{
    if (!p->rgba) return true;
    u8 *enc = malloc(WHM_LM_SIZE * WHM_LM_SIZE * 2);
    if (!enc) return false;
    tex_encode_3ds(p->rgba, WHM_LM_SIZE, WHM_LM_SIZE, WH_TEX_RGB565, enc);
    if (p->npages == p->cap) {
        p->cap = p->cap ? p->cap * 2 : 8;
        p->page_ofs = realloc(p->page_ofs, sizeof(u32) * p->cap);
    }
    p->page_ofs[p->npages++] = (u32)ftell(p->out);
    bool ok = fwrite(enc, 1, WHM_LM_SIZE * WHM_LM_SIZE * 2, p->out) == WHM_LM_SIZE * WHM_LM_SIZE * 2;
    free(enc);
    free(p->rgba);
    p->rgba = NULL;
    return ok;
}

static bool lm_new_page(lm_packer *p)
{
    if (!lm_flush(p)) return false;
    p->rgba = malloc(WHM_LM_SIZE * WHM_LM_SIZE * 4);
    if (!p->rgba) return false;
    /* Mid grey (= 1.0 after the 2x combiner scale), also the fallback block. */
    memset(p->rgba, 128, WHM_LM_SIZE * WHM_LM_SIZE * 4);
    p->page = p->npages;
    p->shelf_x = 4; /* 4x4 neutral block reserved at (0,0) of every page */
    p->shelf_y = 0;
    p->shelf_h = 4;
    return true;
}

/* Reserve w*h; returns page index and top-left in *x,*y. */
static int lm_alloc(lm_packer *p, int w, int h, int *x, int *y)
{
    if (w > WHM_LM_SIZE || h > WHM_LM_SIZE) return -1;
    if (!p->rgba && !lm_new_page(p)) return -1;
    if (p->shelf_x + w > WHM_LM_SIZE) {
        p->shelf_y += p->shelf_h;
        p->shelf_x = 0;
        p->shelf_h = 0;
    }
    if (p->shelf_y + h > WHM_LM_SIZE) {
        if (!lm_new_page(p)) return -1;
        p->shelf_x = 4; /* the reserved block sits on the first shelf */
        p->shelf_h = 4;
        if (p->shelf_x + w > WHM_LM_SIZE) { p->shelf_x = 0; p->shelf_y = 4; p->shelf_h = 0; }
    }
    *x = p->shelf_x;
    *y = p->shelf_y;
    p->shelf_x += w;
    if (h > p->shelf_h) p->shelf_h = h;
    return p->page;
}

/* ------------------------------------------------------------------------ */
/* Conversion                                                                */
/* ------------------------------------------------------------------------ */

typedef struct {
    int model;
    int cell;           /* spatial chunk (world only) */
    int tex;
    int lm_page;
    int face;
    int lm_x, lm_y;     /* top-left of the luxel area (inside the border) */
    bool lit;
} face_rec;

static int cmp_face_rec(const void *a, const void *b)
{
    const face_rec *x = a, *y = b;
    if (x->model != y->model) return x->model - y->model;
    if (x->cell != y->cell) return x->cell - y->cell;
    if (x->tex != y->tex) return x->tex - y->tex;
    if (x->lm_page != y->lm_page) return x->lm_page - y->lm_page;
    return x->face - y->face;
}

typedef struct {
    whm_vertex *v;
    u32 n, cap;
} vbuf;

static bool vpush(vbuf *b, whm_vertex v)
{
    if (b->n == b->cap) {
        b->cap = b->cap ? b->cap * 2 : 4096;
        whm_vertex *nv = realloc(b->v, sizeof(whm_vertex) * b->cap);
        if (!nv) return false;
        b->v = nv;
    }
    b->v[b->n++] = v;
    return true;
}

typedef struct {
    /* lumps */
    d_plane *planes; u32 nplanes;
    d_texdata *texdata; u32 ntexdata;
    char *strdata; u32 nstrdata;
    s32 *strtab; u32 nstrtab;
    d_texinfo *texinfo; u32 ntexinfo;
    float *verts; u32 nverts;
    u16 *edges; u32 nedges;
    s32 *surfedges; u32 nsurfedges;
    d_face *faces; u32 nfaces;
    d_model *models; u32 nmodels;
    d_brush *brushes; u32 nbrushes;
    d_brushside *sides; u32 nsides;
    d_node *nodes; u32 nnodes;
    u8 *leafs; u32 nleafs; u32 leaf_size;
    u16 *leafbrushes; u32 nleafbrushes;
    u8 *dispinfo; u32 ndispinfo;
    d_dispvert *dispverts; u32 ndispverts;
    u8 *lighting; u32 nlighting;
    char *ents; u32 nents;
} bsp;

static const char *texdata_name(bsp *b, int td)
{
    if (td < 0 || (u32)td >= b->ntexdata) return "";
    int id = b->texdata[td].name_id;
    if (id < 0 || (u32)id >= b->nstrtab) return "";
    int ofs = b->strtab[id];
    if (ofs < 0 || (u32)ofs >= b->nstrdata) return "";
    return b->strdata + ofs;
}

static vec3 vert(bsp *b, int i)
{
    if (i < 0 || (u32)i >= b->nverts) return v3(0, 0, 0);
    return v3(b->verts[i * 3], b->verts[i * 3 + 1], b->verts[i * 3 + 2]);
}

static vec3 face_vert(bsp *b, const d_face *f, int k)
{
    s32 se = b->surfedges[f->first_edge + k];
    u32 e = (u32)(se < 0 ? -se : se);
    if (e >= b->nedges) return v3(0, 0, 0);
    return vert(b, se >= 0 ? b->edges[e * 2] : b->edges[e * 2 + 1]);
}

static void collect_brushes(bsp *b, int node, u8 *mark, u32 *list, u32 *n, int depth)
{
    if (depth > 256) return;
    if (node >= 0) {
        if ((u32)node >= b->nnodes) return;
        collect_brushes(b, b->nodes[node].children[0], mark, list, n, depth + 1);
        collect_brushes(b, b->nodes[node].children[1], mark, list, n, depth + 1);
        return;
    }
    u32 leaf = (u32)(-1 - node);
    if (leaf >= b->nleafs) return;
    const u8 *L = b->leafs + leaf * b->leaf_size;
    u16 first = (u16)(L[24] | (L[25] << 8)), num = (u16)(L[26] | (L[27] << 8));
    for (u32 i = 0; i < num; i++) {
        u32 li = first + i;
        if (li >= b->nleafbrushes) break;
        u32 br = b->leafbrushes[li];
        if (br < b->nbrushes && !mark[br]) {
            mark[br] = 1;
            list[(*n)++] = br;
        }
    }
}

#define FAIL(...) do { snprintf(err, errlen, __VA_ARGS__); goto fail; } while (0)

bool whm_convert(const char *map, const char *out_path, const wh_convert_opts *opts,
                 wh_progress_fn progress, char *err, size_t errlen)
{
    bsp_reader rd;
    bsp B;
    memset(&rd, 0, sizeof(rd));
    memset(&B, 0, sizeof(B));
    rd.err = err;
    rd.errlen = errlen;
    err[0] = 0;
    int max_dim = opts && opts->max_tex_dim ? opts->max_tex_dim : 128;
    FILE *out = NULL;
    int pak_mount = -1;
    lm_packer lp;
    memset(&lp, 0, sizeof(lp));
    vbuf vb = { 0 };
    face_rec *recs = NULL;
    whm_texture *texs = NULL;
    int *td_tex = NULL;         /* texdata -> output texture or -1 (skip) */
    u8 *td_flags = NULL;        /* texdata -> WHM_TF_* */
    whm_batch *batches = NULL;
    u32 nbatches = 0, batch_cap = 0;
    whm_model *omodels = NULL;
    whm_brush *obrushes = NULL;
    whm_side *osides = NULL;
    u32 nobrushes = 0, nosides = 0;
    u8 *mark = NULL;
    u32 *blist = NULL;
    bool ok = false;

    char path[128];
    snprintf(path, sizeof(path), "maps/%s.bsp", map);
    if (!fs_open(path, &rd.f)) FAIL("%s not found in the game files", path);
    {
        u8 hdr[8 + 64 * 16];
        if (!fs_read(&rd.f, 0, sizeof(hdr), hdr) || memcmp(hdr, "VBSP", 4)) FAIL("%s is not a Source BSP", path);
        s32 ver;
        memcpy(&ver, hdr + 4, 4);
        if (ver < 19 || ver > 21) FAIL("unsupported BSP version %d", (int)ver);
        for (int i = 0; i < 64; i++) {
            memcpy(&rd.lofs[i], hdr + 8 + i * 16, 4);
            memcpy(&rd.llen[i], hdr + 8 + i * 16 + 4, 4);
            memcpy(&rd.lver[i], hdr + 8 + i * 16 + 8, 4);
            if ((u64)rd.lofs[i] + rd.llen[i] > rd.f.size) rd.llen[i] = 0;
        }
    }
    if (progress) progress(10, "Reading map");

    u32 len;
#define LOAD(field, count, idx, type)                                         \
    do {                                                                      \
        B.field = read_lump(&rd, idx, &len);                                  \
        if (!B.field) { if (!err[0]) snprintf(err, errlen, "could not read lump %d", idx); goto fail; } \
        B.count = len / sizeof(type);                                         \
    } while (0)
    LOAD(planes, nplanes, L_PLANES, d_plane);
    LOAD(texdata, ntexdata, L_TEXDATA, d_texdata);
    LOAD(strdata, nstrdata, L_TEXDATA_STRING_DATA, char);
    LOAD(strtab, nstrtab, L_TEXDATA_STRING_TABLE, s32);
    LOAD(texinfo, ntexinfo, L_TEXINFO, d_texinfo);
    LOAD(verts, nverts, L_VERTEXES, float);
    B.nverts /= 3;
    LOAD(edges, nedges, L_EDGES, u16);
    B.nedges /= 2;
    LOAD(surfedges, nsurfedges, L_SURFEDGES, s32);
    if (rd.llen[L_FACES]) LOAD(faces, nfaces, L_FACES, d_face);
    else LOAD(faces, nfaces, L_FACES_HDR, d_face);
    LOAD(models, nmodels, L_MODELS, d_model);
    LOAD(brushes, nbrushes, L_BRUSHES, d_brush);
    LOAD(sides, nsides, L_BRUSHSIDES, d_brushside);
    LOAD(nodes, nnodes, L_NODES, d_node);
    LOAD(leafbrushes, nleafbrushes, L_LEAFBRUSHES, u16);
    LOAD(dispinfo, ndispinfo, L_DISPINFO, u8);
    B.ndispinfo /= 176;
    LOAD(dispverts, ndispverts, L_DISP_VERTS, d_dispvert);
    LOAD(ents, nents, L_ENTITIES, char);
    B.leaf_size = rd.lver[L_LEAFS] == 0 ? 56 : 32;
    B.leafs = read_lump(&rd, L_LEAFS, &len);
    if (!B.leafs) goto fail;
    B.nleafs = len / B.leaf_size;
    if (rd.llen[L_LIGHTING]) LOAD(lighting, nlighting, L_LIGHTING, u8);
    else LOAD(lighting, nlighting, L_LIGHTING_HDR, u8);
    if (!B.nmodels || !B.nfaces) FAIL("map has no geometry");

    /* The map's embedded pakfile holds per-map materials (cubemap patches). */
    if (rd.llen[L_PAKFILE] && rd.f.preload_len == 0 && rd.f.host[0])
        pak_mount = fs_mount_zip(rd.f.host, rd.f.base + rd.lofs[L_PAKFILE], rd.llen[L_PAKFILE], true);

    out = fopen(out_path, "wb");
    if (!out) FAIL("cannot write %s", out_path);
    whm_header H;
    memset(&H, 0, sizeof(H));
    if (fwrite(&H, sizeof(H), 1, out) != 1) FAIL("write failed");

    /* --- Materials -> textures (streamed to the file) ----------------------- */
    td_tex = malloc(sizeof(int) * (B.ntexdata + 1));
    td_flags = calloc(B.ntexdata + 1, 1);
    texs = calloc(B.ntexdata + 1, sizeof(whm_texture));
    if (!td_tex || !td_flags || !texs) FAIL("out of memory");
    u32 ntex = 0;
    {
        /* Which texdata are used by visible faces? */
        u8 *used = calloc(B.ntexdata + 1, 1);
        if (!used) FAIL("out of memory");
        for (u32 i = 0; i < B.nfaces; i++) {
            int ti = B.faces[i].texinfo;
            if (ti < 0 || (u32)ti >= B.ntexinfo) continue;
            if (B.texinfo[ti].flags & (SURF_SKY | SURF_SKY2D | SURF_NODRAW | SURF_TRIGGER | SURF_HINT | SURF_SKIP)) continue;
            int td = B.texinfo[ti].texdata;
            if (td >= 0 && (u32)td < B.ntexdata) used[td] = 1;
        }
        for (u32 td = 0; td < B.ntexdata; td++) {
            td_tex[td] = -1;
            const char *name = texdata_name(&B, (int)td);
            mat_info mi;
            memset(&mi, 0, sizeof(mi));
            if (!load_material(name, &mi, 0)) {
                char alt[256];
                strip_patch_name(name, alt, sizeof(alt));
                memset(&mi, 0, sizeof(mi));
                load_material(alt, &mi, 0);
            }
            char shortname[256];
            strip_patch_name(name, shortname, sizeof(shortname));
            bool tool = is_tool(shortname);
            u8 fl = 0;
            if (mi.noportal || tool) fl |= WHM_TF_NOPORTAL;
            if (mi.translucent || mi.additive) fl |= WHM_TF_TRANSLUCENT;
            if (mi.additive) fl |= WHM_TF_ADDITIVE;
            if (mi.alphatest) fl |= WHM_TF_ALPHATEST;
            if (mi.unlit) fl |= WHM_TF_UNLIT;
            if (mi.nocull) fl |= WHM_TF_NOCULL;
            td_flags[td] = fl;
            bool black = tool && !strcasecmp(shortname, "tools/toolsblack");
            if (!used[td] || (tool && !black)) continue;

            whm_texture *t = &texs[ntex];
            wh_strlcpy(t->name, shortname, sizeof(t->name));
            u8 *rgba = NULL;
            int w = 0, h = 0;
            bool alpha = false;
            if (!black && mi.basetex[0]) {
                char tp[300];
                snprintf(tp, sizeof(tp), "materials/%s.vtf", mi.basetex);
                wh_fix_slashes(tp);
                vtf_load_rgba(tp, max_dim, &rgba, &w, &h, &alpha);
            }
            if (!rgba) {
                /* Placeholder: black for toolsblack, a grey grid when missing. */
                w = h = 16;
                rgba = malloc(16 * 16 * 4);
                if (!rgba) { free(used); FAIL("out of memory"); }
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++) {
                        u8 *p = rgba + (y * 16 + x) * 4;
                        u8 c = black ? 0 : ((x == 0 || y == 0) ? 70 : 150);
                        p[0] = p[1] = p[2] = c;
                        p[3] = 255;
                    }
                if (!black) fl |= WHM_TF_MISSING;
                if (black) fl |= WHM_TF_UNLIT;
            }
            int pw, ph;
            u8 *fit = tex_fit_pow2(rgba, w, h, max_dim, &pw, &ph);
            free(rgba);
            if (!fit) { free(used); FAIL("out of memory"); }
            bool use_alpha = alpha && (fl & (WHM_TF_TRANSLUCENT | WHM_TF_ALPHATEST));
            t->w = (u16)pw;
            t->h = (u16)ph;
            t->fmt = use_alpha ? WH_TEX_RGBA4444 : WH_TEX_RGB565;
            t->flags = fl;
            t->data_size = (u32)pw * ph * 2;
            t->data_ofs = (u32)ftell(out);
            u8 *enc = malloc(t->data_size);
            if (!enc) { free(fit); free(used); FAIL("out of memory"); }
            tex_encode_3ds(fit, pw, ph, t->fmt, enc);
            free(fit);
            bool wok = fwrite(enc, 1, t->data_size, out) == t->data_size;
            free(enc);
            if (!wok) { free(used); FAIL("write failed"); }
            td_tex[td] = (int)ntex++;
            if (progress) progress(100 + (int)(400 * td / (B.ntexdata ? B.ntexdata : 1)), "Converting textures");
        }
        free(used);
    }

    /* --- Faces: choose which to draw, pack lightmaps ------------------------ */
    if (progress) progress(500, "Packing lightmaps");
    recs = calloc(B.nfaces, sizeof(face_rec));
    if (!recs) FAIL("out of memory");
    u32 nrecs = 0;
    lp.out = out;
    for (u32 m = 0; m < B.nmodels; m++) {
        const d_model *dm = &B.models[m];
        for (s32 fi = dm->first_face; fi < dm->first_face + dm->num_faces; fi++) {
            if (fi < 0 || (u32)fi >= B.nfaces) continue;
            const d_face *f = &B.faces[fi];
            if (f->texinfo < 0 || (u32)f->texinfo >= B.ntexinfo || f->num_edges < 3) continue;
            const d_texinfo *ti = &B.texinfo[f->texinfo];
            if (ti->flags & (SURF_SKY | SURF_SKY2D | SURF_NODRAW | SURF_TRIGGER | SURF_HINT | SURF_SKIP)) continue;
            if (ti->texdata < 0 || (u32)ti->texdata >= B.ntexdata) continue;
            int tex = td_tex[ti->texdata];
            if (tex < 0) continue;
            if (f->first_edge < 0 || (u32)(f->first_edge + f->num_edges) > B.nsurfedges) continue;
            face_rec *r = &recs[nrecs++];
            r->model = (int)m;
            r->face = fi;
            r->tex = tex;
            if (m == 0) {
                vec3 c = v3(0, 0, 0);
                for (int k = 0; k < f->num_edges; k++) c = v3_add(c, face_vert(&B, f, k));
                c = v3_scale(c, 1.0f / f->num_edges);
                int cx = (int)floorf(c.x / 1024.0f) & 63, cy = (int)floorf(c.y / 1024.0f) & 63,
                    cz = (int)floorf(c.z / 1024.0f) & 63;
                r->cell = (cx << 12) | (cy << 6) | cz;
            }
            bool unlit = (texs[tex].flags & WHM_TF_UNLIT) || (ti->flags & SURF_NOLIGHT);
            int lw = f->lm_size[0] + 1, lh = f->lm_size[1] + 1;
            if (!unlit && f->lightofs >= 0 && lw > 0 && lh > 0 &&
                (u64)f->lightofs + (u64)lw * lh * 4 <= B.nlighting) {
                int x, y;
                int pg = lm_alloc(&lp, lw + 2, lh + 2, &x, &y);
                if (pg >= 0) {
                    const u8 *src = B.lighting + f->lightofs;
                    for (int yy = 0; yy < lh + 2; yy++)
                        for (int xx = 0; xx < lw + 2; xx++) {
                            int sx = WH_CLAMP(xx - 1, 0, lw - 1), sy = WH_CLAMP(yy - 1, 0, lh - 1);
                            const u8 *c = src + (sy * lw + sx) * 4;
                            u8 *d = lp.rgba + ((y + yy) * WHM_LM_SIZE + x + xx) * 4;
                            d[0] = lux8(c, 0);
                            d[1] = lux8(c, 1);
                            d[2] = lux8(c, 2);
                            d[3] = 255;
                        }
                    r->lm_page = pg;
                    r->lm_x = x + 1;
                    r->lm_y = y + 1;
                    r->lit = true;
                    continue;
                }
            }
            if (!lp.rgba && !lm_new_page(&lp)) FAIL("out of memory");
            r->lm_page = lp.page;
            r->lit = false;
        }
    }
    if (!lp.rgba && !lm_new_page(&lp)) FAIL("out of memory");
    if (!lm_flush(&lp)) FAIL("write failed");
    qsort(recs, nrecs, sizeof(face_rec), cmp_face_rec);

    /* --- Geometry ------------------------------------------------------------ */
    if (progress) progress(650, "Building geometry");
    omodels = calloc(B.nmodels, sizeof(whm_model));
    if (!omodels) FAIL("out of memory");
    for (u32 m = 0; m < B.nmodels; m++) {
        memcpy(omodels[m].mins, B.models[m].mins, 12);
        memcpy(omodels[m].maxs, B.models[m].maxs, 12);
        memcpy(omodels[m].origin, B.models[m].origin, 12);
    }
    for (u32 i = 0; i < nrecs;) {
        u32 j = i;
        while (j < nrecs && recs[j].model == recs[i].model && recs[j].cell == recs[i].cell &&
               recs[j].tex == recs[i].tex && recs[j].lm_page == recs[i].lm_page)
            j++;
        u32 start = vb.n;
        for (u32 k = i; k < j; k++) {
            const face_rec *r = &recs[k];
            const d_face *f = &B.faces[r->face];
            const d_texinfo *ti = &B.texinfo[f->texinfo];
            const d_texdata *td = &B.texdata[ti->texdata];
            float tw = td->w > 0 ? (float)td->w : 64.0f, th = td->h > 0 ? (float)td->h : 64.0f;
#define MKV(out, P, BASE)                                                                          \
    do {                                                                                           \
        vec3 bp_ = (BASE);                                                                         \
        (out).pos[0] = (P).x; (out).pos[1] = (P).y; (out).pos[2] = (P).z;                          \
        float s_ = bp_.x * ti->tv[0][0] + bp_.y * ti->tv[0][1] + bp_.z * ti->tv[0][2] + ti->tv[0][3]; \
        float t_ = bp_.x * ti->tv[1][0] + bp_.y * ti->tv[1][1] + bp_.z * ti->tv[1][2] + ti->tv[1][3]; \
        (out).uv[0] = s_ / tw;                                                                     \
        (out).uv[1] = 1.0f - t_ / th;                                                              \
        if (r->lit) {                                                                              \
            float ls_ = bp_.x * ti->lv[0][0] + bp_.y * ti->lv[0][1] + bp_.z * ti->lv[0][2] + ti->lv[0][3] - f->lm_mins[0]; \
            float lt_ = bp_.x * ti->lv[1][0] + bp_.y * ti->lv[1][1] + bp_.z * ti->lv[1][2] + ti->lv[1][3] - f->lm_mins[1]; \
            ls_ = WH_CLAMP(ls_, 0.0f, (float)f->lm_size[0]);                                       \
            lt_ = WH_CLAMP(lt_, 0.0f, (float)f->lm_size[1]);                                       \
            (out).lm[0] = (r->lm_x + ls_ + 0.5f) / WHM_LM_SIZE;                                    \
            (out).lm[1] = 1.0f - (r->lm_y + lt_ + 0.5f) / WHM_LM_SIZE;                             \
        } else {                                                                                   \
            (out).lm[0] = 2.0f / WHM_LM_SIZE;                                                      \
            (out).lm[1] = 1.0f - 2.0f / WHM_LM_SIZE;                                               \
        }                                                                                          \
    } while (0)
            if (f->dispinfo >= 0 && (u32)f->dispinfo < B.ndispinfo && f->num_edges == 4) {
                const u8 *di = B.dispinfo + (u32)f->dispinfo * 176;
                vec3 sp;
                s32 vstart, power;
                memcpy(&sp, di, 12);
                memcpy(&vstart, di + 12, 4);
                memcpy(&power, di + 20, 4);
                if (power < 1 || power > 4) continue;
                int n = (1 << power) + 1;
                if (vstart < 0 || (u32)(vstart + n * n) > B.ndispverts) continue;
                vec3 c[4];
                int best = 0;
                float bd = 1e30f;
                for (int q = 0; q < 4; q++) {
                    c[q] = face_vert(&B, f, q);
                    float d = v3_len(v3_sub(c[q], sp));
                    if (d < bd) { bd = d; best = q; }
                }
                vec3 cr[4];
                for (int q = 0; q < 4; q++) cr[q] = c[(best + q) & 3];
                whm_vertex *grid = malloc(sizeof(whm_vertex) * n * n);
                if (!grid) FAIL("out of memory");
                for (int a = 0; a < n; a++) {
                    float ty = (float)a / (n - 1);
                    vec3 e0 = v3_lerp(cr[0], cr[1], ty), e1 = v3_lerp(cr[3], cr[2], ty);
                    for (int bcol = 0; bcol < n; bcol++) {
                        float tx = (float)bcol / (n - 1);
                        vec3 base = v3_lerp(e0, e1, tx);
                        const d_dispvert *dv = &B.dispverts[vstart + a * n + bcol];
                        vec3 p = v3_add(base, v3_scale(v3(dv->vec[0], dv->vec[1], dv->vec[2]), dv->dist));
                        MKV(grid[a * n + bcol], p, base);
                    }
                }
                for (int a = 0; a < n - 1; a++)
                    for (int bcol = 0; bcol < n - 1; bcol++) {
                        whm_vertex v00 = grid[a * n + bcol], v01 = grid[a * n + bcol + 1];
                        whm_vertex v10 = grid[(a + 1) * n + bcol], v11 = grid[(a + 1) * n + bcol + 1];
                        if (!vpush(&vb, v00) || !vpush(&vb, v10) || !vpush(&vb, v11) ||
                            !vpush(&vb, v00) || !vpush(&vb, v11) || !vpush(&vb, v01)) {
                            free(grid);
                            FAIL("out of memory");
                        }
                    }
                free(grid);
                continue;
            }
            whm_vertex v0, va, vbx;
            vec3 p0 = face_vert(&B, f, 0);
            MKV(v0, p0, p0);
            for (int e = 1; e + 1 < f->num_edges; e++) {
                vec3 pa = face_vert(&B, f, e), pb = face_vert(&B, f, e + 1);
                MKV(va, pa, pa);
                MKV(vbx, pb, pb);
                if (!vpush(&vb, v0) || !vpush(&vb, va) || !vpush(&vb, vbx)) FAIL("out of memory");
            }
        }
        /* Emit batches (split to keep draw calls a sane size). */
        for (u32 s = start; s < vb.n; s += 30000) {
            u32 cnt = WH_MIN(30000u, vb.n - s);
            if (nbatches == batch_cap) {
                batch_cap = batch_cap ? batch_cap * 2 : 256;
                batches = realloc(batches, sizeof(whm_batch) * batch_cap);
                if (!batches) FAIL("out of memory");
            }
            whm_batch *bt = &batches[nbatches];
            bt->tex = (u16)recs[i].tex;
            bt->lm = (u16)recs[i].lm_page;
            bt->first = s;
            bt->count = cnt;
            for (int a = 0; a < 3; a++) { bt->mins[a] = 1e30f; bt->maxs[a] = -1e30f; }
            for (u32 q = s; q < s + cnt; q++)
                for (int a = 0; a < 3; a++) {
                    bt->mins[a] = WH_MIN(bt->mins[a], vb.v[q].pos[a]);
                    bt->maxs[a] = WH_MAX(bt->maxs[a], vb.v[q].pos[a]);
                }
            whm_model *om = &omodels[recs[i].model];
            if (!om->num_batches) om->first_batch = nbatches;
            om->num_batches++;
            nbatches++;
        }
        i = j;
    }

    /* --- Collision brushes per model ---------------------------------------- */
    if (progress) progress(800, "Building collision");
    mark = malloc(B.nbrushes + 1);
    blist = malloc(sizeof(u32) * (B.nbrushes + 1));
    obrushes = malloc(sizeof(whm_brush) * (B.nbrushes + 1));
    osides = malloc(sizeof(whm_side) * (B.nsides + 1));
    if (!mark || !blist || !obrushes || !osides) FAIL("out of memory");
    for (u32 m = 0; m < B.nmodels; m++) {
        memset(mark, 0, B.nbrushes + 1);
        u32 nb = 0;
        collect_brushes(&B, B.models[m].headnode, mark, blist, &nb, 0);
        omodels[m].first_brush = nobrushes;
        for (u32 k = 0; k < nb; k++) {
            const d_brush *db = &B.brushes[blist[k]];
            if (m == 0 && !(db->contents & (CONTENTS_SOLID | CONTENTS_WINDOW | CONTENTS_GRATE |
                                            CONTENTS_PLAYERCLIP | CONTENTS_MOVEABLE)))
                continue;
            if (db->first_side < 0 || (u32)(db->first_side + db->num_sides) > B.nsides || db->num_sides < 4) continue;
            whm_brush *ob = &obrushes[nobrushes];
            ob->first_side = nosides;
            ob->num_sides = (u32)db->num_sides;
            ob->contents = (u32)db->contents;
            for (int a = 0; a < 3; a++) {
                ob->mins[a] = B.models[m].mins[a] - 1;
                ob->maxs[a] = B.models[m].maxs[a] + 1;
            }
            for (s32 sdx = 0; sdx < db->num_sides; sdx++) {
                const d_brushside *bs = &B.sides[db->first_side + sdx];
                whm_side *os = &osides[nosides++];
                os->plane = bs->plane;
                os->flags = bs->bevel ? WHM_SIDE_BEVEL : 0;
                os->tex = 0xffff;
                if (bs->texinfo < 0 || (u32)bs->texinfo >= B.ntexinfo) {
                    os->flags |= WHM_SIDE_NODRAW | WHM_SIDE_NOPORTAL;
                } else {
                    const d_texinfo *ti = &B.texinfo[bs->texinfo];
                    if (ti->flags & SURF_NOPORTAL) os->flags |= WHM_SIDE_NOPORTAL;
                    if (ti->flags & (SURF_SKY | SURF_SKY2D)) os->flags |= WHM_SIDE_SKY | WHM_SIDE_NOPORTAL;
                    if (ti->flags & SURF_NODRAW) os->flags |= WHM_SIDE_NODRAW | WHM_SIDE_NOPORTAL;
                    if (ti->texdata >= 0 && (u32)ti->texdata < B.ntexdata) {
                        if (td_flags[ti->texdata] & WHM_TF_NOPORTAL) os->flags |= WHM_SIDE_NOPORTAL;
                        if (td_tex[ti->texdata] >= 0) os->tex = (u16)td_tex[ti->texdata];
                    }
                }
                if (bs->plane < B.nplanes) {
                    const d_plane *pl = &B.planes[bs->plane];
                    for (int a = 0; a < 3; a++) {
                        if (pl->n[a] == 1.0f) ob->maxs[a] = WH_MIN(ob->maxs[a], pl->d);
                        if (pl->n[a] == -1.0f) ob->mins[a] = WH_MAX(ob->mins[a], -pl->d);
                    }
                }
            }
            nobrushes++;
        }
        omodels[m].num_brushes = nobrushes - omodels[m].first_brush;
    }

    /* --- Write the remaining sections ---------------------------------------- */
    if (progress) progress(900, "Writing");
    H.magic = WHM_MAGIC;
    H.version = WHM_VERSION;
    wh_strlcpy(H.map, map, sizeof(H.map));
    H.tex_max_dim = (u32)max_dim;
    H.s[WHM_S_LIGHTMAPS].count = (u32)lp.npages;
    H.s[WHM_S_LIGHTMAPS].offset = lp.npages ? lp.page_ofs[0] : 0;
#define WSEC(id, ptr, cnt, elsz)                                               \
    do {                                                                       \
        H.s[id].count = (cnt);                                                 \
        H.s[id].offset = (u32)ftell(out);                                      \
        if ((cnt) && fwrite((ptr), (elsz), (cnt), out) != (cnt)) FAIL("write failed"); \
    } while (0)
    /* Lightmap pages were written in order, but texture blobs may sit between
     * them only before the first page, so pages are contiguous. */
    WSEC(WHM_S_TEXTURES, texs, ntex, sizeof(whm_texture));
    WSEC(WHM_S_VERTS, vb.v, vb.n, sizeof(whm_vertex));
    WSEC(WHM_S_BATCHES, batches, nbatches, sizeof(whm_batch));
    WSEC(WHM_S_MODELS, omodels, B.nmodels, sizeof(whm_model));
    {
        whm_plane *op = malloc(sizeof(whm_plane) * (B.nplanes + 1));
        if (!op) FAIL("out of memory");
        for (u32 i = 0; i < B.nplanes; i++) {
            memcpy(op[i].n, B.planes[i].n, 12);
            op[i].d = B.planes[i].d;
        }
        H.s[WHM_S_PLANES].count = B.nplanes;
        H.s[WHM_S_PLANES].offset = (u32)ftell(out);
        bool wok = !B.nplanes || fwrite(op, sizeof(whm_plane), B.nplanes, out) == B.nplanes;
        free(op);
        if (!wok) FAIL("write failed");
    }
    WSEC(WHM_S_BRUSHES, obrushes, nobrushes, sizeof(whm_brush));
    WSEC(WHM_S_SIDES, osides, nosides, sizeof(whm_side));
    {
        u32 elen = (u32)strnlen(B.ents, B.nents);
        H.s[WHM_S_ENTITIES].count = elen;
        H.s[WHM_S_ENTITIES].offset = (u32)ftell(out);
        if (elen && fwrite(B.ents, 1, elen, out) != elen) FAIL("write failed");
        u8 zero[4] = { 0, 0, 0, 0 };
        fwrite(zero, 1, 4, out);
    }
    fseek(out, 0, SEEK_SET);
    if (fwrite(&H, sizeof(H), 1, out) != 1) FAIL("write failed");
    if (fclose(out) != 0) { out = NULL; FAIL("write failed"); }
    out = NULL;
    if (progress) progress(1000, "Done");
    ok = true;
    goto cleanup;

fail:
    if (out) { fclose(out); out = NULL; }
    remove(out_path);
cleanup:
    if (pak_mount >= 0) fs_unmount(pak_mount);
    fs_close(&rd.f);
    free(lp.rgba);
    free(lp.page_ofs);
    free(vb.v);
    free(recs);
    free(texs);
    free(td_tex);
    free(td_flags);
    free(batches);
    free(omodels);
    free(obrushes);
    free(osides);
    free(mark);
    free(blist);
    free(B.planes); free(B.texdata); free(B.strdata); free(B.strtab); free(B.texinfo);
    free(B.verts); free(B.edges); free(B.surfedges); free(B.faces); free(B.models);
    free(B.brushes); free(B.sides); free(B.nodes); free(B.leafs); free(B.leafbrushes);
    free(B.dispinfo); free(B.dispverts); free(B.lighting); free(B.ents);
    return ok;
}
