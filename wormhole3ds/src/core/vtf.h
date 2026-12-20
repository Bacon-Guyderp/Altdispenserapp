/*
 * VTF (Valve Texture Format) decoding and 3DS GPU texture encoding.
 */
#ifndef WH_VTF_H
#define WH_VTF_H

#include "common.h"

/* Load a .vtf from the game filesystem, choosing the largest mip level whose
 * size is at most max_dim, and decode it to RGBA8 (malloc'd). Only the chosen
 * mip is read from disk. */
bool vtf_load_rgba(const char *path, int max_dim, u8 **rgba, int *w, int *h, bool *has_alpha);

/* Decode one image of the given VTF format to RGBA8. */
bool vtf_decode(int fmt, const u8 *src, int w, int h, u8 *dst);
u32  vtf_image_size(int fmt, int w, int h);

/* Resize to power-of-two dimensions in [8, max_dim] (box filter / nearest). */
u8  *tex_fit_pow2(const u8 *rgba, int w, int h, int max_dim, int *ow, int *oh);

enum { WH_TEX_RGB565 = 0, WH_TEX_RGBA4444 = 1 };
/* Encode RGBA8 (top row first) into the 3DS tiled layout. out must hold w*h*2 bytes. */
void tex_encode_3ds(const u8 *rgba, int w, int h, int fmt, u8 *out);

#endif
