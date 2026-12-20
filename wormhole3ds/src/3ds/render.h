#ifndef WH_RENDER_H
#define WH_RENDER_H

#include "../core/game.h"

bool render_init(void);
void render_exit(void);
/* Upload a loaded map's textures and lightmaps. */
bool render_load_world(const world *w, char *err, size_t errlen);
void render_unload_world(void);
void render_frame(const game *g);

typedef struct {
    u32 portal_color[2];   /* 0xRRGGBB, rim colours of the primary/secondary portal */
    float fov;             /* vertical field of view in degrees */
} render_settings;
extern render_settings g_render_settings;

#endif
