#include "world.h"
#include <stdlib.h>
#include <stdio.h>

static void *read_sec(FILE *f, const whm_section *s, size_t elsz, wh_alloc_fn alloc, size_t extra)
{
    size_t bytes = (size_t)s->count * elsz;
    void *p = alloc ? alloc(bytes + extra) : malloc(bytes + extra);
    if (!p) return NULL;
    memset((u8 *)p + bytes, 0, extra);
    if (!bytes) return p;
    if (fseek(f, (long)s->offset, SEEK_SET) != 0 || fread(p, 1, bytes, f) != bytes) {
        if (!alloc) free(p);
        return NULL;
    }
    return p;
}

bool world_load(world *w, const char *path, wh_alloc_fn valloc, wh_free_fn vfree, char *err, size_t errlen)
{
    memset(w, 0, sizeof(*w));
    FILE *f = fopen(path, "rb");
    if (!f) { snprintf(err, errlen, "cannot open %s", path); return false; }
    if (fread(&w->hdr, sizeof(w->hdr), 1, f) != 1 || w->hdr.magic != WHM_MAGIC || w->hdr.version != WHM_VERSION) {
        fclose(f);
        snprintf(err, errlen, "%s is not a current converted map", path);
        return false;
    }
    wh_strlcpy(w->path, path, sizeof(w->path));
    w->vfree = vfree;
    const whm_section *s = w->hdr.s;
    w->tex = read_sec(f, &s[WHM_S_TEXTURES], sizeof(whm_texture), NULL, 0);
    w->verts = read_sec(f, &s[WHM_S_VERTS], sizeof(whm_vertex), valloc, 0);
    w->batches = read_sec(f, &s[WHM_S_BATCHES], sizeof(whm_batch), NULL, 0);
    w->models = read_sec(f, &s[WHM_S_MODELS], sizeof(whm_model), NULL, 0);
    w->planes = read_sec(f, &s[WHM_S_PLANES], sizeof(whm_plane), NULL, 0);
    w->brushes = read_sec(f, &s[WHM_S_BRUSHES], sizeof(whm_brush), NULL, 0);
    w->sides = read_sec(f, &s[WHM_S_SIDES], sizeof(whm_side), NULL, 0);
    w->ents = read_sec(f, &s[WHM_S_ENTITIES], 1, NULL, 1);
    fclose(f);
    w->ntex = s[WHM_S_TEXTURES].count;
    w->nverts = s[WHM_S_VERTS].count;
    w->nbatches = s[WHM_S_BATCHES].count;
    w->nmodels = s[WHM_S_MODELS].count;
    w->nplanes = s[WHM_S_PLANES].count;
    w->nbrushes = s[WHM_S_BRUSHES].count;
    w->nsides = s[WHM_S_SIDES].count;
    w->nents = s[WHM_S_ENTITIES].count;
    w->lm_pages = s[WHM_S_LIGHTMAPS].count;
    if (!w->tex || !w->verts || !w->batches || !w->models || !w->planes || !w->brushes || !w->sides || !w->ents ||
        !w->nmodels) {
        snprintf(err, errlen, "%s is damaged or memory ran out", path);
        world_free(w);
        return false;
    }
    /* Validate indices so a damaged file can't crash the game. */
    for (u32 i = 0; i < w->nbatches; i++) {
        whm_batch *b = &w->batches[i];
        if (b->first > w->nverts || b->count > w->nverts - b->first || b->tex >= w->ntex || b->lm >= w->lm_pages) b->count = 0;
    }
    for (u32 i = 0; i < w->nmodels; i++) {
        whm_model *m = &w->models[i];
        if (m->first_batch > w->nbatches || m->num_batches > w->nbatches - m->first_batch) m->num_batches = 0;
        if (m->first_brush > w->nbrushes || m->num_brushes > w->nbrushes - m->first_brush) m->num_brushes = 0;
    }
    for (u32 i = 0; i < w->nbrushes; i++) {
        whm_brush *b = &w->brushes[i];
        if (b->first_side > w->nsides || b->num_sides > w->nsides - b->first_side) b->num_sides = 0;
    }
    for (u32 i = 0; i < w->nsides; i++)
        if (w->sides[i].plane >= w->nplanes) w->sides[i].plane = 0;
    return true;
}

