#include "common.h"
#include <stdio.h>
#include <stdarg.h>
#include <ctype.h>

static wh_log_fn g_log;

void wh_set_log(wh_log_fn fn) { g_log = fn; }

void wh_log(const char *fmt, ...)
{
    char buf[512];
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    if (g_log)
        g_log(buf);
    else
        fprintf(stderr, "%s\n", buf);
}

void mat4_identity(mat4 *o)
{
    memset(o, 0, sizeof(*o));
    o->m[0] = o->m[5] = o->m[10] = o->m[15] = 1.0f;
}

void mat4_mul(mat4 *o, const mat4 *a, const mat4 *b)
{
    mat4 r;
    for (int i = 0; i < 4; i++)
        for (int j = 0; j < 4; j++) {
            float s = 0;
            for (int k = 0; k < 4; k++) s += a->m[i * 4 + k] * b->m[k * 4 + j];
            r.m[i * 4 + j] = s;
        }
    *o = r;
}

bool mat4_inverse(mat4 *o, const mat4 *a)
{
    const float *m = a->m;
    float inv[16];
    inv[0] = m[5] * m[10] * m[15] - m[5] * m[11] * m[14] - m[9] * m[6] * m[15] + m[9] * m[7] * m[14] + m[13] * m[6] * m[11] - m[13] * m[7] * m[10];
    inv[4] = -m[4] * m[10] * m[15] + m[4] * m[11] * m[14] + m[8] * m[6] * m[15] - m[8] * m[7] * m[14] - m[12] * m[6] * m[11] + m[12] * m[7] * m[10];
    inv[8] = m[4] * m[9] * m[15] - m[4] * m[11] * m[13] - m[8] * m[5] * m[15] + m[8] * m[7] * m[13] + m[12] * m[5] * m[11] - m[12] * m[7] * m[9];
    inv[12] = -m[4] * m[9] * m[14] + m[4] * m[10] * m[13] + m[8] * m[5] * m[14] - m[8] * m[6] * m[13] - m[12] * m[5] * m[10] + m[12] * m[6] * m[9];
    inv[1] = -m[1] * m[10] * m[15] + m[1] * m[11] * m[14] + m[9] * m[2] * m[15] - m[9] * m[3] * m[14] - m[13] * m[2] * m[11] + m[13] * m[3] * m[10];
    inv[5] = m[0] * m[10] * m[15] - m[0] * m[11] * m[14] - m[8] * m[2] * m[15] + m[8] * m[3] * m[14] + m[12] * m[2] * m[11] - m[12] * m[3] * m[10];
    inv[9] = -m[0] * m[9] * m[15] + m[0] * m[11] * m[13] + m[8] * m[1] * m[15] - m[8] * m[3] * m[13] - m[12] * m[1] * m[11] + m[12] * m[3] * m[9];
    inv[13] = m[0] * m[9] * m[14] - m[0] * m[10] * m[13] - m[8] * m[1] * m[14] + m[8] * m[2] * m[13] + m[12] * m[1] * m[10] - m[12] * m[2] * m[9];
    inv[2] = m[1] * m[6] * m[15] - m[1] * m[7] * m[14] - m[5] * m[2] * m[15] + m[5] * m[3] * m[14] + m[13] * m[2] * m[7] - m[13] * m[3] * m[6];
    inv[6] = -m[0] * m[6] * m[15] + m[0] * m[7] * m[14] + m[4] * m[2] * m[15] - m[4] * m[3] * m[14] - m[12] * m[2] * m[7] + m[12] * m[3] * m[6];
    inv[10] = m[0] * m[5] * m[15] - m[0] * m[7] * m[13] - m[4] * m[1] * m[15] + m[4] * m[3] * m[13] + m[12] * m[1] * m[7] - m[12] * m[3] * m[5];
    inv[14] = -m[0] * m[5] * m[14] + m[0] * m[6] * m[13] + m[4] * m[1] * m[14] - m[4] * m[2] * m[13] - m[12] * m[1] * m[6] + m[12] * m[2] * m[5];
    inv[3] = -m[1] * m[6] * m[11] + m[1] * m[7] * m[10] + m[5] * m[2] * m[11] - m[5] * m[3] * m[10] - m[9] * m[2] * m[7] + m[9] * m[3] * m[6];
    inv[7] = m[0] * m[6] * m[11] - m[0] * m[7] * m[10] - m[4] * m[2] * m[11] + m[4] * m[3] * m[10] + m[8] * m[2] * m[7] - m[8] * m[3] * m[6];
    inv[11] = -m[0] * m[5] * m[11] + m[0] * m[7] * m[9] + m[4] * m[1] * m[11] - m[4] * m[3] * m[9] - m[8] * m[1] * m[7] + m[8] * m[3] * m[5];
    inv[15] = m[0] * m[5] * m[10] - m[0] * m[6] * m[9] - m[4] * m[1] * m[10] + m[4] * m[2] * m[9] + m[8] * m[1] * m[6] - m[8] * m[2] * m[5];
    float det = m[0] * inv[0] + m[1] * inv[4] + m[2] * inv[8] + m[3] * inv[12];
    if (fabsf(det) < 1e-12f) return false;
    det = 1.0f / det;
    for (int i = 0; i < 16; i++) o->m[i] = inv[i] * det;
    return true;
}

vec3 mat4_xform_point(const mat4 *m, vec3 p)
{
    const float *a = m->m;
    return v3(a[0] * p.x + a[1] * p.y + a[2] * p.z + a[3],
              a[4] * p.x + a[5] * p.y + a[6] * p.z + a[7],
              a[8] * p.x + a[9] * p.y + a[10] * p.z + a[11]);
}

vec3 mat4_xform_dir(const mat4 *m, vec3 d)
{
    const float *a = m->m;
    return v3(a[0] * d.x + a[1] * d.y + a[2] * d.z,
              a[4] * d.x + a[5] * d.y + a[6] * d.z,
              a[8] * d.x + a[9] * d.y + a[10] * d.z);
}

void mat4_from_frame(mat4 *o, vec3 f, vec3 l, vec3 u, vec3 org)
{
    float *m = o->m;
    m[0] = f.x; m[1] = l.x; m[2] = u.x; m[3] = org.x;
    m[4] = f.y; m[5] = l.y; m[6] = u.y; m[7] = org.y;
    m[8] = f.z; m[9] = l.z; m[10] = u.z; m[11] = org.z;
    m[12] = 0; m[13] = 0; m[14] = 0; m[15] = 1;
}

void wh_strlcpy(char *dst, const char *src, size_t n)
{
    if (!n) return;
    size_t i = 0;
    for (; i + 1 < n && src[i]; i++) dst[i] = src[i];
    dst[i] = 0;
}

void wh_strlower(char *s)
{
    for (; *s; s++) *s = (char)tolower((unsigned char)*s);
}

void wh_fix_slashes(char *s)
{
    char *w = s;
    for (char *r = s; *r; r++) {
        char c = *r == '\\' ? '/' : *r;
        if (c == '/' && w > s && w[-1] == '/') continue;
        *w++ = c;
    }
    *w = 0;
}

u32 wh_hash_str(const char *s)
{
    u32 h = 2166136261u;
    for (; *s; s++) {
        unsigned char c = (unsigned char)tolower((unsigned char)*s);
        if (c == '\\') c = '/';
        h ^= c;
        h *= 16777619u;
    }
    return h;
}
