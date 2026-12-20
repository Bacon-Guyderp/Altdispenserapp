#include "vtf.h"
#include "fs.h"
#include <stdlib.h>

enum {
    IMG_RGBA8888 = 0, IMG_ABGR8888, IMG_RGB888, IMG_BGR888, IMG_RGB565, IMG_I8, IMG_IA88, IMG_P8,
    IMG_A8, IMG_RGB888_BS, IMG_BGR888_BS, IMG_ARGB8888, IMG_BGRA8888, IMG_DXT1, IMG_DXT3, IMG_DXT5,
    IMG_BGRX8888, IMG_BGR565, IMG_BGRX5551, IMG_BGRA4444, IMG_DXT1_1BIT, IMG_BGRA5551, IMG_UV88,
    IMG_UVWQ8888, IMG_RGBA16F, IMG_RGBA16, IMG_UVLX8888
};

static int bpp(int fmt)
{
    switch (fmt) {
    case IMG_RGBA8888: case IMG_ABGR8888: case IMG_ARGB8888: case IMG_BGRA8888: case IMG_BGRX8888:
    case IMG_UVWQ8888: case IMG_UVLX8888: return 4;
    case IMG_RGB888: case IMG_BGR888: case IMG_RGB888_BS: case IMG_BGR888_BS: return 3;
    case IMG_RGB565: case IMG_BGR565: case IMG_IA88: case IMG_BGRX5551: case IMG_BGRA4444:
    case IMG_BGRA5551: case IMG_UV88: return 2;
    case IMG_I8: case IMG_P8: case IMG_A8: return 1;
    case IMG_RGBA16F: case IMG_RGBA16: return 8;
    default: return 0;
    }
}

u32 vtf_image_size(int fmt, int w, int h)
{
    if (w < 1) w = 1;
    if (h < 1) h = 1;
    if (fmt == IMG_DXT1 || fmt == IMG_DXT1_1BIT) return (u32)((w + 3) / 4) * ((h + 3) / 4) * 8;
    if (fmt == IMG_DXT3 || fmt == IMG_DXT5) return (u32)((w + 3) / 4) * ((h + 3) / 4) * 16;
    return (u32)w * h * bpp(fmt);
}

static void c565(u16 c, u8 *o)
{
    o[0] = (u8)(((c >> 11) & 31) * 255 / 31);
    o[1] = (u8)(((c >> 5) & 63) * 255 / 63);
    o[2] = (u8)((c & 31) * 255 / 31);
}

static void dxt_color_block(const u8 *b, u8 pal[4][4], bool dxt1)
{
    u16 c0 = (u16)(b[0] | (b[1] << 8)), c1 = (u16)(b[2] | (b[3] << 8));
    c565(c0, pal[0]);
    c565(c1, pal[1]);
    pal[0][3] = pal[1][3] = 255;
    if (c0 > c1 || !dxt1) {
        for (int i = 0; i < 3; i++) {
            pal[2][i] = (u8)((2 * pal[0][i] + pal[1][i]) / 3);
            pal[3][i] = (u8)((pal[0][i] + 2 * pal[1][i]) / 3);
        }
        pal[2][3] = pal[3][3] = 255;
    } else {
        for (int i = 0; i < 3; i++) {
            pal[2][i] = (u8)((pal[0][i] + pal[1][i]) / 2);
            pal[3][i] = 0;
        }
        pal[2][3] = 255;
        pal[3][3] = 0;
    }
}