void world_free(world *w)
{
    free(w->tex);
    if (w->vfree) w->vfree(w->verts); else free(w->verts);
    free(w->batches);
    free(w->models);
    free(w->planes);
    free(w->brushes);
    free(w->sides);
    free(w->ents);
    memset(w, 0, sizeof(*w));
}

bool world_read(const world *w, u32 offset, u32 size, void *dst)
{
    FILE *f = fopen(w->path, "rb");
    if (!f) return false;
    bool ok = fseek(f, (long)offset, SEEK_SET) == 0 && fread(dst, 1, size, f) == size;
    fclose(f);
    return ok;
}

/* ------------------------------------------------------------------------ */

#define DIST_EPSILON 0.03125f

void trace_env_init(trace_env *e, const world *w)
{
    memset(e, 0, sizeof(*e));
    e->w = w;
    e->world_solid = true;
}

typedef struct {
    vec3 start, end, mins, maxs;
    vec3 bmin, bmax; /* swept bounds */
    trace_t *tr;
} tracework;

/* Clip a moving box against a convex set of planes (inside: dot(n,x) <= d). */
static void clip_planes(tracework *tw, const whm_plane *const *pl, const vec3 *ofs, int n, int model, int brush,
                        const int *side_ids, u32 contents)
{
    float enter = -1.0f, leave = 1.0f;
    bool startout = false, getout = false;
    int clip = -1;
    vec3 start = v3_sub(tw->start, *ofs), end = v3_sub(tw->end, *ofs);
    for (int i = 0; i < n; i++) {
        const whm_plane *p = pl[i];
        vec3 nn = v3(p->n[0], p->n[1], p->n[2]);
        vec3 o = v3(nn.x < 0 ? tw->maxs.x : tw->mins.x, nn.y < 0 ? tw->maxs.y : tw->mins.y,
                    nn.z < 0 ? tw->maxs.z : tw->mins.z);
        float dist = p->d - v3_dot(o, nn);
        float d1 = v3_dot(start, nn) - dist, d2 = v3_dot(end, nn) - dist;
        if (d2 > 0) getout = true;
        if (d1 > 0) startout = true;
        if (d1 > 0 && (d2 >= DIST_EPSILON || d2 >= d1)) return;
        if (d1 <= 0 && d2 <= 0) continue;
        if (d1 > d2) {
            float f = (d1 - DIST_EPSILON) / (d1 - d2);
            if (f < 0) f = 0;
            if (f > enter) { enter = f; clip = i; }
        } else {
            float f = (d1 + DIST_EPSILON) / (d1 - d2);
            if (f > 1) f = 1;
            if (f < leave) leave = f;
        }
    }
    trace_t *tr = tw->tr;
    if (!startout) {
        tr->startsolid = true;
        if (!getout) { tr->allsolid = true; tr->fraction = 0; }
        tr->model = model;
        tr->brush = brush;
        tr->contents = contents;
        return;
    }
    if (enter < leave && enter > -1 && enter < tr->fraction && clip >= 0) {
        tr->fraction = enter;
        tr->normal = v3(pl[clip]->n[0], pl[clip]->n[1], pl[clip]->n[2]);
        tr->plane_d = pl[clip]->d + v3_dot(tr->normal, *ofs);
        tr->model = model;
        tr->brush = brush;
        tr->side = side_ids ? side_ids[clip] : -1;
        tr->contents = contents;
    }
}

static bool brush_in_hole(const trace_env *e, const whm_brush *b)
{
    const world *w = e->w;
    for (int h = 0; h < e->nholes; h++) {
        vec3 o = e->hole_o[h], n = e->hole_n[h];
        if (o.x < b->mins[0] - 2 || o.x > b->maxs[0] + 2 || o.y < b->mins[1] - 2 || o.y > b->maxs[1] + 2 ||
            o.z < b->mins[2] - 2 || o.z > b->maxs[2] + 2)
            continue;
        float od = v3_dot(o, n);
        for (u32 s = 0; s < b->num_sides; s++) {
            const whm_plane *p = &w->planes[w->sides[b->first_side + s].plane];
            if (p->n[0] * n.x + p->n[1] * n.y + p->n[2] * n.z > 0.99f && fabsf(p->d - od) < 2.0f) return true;
        }
    }
    return false;
}

