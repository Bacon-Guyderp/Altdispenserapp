/*
 * Wormhole3DS - shared types, math helpers and logging.
 * Portable C99: builds for the 3DS (devkitARM) and for a PC (gcc/clang).
 */
#ifndef WH_COMMON_H
#define WH_COMMON_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include <math.h>
#include <string.h>

typedef uint8_t  u8;
typedef uint16_t u16;
typedef uint32_t u32;
typedef uint64_t u64;
typedef int8_t   s8;
typedef int16_t  s16;
typedef int32_t  s32;

#ifndef M_PI
#define M_PI 3.14159265358979323846
#endif

#define WH_MIN(a, b) ((a) < (b) ? (a) : (b))
#define WH_MAX(a, b) ((a) > (b) ? (a) : (b))
#define WH_CLAMP(x, lo, hi) ((x) < (lo) ? (lo) : ((x) > (hi) ? (hi) : (x)))

/* ---------------------------------------------------------------------- */
/* Logging: the platform layer may install a sink (the 3DS prints to the  */
/* bottom screen, the PC tools print to stderr).                          */
/* ---------------------------------------------------------------------- */
typedef void (*wh_log_fn)(const char *msg);
void wh_set_log(wh_log_fn fn);
void wh_log(const char *fmt, ...)
#if defined(__GNUC__)
    __attribute__((format(printf, 1, 2)))
#endif
    ;

/* Progress callback used by long jobs (map conversion). 0..1000. */
typedef void (*wh_progress_fn)(int permille, const char *stage);

/* ---------------------------------------------------------------------- */
/* Vectors                                                                */
/* ---------------------------------------------------------------------- */
typedef struct { float x, y, z; } vec3;

static inline vec3 v3(float x, float y, float z) { vec3 r = { x, y, z }; return r; }
static inline vec3 v3_add(vec3 a, vec3 b) { return v3(a.x + b.x, a.y + b.y, a.z + b.z); }
static inline vec3 v3_sub(vec3 a, vec3 b) { return v3(a.x - b.x, a.y - b.y, a.z - b.z); }
static inline vec3 v3_scale(vec3 a, float s) { return v3(a.x * s, a.y * s, a.z * s); }
static inline vec3 v3_mad(vec3 a, vec3 b, float s) { return v3(a.x + b.x * s, a.y + b.y * s, a.z + b.z * s); }
static inline float v3_dot(vec3 a, vec3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static inline vec3 v3_cross(vec3 a, vec3 b)
{
    return v3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
}
static inline float v3_len(vec3 a) { return sqrtf(v3_dot(a, a)); }
static inline vec3 v3_norm(vec3 a)
{
    float l = v3_len(a);
    return l > 1e-8f ? v3_scale(a, 1.0f / l) : v3(0, 0, 0);
}
static inline float v3_comp(vec3 a, int i) { return i == 0 ? a.x : (i == 1 ? a.y : a.z); }
static inline void v3_set_comp(vec3 *a, int i, float v)
{
    if (i == 0) a->x = v; else if (i == 1) a->y = v; else a->z = v;
}
static inline vec3 v3_lerp(vec3 a, vec3 b, float t) { return v3_mad(a, v3_sub(b, a), t); }

/* Source-style angles: pitch (down positive), yaw, roll in degrees.      */
/* Axes: +x forward, +y left, +z up.                                      */
static inline void angle_vectors(vec3 ang, vec3 *fwd, vec3 *left, vec3 *up)
{
    float p = ang.x * (float)M_PI / 180.0f, y = ang.y * (float)M_PI / 180.0f, r = ang.z * (float)M_PI / 180.0f;
    float sp = sinf(p), cp = cosf(p), sy = sinf(y), cy = cosf(y), sr = sinf(r), cr = cosf(r);
    vec3 f = v3(cp * cy, cp * sy, -sp);
    vec3 rt = v3(-sr * sp * cy + cr * sy, -sr * sp * sy - cr * cy, -sr * cp); /* right */
    vec3 u = v3(cr * sp * cy + sr * sy, cr * sp * sy - sr * cy, cr * cp);
    if (fwd) *fwd = f;
    if (left) *left = v3_scale(rt, -1.0f);
    if (up) *up = u;
}

/* 4x4 row-major matrix: m[row*4+col], column vectors (out = M * v). */
typedef struct { float m[16]; } mat4;

void mat4_identity(mat4 *o);
void mat4_mul(mat4 *o, const mat4 *a, const mat4 *b); /* o = a*b */
bool mat4_inverse(mat4 *o, const mat4 *a);
vec3 mat4_xform_point(const mat4 *m, vec3 p);
vec3 mat4_xform_dir(const mat4 *m, vec3 d);
/* Build a matrix from an orthonormal frame (columns fwd,left,up) + origin. */
void mat4_from_frame(mat4 *o, vec3 fwd, vec3 left, vec3 up, vec3 origin);

/* Small string helpers. */
void wh_strlcpy(char *dst, const char *src, size_t n);
void wh_strlower(char *s);
void wh_fix_slashes(char *s); /* backslashes -> '/', collapse doubles */
u32  wh_hash_str(const char *s); /* FNV-1a, case-insensitive */

#endif