static void decode_dxt(int fmt, const u8 *src, int w, int h, u8 *dst)
{
    int bw = (w + 3) / 4, bh = (h + 3) / 4;
    for (int by = 0; by < bh; by++)
        for (int bx = 0; bx < bw; bx++) {
            u8 alpha[16];
            const u8 *cb = src;
            if (fmt == IMG_DXT3) {
                for (int i = 0; i < 16; i++) {
                    int nib = (src[i / 2] >> ((i & 1) * 4)) & 15;
                    alpha[i] = (u8)(nib * 17);
                }
                cb = src + 8;
            } else if (fmt == IMG_DXT5) {
                u8 a0 = src[0], a1 = src[1];
                u8 ap[8];
                ap[0] = a0;
                ap[1] = a1;
                if (a0 > a1) {
                    for (int i = 1; i < 7; i++) ap[i + 1] = (u8)(((7 - i) * a0 + i * a1) / 7);
                } else {
                    for (int i = 1; i < 5; i++) ap[i + 1] = (u8)(((5 - i) * a0 + i * a1) / 5);
                    ap[6] = 0;
                    ap[7] = 255;
                }
                uint64_t bits = 0;
                for (int i = 0; i < 6; i++) bits |= (uint64_t)src[2 + i] << (8 * i);
                for (int i = 0; i < 16; i++) alpha[i] = ap[(bits >> (3 * i)) & 7];
                cb = src + 8;
            } else {
                memset(alpha, 255, 16);
            }
            u8 pal[4][4];
            dxt_color_block(cb, pal, fmt == IMG_DXT1 || fmt == IMG_DXT1_1BIT);
            u32 idx = (u32)cb[4] | ((u32)cb[5] << 8) | ((u32)cb[6] << 16) | ((u32)cb[7] << 24);
            for (int py = 0; py < 4; py++)
                for (int px = 0; px < 4; px++) {
                    int x = bx * 4 + px, y = by * 4 + py;
                    int i = py * 4 + px;
                    if (x >= w || y >= h) continue;
                    const u8 *c = pal[(idx >> (2 * i)) & 3];
                    u8 *o = dst + (y * w + x) * 4;
                    o[0] = c[0];
                    o[1] = c[1];
                    o[2] = c[2];
                    o[3] = (fmt == IMG_DXT1 || fmt == IMG_DXT1_1BIT) ? c[3] : alpha[i];
                }
            src += (fmt == IMG_DXT1 || fmt == IMG_DXT1_1BIT) ? 8 : 16;
        }
}

static float half_to_float(u16 h)
{
    int e = (h >> 10) & 31, m = h & 1023;
    float v = e == 0 ? ldexpf((float)m, -24) : ldexpf((float)(m | 1024), e - 25);
    return (h & 0x8000) ? -v : v;
}

bool vtf_decode(int fmt, const u8 *s, int w, int h, u8 *d)
{
    if (fmt == IMG_DXT1 || fmt == IMG_DXT1_1BIT || fmt == IMG_DXT3 || fmt == IMG_DXT5) {
        decode_dxt(fmt, s, w, h, d);
        return true;
    }
    int n = w * h;
    for (int i = 0; i < n; i++, d += 4) {
        u8 r = 255, g = 255, b = 255, a = 255;
        switch (fmt) {
        case IMG_RGBA8888: r = s[0]; g = s[1]; b = s[2]; a = s[3]; s += 4; break;
        case IMG_ABGR8888: a = s[0]; b = s[1]; g = s[2]; r = s[3]; s += 4; break;
        case IMG_ARGB8888: a = s[0]; r = s[1]; g = s[2]; b = s[3]; s += 4; break;
        case IMG_BGRA8888: b = s[0]; g = s[1]; r = s[2]; a = s[3]; s += 4; break;
        case IMG_BGRX8888: b = s[0]; g = s[1]; r = s[2]; s += 4; break;
        case IMG_UVWQ8888: case IMG_UVLX8888: r = s[0]; g = s[1]; b = s[2]; s += 4; break;
        case IMG_RGB888: case IMG_RGB888_BS: r = s[0]; g = s[1]; b = s[2]; s += 3; break;
        case IMG_BGR888: case IMG_BGR888_BS: b = s[0]; g = s[1]; r = s[2]; s += 3; break;
        case IMG_RGB565: { u8 c[3]; c565((u16)(s[0] | (s[1] << 8)), c); r = c[0]; g = c[1]; b = c[2]; s += 2; break; }
        case IMG_BGR565: { u8 c[3]; c565((u16)(s[0] | (s[1] << 8)), c); b = c[0]; g = c[1]; r = c[2]; s += 2; break; }
        case IMG_BGRX5551: case IMG_BGRA5551: {
            u16 c = (u16)(s[0] | (s[1] << 8));
            b = (u8)((c & 31) * 255 / 31); g = (u8)(((c >> 5) & 31) * 255 / 31); r = (u8)(((c >> 10) & 31) * 255 / 31);
            if (fmt == IMG_BGRA5551) a = (c & 0x8000) ? 255 : 0;
            s += 2;
            break;
        }
        case IMG_BGRA4444: {
            u16 c = (u16)(s[0] | (s[1] << 8));
            b = (u8)((c & 15) * 17); g = (u8)(((c >> 4) & 15) * 17); r = (u8)(((c >> 8) & 15) * 17); a = (u8)(((c >> 12) & 15) * 17);
            s += 2;
            break;
        }
        case IMG_IA88: r = g = b = s[0]; a = s[1]; s += 2; break;
        case IMG_UV88: r = s[0]; g = s[1]; b = 255; s += 2; break;
        case IMG_I8: case IMG_P8: r = g = b = s[0]; s += 1; break;
        case IMG_A8: r = g = b = 255; a = s[0]; s += 1; break;
        case IMG_RGBA16F: {
            float c[4];
            for (int k = 0; k < 4; k++) c[k] = half_to_float((u16)(s[k * 2] | (s[k * 2 + 1] << 8)));
            r = (u8)WH_CLAMP(c[0] * 255.0f, 0, 255); g = (u8)WH_CLAMP(c[1] * 255.0f, 0, 255);
            b = (u8)WH_CLAMP(c[2] * 255.0f, 0, 255); a = (u8)WH_CLAMP(c[3] * 255.0f, 0, 255);
            s += 8;
            break;
        }
        case IMG_RGBA16: r = s[1]; g = s[3]; b = s[5]; a = s[7]; s += 8; break;
        default: return false;
        }
        d[0] = r; d[1] = g; d[2] = b; d[3] = a;
    }
    return true;
}