static void trace_model(const trace_env *e, tracework *tw, int model, vec3 ofs, u32 mask)
{
    const world *w = e->w;
    if (model < 0 || (u32)model >= w->nmodels) return;
    const whm_model *m = &w->models[model];
    const whm_plane *pl[64];
    int sid[64];
    for (u32 bi = m->first_brush; bi < m->first_brush + m->num_brushes; bi++) {
        const whm_brush *b = &w->brushes[bi];
        if (model == 0 && !(b->contents & mask)) continue;
        if (tw->bmax.x < b->mins[0] + ofs.x || tw->bmin.x > b->maxs[0] + ofs.x ||
            tw->bmax.y < b->mins[1] + ofs.y || tw->bmin.y > b->maxs[1] + ofs.y ||
            tw->bmax.z < b->mins[2] + ofs.z || tw->bmin.z > b->maxs[2] + ofs.z)
            continue;
        if (model == 0 && e->nholes && brush_in_hole(e, b)) continue;
        int n = (int)WH_MIN(b->num_sides, 64u);
        for (int s = 0; s < n; s++) {
            sid[s] = (int)(b->first_side + s);
            pl[s] = &w->planes[w->sides[sid[s]].plane];
        }
        clip_planes(tw, pl, &ofs, n, model, (int)bi, sid, b->contents);
        if (tw->tr->allsolid) return;
    }
}

void trace_box(const trace_env *e, vec3 start, vec3 end, vec3 mins, vec3 maxs, u32 mask, trace_t *tr)
{
    memset(tr, 0, sizeof(*tr));
    tr->fraction = 1.0f;
    tr->model = -1;
    tr->brush = -1;
    tr->side = -1;
    tracework tw;
    tw.start = start;
    tw.end = end;
    tw.mins = mins;
    tw.maxs = maxs;
    tw.tr = tr;
    tw.bmin = v3(WH_MIN(start.x, end.x) + mins.x - 1, WH_MIN(start.y, end.y) + mins.y - 1, WH_MIN(start.z, end.z) + mins.z - 1);
    tw.bmax = v3(WH_MAX(start.x, end.x) + maxs.x + 1, WH_MAX(start.y, end.y) + maxs.y + 1, WH_MAX(start.z, end.z) + maxs.z + 1);
    vec3 zero = v3(0, 0, 0);
    if (e->world_solid) trace_model(e, &tw, 0, zero, mask);
    for (int i = 0; i < e->nmodels && !tr->allsolid; i++) trace_model(e, &tw, e->model[i], e->offset[i], mask);
    for (int i = 0; i < e->nextra && !tr->allsolid; i++) {
        const whm_plane *pl[8];
        for (int k = 0; k < e->extra[i].n; k++) pl[k] = &e->extra[i].p[k];
        clip_planes(&tw, pl, &zero, e->extra[i].n, -2, -1, NULL, CONTENTS_SOLID);
    }
    if (tr->fraction == 1.0f)
        tr->end = end;
    else
        tr->end = v3_lerp(start, end, tr->fraction);
}

static bool brush_overlaps(const world *w, const whm_brush *b, vec3 ofs, vec3 mins, vec3 maxs)
{
    if (maxs.x < b->mins[0] + ofs.x || mins.x > b->maxs[0] + ofs.x || maxs.y < b->mins[1] + ofs.y ||
        mins.y > b->maxs[1] + ofs.y || maxs.z < b->mins[2] + ofs.z || mins.z > b->maxs[2] + ofs.z)
        return false;
    for (u32 s = 0; s < b->num_sides; s++) {
        const whm_plane *p = &w->planes[w->sides[b->first_side + s].plane];
        vec3 n = v3(p->n[0], p->n[1], p->n[2]);
        /* nearest corner of the box along -n */
        vec3 c = v3(n.x < 0 ? maxs.x : mins.x, n.y < 0 ? maxs.y : mins.y, n.z < 0 ? maxs.z : mins.z);
        if (v3_dot(n, v3_sub(c, ofs)) > p->d) return false;
    }
    return true;
}

bool model_overlaps_box(const world *w, int model, vec3 ofs, vec3 mins, vec3 maxs)
{
    if (model < 0 || (u32)model >= w->nmodels) return false;
    const whm_model *m = &w->models[model];
    for (u32 bi = m->first_brush; bi < m->first_brush + m->num_brushes; bi++)
        if (brush_overlaps(w, &w->brushes[bi], ofs, mins, maxs)) return true;
    return false;
}

bool model_contains_point(const world *w, int model, vec3 ofs, vec3 p)
{
    return model_overlaps_box(w, model, ofs, p, p);
}
