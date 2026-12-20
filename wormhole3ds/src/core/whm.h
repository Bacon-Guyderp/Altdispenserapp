/*
 * WHM: Wormhole3DS's converted-map format. Little-endian, 4-byte aligned, laid
 * out so the 3DS can load sections straight into memory. Produced from a BSP
 * and the user's own game files by bspconv.c (on the 3DS or on a PC).
 */
#ifndef WH_WHM_H
#define WH_WHM_H

#include "common.h"

#define WHM_MAGIC   0x314d4857u /* "WHM1" */
#define WHM_VERSION 3

#define WHM_LM_SIZE 256         /* lightmap page edge, RGB565 tiled */

typedef struct { u32 count, offset; } whm_section;

enum {
    WHM_S_TEXTURES, WHM_S_LIGHTMAPS, WHM_S_VERTS, WHM_S_BATCHES, WHM_S_MODELS,
    WHM_S_PLANES, WHM_S_BRUSHES, WHM_S_SIDES, WHM_S_ENTITIES, WHM_S_COUNT
};

typedef struct {
    u32 magic, version;
    char map[64];
    u32 tex_max_dim;
    whm_section s[WHM_S_COUNT]; /* ENTITIES: count = byte length of the text */
} whm_header;

/* Texture flags */
enum {
    WHM_TF_TRANSLUCENT = 1, WHM_TF_ALPHATEST = 2, WHM_TF_NOPORTAL = 4, WHM_TF_UNLIT = 8,
    WHM_TF_ADDITIVE = 16, WHM_TF_MISSING = 32, WHM_TF_NOCULL = 64
};

typedef struct {
    char name[48];
    u16 w, h;
    u8 fmt, flags;      /* fmt: WH_TEX_RGB565 / WH_TEX_RGBA4444 */
    u16 pad;
    u32 data_ofs, data_size;
} whm_texture;

typedef struct { float pos[3]; float uv[2]; float lm[2]; } whm_vertex;

typedef struct {
    u16 tex, lm;
    u32 first, count;
    float mins[3], maxs[3];
} whm_batch;

typedef struct {
    float mins[3], maxs[3], origin[3];
    u32 first_batch, num_batches, first_brush, num_brushes;
} whm_model;

typedef struct { float n[3], d; } whm_plane;

typedef struct {
    u32 first_side, num_sides, contents;
    float mins[3], maxs[3];
} whm_brush;

enum { WHM_SIDE_BEVEL = 1, WHM_SIDE_NOPORTAL = 2, WHM_SIDE_NODRAW = 4, WHM_SIDE_SKY = 8 };

typedef struct { u32 plane; u16 flags, tex; } whm_side;

/* Source brush contents bits used by the engine. */
enum {
    CONTENTS_SOLID = 0x1, CONTENTS_WINDOW = 0x2, CONTENTS_GRATE = 0x8, CONTENTS_WATER = 0x20,
    CONTENTS_MOVEABLE = 0x4000, CONTENTS_PLAYERCLIP = 0x10000, CONTENTS_MONSTERCLIP = 0x20000,
    CONTENTS_DETAIL = 0x8000000
};

typedef struct {
    int max_tex_dim;    /* 64..512; 128 suits an original 3DS */
} wh_convert_opts;

/* Convert maps/<map>.bsp (from the mounted game files) to out_path. */
bool whm_convert(const char *map, const char *out_path, const wh_convert_opts *opts,
                 wh_progress_fn progress, char *err, size_t errlen);

#endif