static u32 rd32(const u8 *p) { return p[0] | (p[1] << 8) | (p[2] << 16) | ((u32)p[3] << 24); }
static u16 rd16(const u8 *p) { return (u16)(p[0] | (p[1] << 8)); }

bool vtf_load_rgba(const char *path, int max_dim, u8 **rgba, int *ow, int *oh, bool *has_alpha)
{
    wh_file f;
    if (!fs_open(path, &f)) return false;
    u8 hdr[256];
    u32 hl = WH_MIN(f.size, (u32)sizeof(hdr));
    memset(hdr, 0, sizeof(hdr));
    if (hl < 64 || !fs_read(&f, 0, hl, hdr) || memcmp(hdr, "VTF\0", 4)) { fs_close(&f); return false; }
    u32 vmin = rd32(hdr + 8), hsize = rd32(hdr + 12);
    int w = rd16(hdr + 16), h = rd16(hdr + 18);
    u32 flags = rd32(hdr + 20);
    int frames = rd16(hdr + 24);
    int fmt = (int)rd32(hdr + 52);
    int mips = hdr[56];
    int lfmt = (int)rd32(hdr + 57);
    int lw = hdr[61], lh = hdr[62];
    int depth = (vmin >= 2) ? rd16(hdr + 63) : 1;
    if (depth < 1) depth = 1;
    if (frames < 1) frames = 1;
    if (mips < 1) mips = 1;
    int faces = (flags & 0x4000) ? (vmin < 5 ? 7 : 6) : 1;
    if ((flags & 0x4000) && vmin < 5 && rd16(hdr + 26) == 0xffff) faces = 6;
    if (vtf_image_size(fmt, 4, 4) == 0) { fs_close(&f); return false; }

    u32 data_ofs = hsize + ((lfmt >= 0 && lw && lh) ? vtf_image_size(lfmt, lw, lh) : 0);
    if (vmin >= 3) {
        u32 nres = rd32(hdr + 68);
        for (u32 i = 0; i < nres && 80 + i * 8 + 8 <= hl; i++) {
            const u8 *r = hdr + 80 + i * 8;
            if (r[0] == 0x30 && r[1] == 0 && r[2] == 0) data_ofs = rd32(r + 4);
        }
    }
    /* Pick mip: largest with max(w,h) <= max_dim, else the smallest available. */
    int mip = 0;
    while (mip < mips - 1 && WH_MAX(w >> mip, h >> mip) > max_dim) mip++;
    /* Offset: mips are stored smallest first. */
    u32 ofs = data_ofs;
    for (int m = mips - 1; m > mip; m--) {
        int mw = WH_MAX(1, w >> m), mh = WH_MAX(1, h >> m), md = WH_MAX(1, depth >> m);
        ofs += vtf_image_size(fmt, mw, mh) * (u32)frames * faces * md;
    }
    int mw = WH_MAX(1, w >> mip), mh = WH_MAX(1, h >> mip);
    u32 isz = vtf_image_size(fmt, mw, mh);
    u8 *raw = malloc(isz);
    u8 *out = malloc((size_t)mw * mh * 4);
    bool ok = raw && out && fs_read(&f, ofs, isz, raw) && vtf_decode(fmt, raw, mw, mh, out);
    fs_close(&f);
    free(raw);
    if (!ok) { free(out); return false; }
    *rgba = out;
    *ow = mw;
    *oh = mh;
    if (has_alpha) {
        bool a = false;
        for (int i = 0; i < mw * mh && !a; i++) a = out[i * 4 + 3] < 250;
        *has_alpha = a;
    }
    return true;
}

