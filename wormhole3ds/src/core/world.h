/*
 * A converted map loaded for play, and brush collision against it.
 */
#ifndef WH_WORLD_H
#define WH_WORLD_H

#include "whm.h"
#include <stdio.h>

typedef struct {
    whm_header hdr;
    char path[256];
    whm_texture *tex;   u32 ntex;
    whm_vertex *verts;  u32 nverts;   /* allocated with the platform's vertex allocator */
    whm_batch *batches; u32 nbatches;
    whm_model *models;  u32 nmodels;
    whm_plane *planes;  u32 nplanes;
    whm_brush *brushes; u32 nbrushes;
    whm_side *sides;    u32 nsides;
    char *ents;         u32 nents;
    u32 lm_pages;
    void (*vfree)(void *);
} world;

typedef void *(*wh_alloc_fn)(size_t);
typedef void (*wh_free_fn)(void *);

bool world_load(world *w, const char *path, wh_alloc_fn valloc, wh_free_fn vfree, char *err, size_t errlen);
void world_free(world *w);
/* Read raw bytes (texture / lightmap data) from the map file. */
bool world_read(const world *w, u32 offset, u32 size, void *dst);

/* ------------------------------------------------------------------------ */
/* Collision                                                                */
/* ------------------------------------------------------------------------ */

#define TRACE_MAX_MODELS 64
#define TRACE_MAX_HOLES 4
#define TRACE_MAX_EXTRA 16

typedef struct { whm_plane p[8]; int n; } extra_brush;

/* What a trace collides with. */
typedef struct {
    const world *w;
    int nmodels;                       /* solid brush models besides the world */
    int model[TRACE_MAX_MODELS];
    vec3 offset[TRACE_MAX_MODELS];
    bool world_solid;                  /* include model 0 */
    int nholes;                        /* portal openings: wall brushes behind them are skipped */
    vec3 hole_o[TRACE_MAX_HOLES], hole_n[TRACE_MAX_HOLES];
    int nextra;                        /* extra convex volumes (portal tunnel walls) */
    extra_brush extra[TRACE_MAX_EXTRA];
} trace_env;

typedef struct {
    float fraction;
    vec3 end;
    vec3 normal;
    float plane_d;
    bool startsolid, allsolid;
    int model;      /* -1 none, 0 world, else brush model index; -2 extra volume */
    int brush;      /* index into world->brushes */
    int side;       /* index into world->sides */
    u32 contents;
} trace_t;

void trace_env_init(trace_env *e, const world *w);
void trace_box(const trace_env *e, vec3 start, vec3 end, vec3 mins, vec3 maxs, u32 mask, trace_t *tr);
static inline void trace_ray(const trace_env *e, vec3 start, vec3 end, u32 mask, trace_t *tr)
{
    trace_box(e, start, end, v3(0, 0, 0), v3(0, 0, 0), mask, tr);
}

/* Does an AABB (absolute) overlap any brush of a brush model (moved by offset)? */
bool model_overlaps_box(const world *w, int model, vec3 offset, vec3 mins, vec3 maxs);
bool model_contains_point(const world *w, int model, vec3 offset, vec3 p);

#define MASK_PLAYERSOLID (CONTENTS_SOLID | CONTENTS_WINDOW | CONTENTS_GRATE | CONTENTS_PLAYERCLIP | CONTENTS_MOVEABLE)
#define MASK_PORTALSHOT  (CONTENTS_SOLID | CONTENTS_WINDOW | CONTENTS_MOVEABLE)
#define MASK_OBJECTSOLID (CONTENTS_SOLID | CONTENTS_WINDOW | CONTENTS_GRATE | CONTENTS_MOVEABLE)

#endif