static int pow2_floor(int v)
{
    int p = 1;
    while (p * 2 <= v) p *= 2;
    return p;
}

u8 *tex_fit_pow2(const u8 *src, int w, int h, int max_dim, int *ow, int *oh)
{
    int nw = WH_CLAMP(pow2_floor(w), 8, max_dim), nh = WH_CLAMP(pow2_floor(h), 8, max_dim);
    u8 *dst = malloc((size_t)nw * nh * 4);
    if (!dst) return NULL;
    for (int y = 0; y < nh; y++) {
        int y0 = y * h / nh, y1 = WH_MAX(y0 + 1, (y + 1) * h / nh);
        for (int x = 0; x < nw; x++) {
            int x0 = x * w / nw, x1 = WH_MAX(x0 + 1, (x + 1) * w / nw);
            u32 acc[4] = { 0, 0, 0, 0 }, cnt = 0;
            for (int yy = y0; yy < y1 && yy < h; yy++)
                for (int xx = x0; xx < x1 && xx < w; xx++) {
                    const u8 *p = src + (yy * w + xx) * 4;
                    acc[0] += p[0]; acc[1] += p[1]; acc[2] += p[2]; acc[3] += p[3];
                    cnt++;
                }
            if (!cnt) cnt = 1;
            u8 *o = dst + (y * nw + x) * 4;
            for (int k = 0; k < 4; k++) o[k] = (u8)(acc[k] / cnt);
        }
    }
    *ow = nw;
    *oh = nh;
    return dst;
}

static inline u32 morton8(u32 x, u32 y)
{
    return (x & 1) | ((y & 1) << 1) | ((x & 2) << 1) | ((y & 2) << 2) | ((x & 4) << 2) | ((y & 4) << 3);
}

void tex_encode_3ds(const u8 *rgba, int w, int h, int fmt, u8 *out)
{
    u16 *o = (u16 *)out;
    /* The GPU's t=0 is the first row in memory, so the bottom image row goes first;
     * the converter writes texture coordinates as t = 1 - v to match. */
    for (int y = 0; y < h; y++) {
        const u8 *row = rgba + (size_t)(h - 1 - y) * w * 4;
        for (int x = 0; x < w; x++) {
            const u8 *p = row + x * 4;
            u16 v;
            if (fmt == WH_TEX_RGBA4444)
                v = (u16)(((p[0] >> 4) << 12) | ((p[1] >> 4) << 8) | ((p[2] >> 4) << 4) | (p[3] >> 4));
            else
                v = (u16)(((p[0] >> 3) << 11) | ((p[1] >> 2) << 5) | (p[2] >> 3));
            u32 tile = (u32)(y >> 3) * (w >> 3) + (x >> 3);
            o[tile * 64 + morton8(x & 7, y & 7)] = v;
        }
    }
}
