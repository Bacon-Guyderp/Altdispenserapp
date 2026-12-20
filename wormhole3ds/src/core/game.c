#include "game.h"
#include <stdlib.h>
#include <stdio.h>
#include <strings.h>
#include <ctype.h>

/* Movement tuning (Source-style units: 1 unit ~ 1 inch). */
#define GRAVITY      600.0f
#define MAXSPEED     175.0f
#define CROUCHSPEED  63.0f
#define ACCEL        10.0f
#define AIRACCEL     10.0f
#define AIRCAP       30.0f
#define FRICTION     4.0f
#define STOPSPEED    100.0f
#define JUMPVEL      232.0f
#define STEPSIZE     18.0f
#define MAXVEL       3500.0f
#define BOX_HALF     16.0f
#define USE_RANGE    88.0f

static const vec3 PL_MINS = { -16, -16, 0 };
static const vec3 PL_MAXS = { 16, 16, 72 };
static const vec3 PL_MAXS_CROUCH = { 16, 16, 36 };

static void fire_output(game *g, int self, const char *output, int activator, const char *value);
static void ent_input(game *g, int idx, const char *input, const char *param, int caller, int activator);
static void update_portal_detectors(game *g);

#define PLAYER_IDX (-2)

/* ------------------------------------------------------------------------ */
/* Helpers                                                                   */
/* ------------------------------------------------------------------------ */

static vec3 parse_vec(const char *s, vec3 def)
{
    if (!s) return def;
    vec3 v = def;
    sscanf(s, "%f %f %f", &v.x, &v.y, &v.z);
    return v;
}

static const char *ekv(const ent *e, const char *key) { return kv_get(e->kv, key); }
static float ekvf(const ent *e, const char *key, float def) { return kv_getf(e->kv, key, def); }
static int ekvi(const ent *e, const char *key, int def) { return kv_geti(e->kv, key, def); }

static bool cls_is(const ent *e, const char *c) { return !strcasecmp(e->cls, c); }
static bool cls_prefix(const ent *e, const char *c) { return !strncasecmp(e->cls, c, strlen(c)); }

bool ent_is_box(const ent *e)
{
    return cls_is(e, "prop_weighted_cube");
}

static bool is_trigger(const ent *e)
{
    return cls_prefix(e, "trigger_") || cls_is(e, "func_portal_detector") || cls_is(e, "func_noportal_volume");
}

static bool name_matches(const char *pattern, const char *name)
{
    if (!pattern[0] || !name[0]) return false;
    size_t pl = strlen(pattern);
    if (pattern[pl - 1] == '*') return !strncasecmp(pattern, name, pl - 1);
    return !strcasecmp(pattern, name);
}

static void set_message(game *g, const char *msg, float secs)
{
    wh_strlcpy(g->message, msg, sizeof(g->message));
    g->message_until = g->time + secs;
}

/* ------------------------------------------------------------------------ */
/* Portals                                                                   */
/* ------------------------------------------------------------------------ */

int game_portal_partner(const game *g, int a)
{
    const portal *p = &g->portals[a];
    if (!p->open) return -1;
    for (int i = 0; i < MAX_PORTALS; i++)
        if (i != a && g->portals[i].open && g->portals[i].link == p->link && g->portals[i].slot != p->slot) return i;
    return -1;
}

bool game_portal_xform(const game *g, int a, mat4 *out, int *partner)
{
    int b = game_portal_partner(g, a);
    if (b < 0) return false;
    const portal *A = &g->portals[a], *B = &g->portals[b];
    mat4 ma, mb, ia, rot, t;
    mat4_from_frame(&ma, A->n, A->l, A->u, A->o);
    /* Leaving through B: turned around so we come out of B's face. */
    mat4_from_frame(&mb, v3_scale(B->n, -1), v3_scale(B->l, -1), B->u, B->o);
    mat4_inverse(&ia, &ma);
    mat4_mul(&t, &mb, &ia);
    (void)rot;
    *out = t;
    if (partner) *partner = b;
    return true;
}

static void portal_frame(vec3 n, vec3 hint_up, vec3 *l, vec3 *u)
{
    vec3 up;
    if (fabsf(n.z) < 0.7f)
        up = v3_norm(v3_sub(v3(0, 0, 1), v3_scale(n, n.z)));
    else
        up = v3_norm(v3_sub(hint_up, v3_scale(n, v3_dot(hint_up, n))));
    if (v3_len(up) < 0.5f) up = v3_norm(v3_cross(n, v3(0, 1, 0)));
    *u = up;
    *l = v3_cross(up, n);
}

static bool in_noportal_volume(game *g, vec3 p)
{
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (e->removed || !e->enabled || e->model < 0 || !cls_is(e, "func_noportal_volume")) continue;
        if (model_contains_point(g->w, e->model, e->ofs, p)) return true;
    }
    return false;
}

static bool surface_ok(game *g, const trace_env *env, vec3 q, vec3 n, float pd)
{
    trace_t tr;
    trace_ray(env, v3_mad(q, n, 2.0f), v3_mad(q, n, -3.0f), MASK_PORTALSHOT, &tr);
    if (tr.fraction >= 1.0f || tr.startsolid || tr.model != 0) return false;
    if (v3_dot(tr.normal, n) < 0.99f || fabsf(tr.plane_d - pd) > 1.0f) return false;
    if (tr.contents & CONTENTS_WINDOW) return false;
    if (tr.side >= 0 && (g->w->sides[tr.side].flags & WHM_SIDE_NOPORTAL)) return false;
    return true;
}

static bool path_clear(const trace_env *env, vec3 a, vec3 b)
{
    trace_t tr;
    trace_ray(env, a, b, MASK_PORTALSHOT, &tr);
    return tr.fraction >= 1.0f && !tr.startsolid;
}

static void close_portal(game *g, int idx)
{
    if (idx < 0 || idx >= MAX_PORTALS || !g->portals[idx].open) return;
    g->portals[idx].open = false;
    update_portal_detectors(g);
}

/* Try to fit a portal on the surface hit at `hit` with plane (n, pd). */
static bool fit_portal(game *g, int idx, vec3 hit, vec3 n, float pd, vec3 hint_up, portal *out)
{
    trace_env env;
    trace_env_init(&env, g->w);
    vec3 l, u;
    portal_frame(n, hint_up, &l, &u);
    vec3 o = v3_mad(hit, n, -(v3_dot(n, hit) - pd));
    static const float S[8][2] = { { 1, 1 }, { 1, -1 }, { -1, 1 }, { -1, -1 }, { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } };
    for (int iter = 0; iter < 10; iter++) {
        /* Keep clear of the other portal of the pair. */
        for (int k = 0; k < MAX_PORTALS; k++) {
            portal *q = &g->portals[k];
            if (k == idx || !q->open || q->link != g->portals[idx].link) continue;
            if (v3_dot(q->n, n) < 0.99f || fabsf(v3_dot(v3_sub(q->o, o), n)) > 2.0f) continue;
            vec3 d = v3_sub(o, q->o);
            float dl = v3_dot(d, l), du = v3_dot(d, u);
            float pl_ = 2 * PORTAL_HW - fabsf(dl), pu = 2 * PORTAL_HH - fabsf(du);
            if (pl_ > 0 && pu > 0) {
                if (pl_ < pu) o = v3_mad(o, l, (dl >= 0 ? 1 : -1) * (pl_ + 1));
                else o = v3_mad(o, u, (du >= 0 ? 1 : -1) * (pu + 1));
            }
        }
        vec3 push = v3(0, 0, 0);
        int fails = 0;
        for (int s = 0; s < 8; s++) {
            vec3 q = v3_mad(v3_mad(o, l, S[s][0] * (PORTAL_HW - 1)), u, S[s][1] * (PORTAL_HH - 1));
            if (!surface_ok(g, &env, q, n, pd) || !path_clear(&env, v3_mad(o, n, 2), v3_mad(q, n, 2))) {
                fails++;
                push = v3_sub(push, v3_add(v3_scale(l, S[s][0]), v3_scale(u, S[s][1])));
            }
        }
        if (!fails) {
            if (!surface_ok(g, &env, o, n, pd) || in_noportal_volume(g, o)) return false;
            out->o = o;
            out->n = n;
            out->l = l;
            out->u = u;
            return true;
        }
        if (fails >= 7) return false;
        float pl = v3_len(push);
        if (pl < 0.01f) return false;
        o = v3_mad(o, v3_scale(push, 1.0f / pl), 8.0f);
    }
    return false;
}

static void shoot_portal(game *g, int slot)
{
    vec3 eye, fwd, left, up;
    game_eye(g, &eye, &fwd, &left, &up);
    trace_env env;
    game_build_env(g, &env, eye, false);
    trace_t tr;
    trace_ray(&env, eye, v3_mad(eye, fwd, 8192.0f), MASK_PORTALSHOT, &tr);
    int idx = slot; /* the player's pair: link 0, slots 0/1 -> indices 0/1 */
    portal np = g->portals[idx];
    bool ok = tr.fraction < 1.0f && !tr.startsolid && tr.model == 0 && !(tr.contents & CONTENTS_WINDOW) &&
              !(tr.side >= 0 && (g->w->sides[tr.side].flags & WHM_SIDE_NOPORTAL));
    if (ok) {
        vec3 hint = fwd;
        if (tr.normal.z < 0) hint = v3_scale(fwd, -1);
        ok = fit_portal(g, idx, tr.end, tr.normal, tr.plane_d, hint, &np);
    }
    if (!ok) {
        g->shot_flash[slot] = g->time;
        return;
    }
    np.open = true;
    np.link = 0;
    np.slot = slot;
    g->portals[idx] = np;
    update_portal_detectors(g);
}

/* Tunnel walls behind an open portal so an object in the opening can't slip
 * sideways into the wall whose brush was removed for the hole. */
static void add_tunnel(trace_env *e, const portal *p)
{
    float on = v3_dot(p->n, p->o), ol = v3_dot(p->l, p->o), ou = v3_dot(p->u, p->o);
    struct { vec3 a; float lo, hi; vec3 b; float blo, bhi; } walls[4] = {
        { p->l, ol + PORTAL_HW, ol + PORTAL_HW + 64, p->u, ou - PORTAL_HH - 64, ou + PORTAL_HH + 64 },
        { p->l, ol - PORTAL_HW - 64, ol - PORTAL_HW, p->u, ou - PORTAL_HH - 64, ou + PORTAL_HH + 64 },
        { p->u, ou + PORTAL_HH, ou + PORTAL_HH + 64, p->l, ol - PORTAL_HW - 64, ol + PORTAL_HW + 64 },
        { p->u, ou - PORTAL_HH - 64, ou - PORTAL_HH, p->l, ol - PORTAL_HW - 64, ol + PORTAL_HW + 64 },
    };
    for (int i = 0; i < 4 && e->nextra < TRACE_MAX_EXTRA; i++) {
        extra_brush *x = &e->extra[e->nextra++];
        x->n = 6;
#define SETP(k, V, D) do { x->p[k].n[0] = (V).x; x->p[k].n[1] = (V).y; x->p[k].n[2] = (V).z; x->p[k].d = (D); } while (0)
        SETP(0, p->n, on);
        SETP(1, v3_scale(p->n, -1), -(on - 256));
        SETP(2, walls[i].a, walls[i].hi);
        SETP(3, v3_scale(walls[i].a, -1), -walls[i].lo);
        SETP(4, walls[i].b, walls[i].bhi);
        SETP(5, v3_scale(walls[i].b, -1), -walls[i].blo);
#undef SETP
    }
}

void game_build_env(const game *g, trace_env *e, vec3 center, bool with_holes)
{
    trace_env_init(e, g->w);
    for (int i = 0; i < g->nents && e->nmodels < TRACE_MAX_MODELS; i++) {
        const ent *en = &g->ents[i];
        if (en->removed || en->model <= 0 || !en->solid) continue;
        e->model[e->nmodels] = en->model;
        e->offset[e->nmodels] = en->ofs;
        e->nmodels++;
    }
    if (!with_holes) return;
    for (int i = 0; i < MAX_PORTALS; i++) {
        const portal *p = &g->portals[i];
        if (!p->open || game_portal_partner(g, i) < 0) continue;
        vec3 d = v3_sub(center, p->o);
        float dn = v3_dot(d, p->n), dl = v3_dot(d, p->l), du = v3_dot(d, p->u);
        if (dn < -64 || dn > 48 || fabsf(dl) > PORTAL_HW || fabsf(du) > PORTAL_HH) continue;
        if (e->nholes < TRACE_MAX_HOLES) {
            e->hole_o[e->nholes] = p->o;
            e->hole_n[e->nholes] = p->n;
            e->nholes++;
        }
        add_tunnel(e, p);
    }
}

/* If the segment c0->c1 passes through an open portal, return its index. */
static int crossed_portal(const game *g, vec3 c0, vec3 c1)
{
    for (int i = 0; i < MAX_PORTALS; i++) {
        const portal *p = &g->portals[i];
        if (!p->open || game_portal_partner(g, i) < 0) continue;
        float d0 = v3_dot(v3_sub(c0, p->o), p->n), d1 = v3_dot(v3_sub(c1, p->o), p->n);
        if (!(d0 >= 0 && d1 < 0)) continue;
        vec3 x = v3_lerp(c0, c1, d0 / (d0 - d1));
        float l = v3_dot(v3_sub(x, p->o), p->l) / PORTAL_HW, u = v3_dot(v3_sub(x, p->o), p->u) / PORTAL_HH;
        if (l * l + u * u <= 1.05f) return i;
    }
    return -1;
}

static vec3 angles_from_fwd(vec3 f)
{
    f = v3_norm(f);
    float yaw = atan2f(f.y, f.x) * 180.0f / (float)M_PI;
    float pitch = -asinf(WH_CLAMP(f.z, -1.0f, 1.0f)) * 180.0f / (float)M_PI;
    return v3(pitch, yaw, 0);
}

/* ------------------------------------------------------------------------ */
/* Player movement                                                           */
/* ------------------------------------------------------------------------ */

static vec3 clip_vel(vec3 v, vec3 n, float overbounce)
{
    float back = v3_dot(v, n) * overbounce;
    vec3 o = v3_sub(v, v3_scale(n, back));
    if (fabsf(o.x) < 0.1f) o.x = 0;
    if (fabsf(o.y) < 0.1f) o.y = 0;
    if (fabsf(o.z) < 0.1f) o.z = 0;
    return o;
}

static void slide_move(const trace_env *env, vec3 *org, vec3 *vel, vec3 mins, vec3 maxs, float dt, u32 mask)
{
    vec3 planes[5];
    int np = 0;
    vec3 orig_vel = *vel;
    float left = dt;
    for (int bump = 0; bump < 4 && left > 0; bump++) {
        vec3 end = v3_mad(*org, *vel, left);
        trace_t tr;
        trace_box(env, *org, end, mins, maxs, mask, &tr);
        if (tr.allsolid) { *vel = v3(0, 0, 0); return; }
        if (tr.fraction > 0) { *org = tr.end; np = 0; }
        if (tr.fraction == 1.0f) break;
        left -= left * tr.fraction;
        if (np >= 5) { *vel = v3(0, 0, 0); return; }
        planes[np++] = tr.normal;
        int i;
        for (i = 0; i < np; i++) {
            *vel = clip_vel(orig_vel, planes[i], 1.0f);
            int j;
            for (j = 0; j < np; j++)
                if (j != i && v3_dot(*vel, planes[j]) < 0) break;
            if (j == np) break;
        }
        if (i == np) {
            if (np != 2) { *vel = v3(0, 0, 0); return; }
            vec3 dir = v3_cross(planes[0], planes[1]);
            *vel = v3_scale(dir, v3_dot(dir, *vel));
        }
        if (v3_dot(*vel, orig_vel) <= 0) { *vel = v3(0, 0, 0); return; }
    }
}

static void player_hull(const player_t *p, vec3 *mins, vec3 *maxs)
{
    *mins = PL_MINS;
    *maxs = p->crouched ? PL_MAXS_CROUCH : PL_MAXS;
}

static vec3 player_center(const player_t *p) { return v3_add(p->origin, v3(0, 0, p->crouched ? 18 : 36)); }

/* Move a box that starts inside geometry to the nearest free spot (spawn
 * points sit exactly on floors; movers and teleports can also overlap). */
static bool unstick(const trace_env *env, vec3 *org, vec3 mins, vec3 maxs, u32 mask)
{
    trace_t tr;
    trace_box(env, *org, *org, mins, maxs, mask, &tr);
    if (!tr.startsolid) return true;
    static const float dz[] = { 0.125f, 0.5f, 1, 2, 4, 8, 12, 18 };
    for (unsigned i = 0; i < sizeof(dz) / sizeof(dz[0]); i++) {
        vec3 o = v3_add(*org, v3(0, 0, dz[i]));
        trace_box(env, o, o, mins, maxs, mask, &tr);
        if (!tr.startsolid) { *org = o; return true; }
    }
    for (int r = 1; r <= 16; r *= 2)
        for (int k = 0; k < 8; k++) {
            float a = k * (float)M_PI / 4;
            vec3 o = v3_add(*org, v3(cosf(a) * r, sinf(a) * r, 0.125f));
            trace_box(env, o, o, mins, maxs, mask, &tr);
            if (!tr.startsolid) { *org = o; return true; }
        }
    return false;
}

static void categorize(game *g, const trace_env *env)
{
    player_t *p = &g->pl;
    vec3 mins, maxs;
    player_hull(p, &mins, &maxs);
    trace_t tr;
    trace_box(env, p->origin, v3_add(p->origin, v3(0, 0, -2)), mins, maxs, MASK_PLAYERSOLID, &tr);
    if (p->vel.z > 180 || tr.fraction == 1.0f || tr.normal.z < 0.7f) {
        p->on_ground = false;
        p->ground_model = -1;
    } else {
        p->on_ground = true;
        p->ground_model = tr.model;
        if (!tr.startsolid) p->origin = tr.end;
    }
}

static void accelerate(vec3 *vel, vec3 wishdir, float wishspeed, float accel, float dt, float cap)
{
    float ws = cap > 0 ? WH_MIN(wishspeed, cap) : wishspeed;
    float cur = v3_dot(*vel, wishdir);
    float add = ws - cur;
    if (add <= 0) return;
    float a = accel * wishspeed * dt;
    if (a > add) a = add;
    *vel = v3_mad(*vel, wishdir, a);
}

static void player_move(game *g, const game_input *in, float dt)
{
    player_t *p = &g->pl;
    trace_env env;
    game_build_env(g, &env, player_center(p), true);

    /* Crouch / stand up (standing needs headroom). */
    if (in->crouch && !p->crouched) {
        p->crouched = true;
        if (!p->on_ground) p->origin.z += 36;
    } else if (!in->crouch && p->crouched) {
        trace_t tr;
        vec3 o = p->on_ground ? p->origin : v3_add(p->origin, v3(0, 0, -36));
        trace_box(&env, o, o, PL_MINS, PL_MAXS, MASK_PLAYERSOLID, &tr);
        if (!tr.startsolid) { p->crouched = false; p->origin = o; }
    }
    vec3 mins, maxs;
    player_hull(p, &mins, &maxs);
    unstick(&env, &p->origin, mins, maxs, MASK_PLAYERSOLID);

    categorize(g, &env);
    if (in->jump && p->on_ground) {
        p->vel.z = JUMPVEL;
        p->on_ground = false;
    }
    /* Friction */
    if (p->on_ground) {
        float speed = v3_len(p->vel);
        if (speed > 0.1f) {
            float ctl = speed < STOPSPEED ? STOPSPEED : speed;
            float ns = speed - ctl * FRICTION * dt;
            if (ns < 0) ns = 0;
            p->vel = v3_scale(p->vel, ns / speed);
        } else {
            p->vel = v3(0, 0, 0);
        }
    }
    /* Wish direction from yaw only. */
    float yaw = p->angles.y * (float)M_PI / 180.0f;
    vec3 f = v3(cosf(yaw), sinf(yaw), 0), l = v3(-sinf(yaw), cosf(yaw), 0);
    vec3 wish = v3_add(v3_scale(f, in->move_fwd), v3_scale(l, -in->move_side));
    float wl = v3_len(wish);
    float maxsp = p->crouched ? CROUCHSPEED : MAXSPEED;
    float wishspeed = WH_MIN(wl, 1.0f) * maxsp;
    vec3 wishdir = wl > 0.001f ? v3_scale(wish, 1.0f / wl) : v3(0, 0, 0);
    if (p->on_ground) {
        accelerate(&p->vel, wishdir, wishspeed, ACCEL, dt, 0);
        p->vel.z = 0;
    } else {
        accelerate(&p->vel, wishdir, wishspeed, AIRACCEL, dt, AIRCAP);
        p->vel.z -= GRAVITY * dt * 0.5f;
    }
    float sp = v3_len(p->vel);
    if (sp > MAXVEL) p->vel = v3_scale(p->vel, MAXVEL / sp);

    vec3 c0 = player_center(p);
    if (p->on_ground) {
        /* Walk with step-up. */
        vec3 o1 = p->origin, v1 = p->vel;
        slide_move(&env, &o1, &v1, mins, maxs, dt, MASK_PLAYERSOLID);
        vec3 o2 = p->origin, v2 = p->vel;
        trace_t tr;
        trace_box(&env, o2, v3_add(o2, v3(0, 0, STEPSIZE)), mins, maxs, MASK_PLAYERSOLID, &tr);
        o2 = tr.end;
        slide_move(&env, &o2, &v2, mins, maxs, dt, MASK_PLAYERSOLID);
        trace_box(&env, o2, v3_add(o2, v3(0, 0, -STEPSIZE - 1)), mins, maxs, MASK_PLAYERSOLID, &tr);
        bool step_ok = !tr.allsolid && tr.fraction < 1.0f && tr.normal.z >= 0.7f;
        o2 = tr.end;
        float d1 = (o1.x - p->origin.x) * (o1.x - p->origin.x) + (o1.y - p->origin.y) * (o1.y - p->origin.y);
        float d2 = (o2.x - p->origin.x) * (o2.x - p->origin.x) + (o2.y - p->origin.y) * (o2.y - p->origin.y);
        if (step_ok && d2 > d1 + 0.01f) { p->origin = o2; p->vel = v3(v2.x, v2.y, v1.z); }
        else { p->origin = o1; p->vel = v1; }
        /* Stick to the ground on the way down slopes and stairs. */
        trace_box(&env, p->origin, v3_add(p->origin, v3(0, 0, -STEPSIZE)), mins, maxs, MASK_PLAYERSOLID, &tr);
        if (!tr.startsolid && tr.fraction < 1.0f && tr.normal.z >= 0.7f) p->origin = tr.end;
    } else {
        slide_move(&env, &p->origin, &p->vel, mins, maxs, dt, MASK_PLAYERSOLID);
        p->vel.z -= GRAVITY * dt * 0.5f;
    }

    /* Through a portal? */
    vec3 c1 = player_center(p);
    int pi = crossed_portal(g, c0, c1);
    if (pi >= 0) {
        mat4 t;
        int partner;
        if (game_portal_xform(g, pi, &t, &partner)) {
            vec3 nc = mat4_xform_point(&t, c1);
            vec3 hh = v3(0, 0, p->crouched ? 18 : 36);
            p->origin = v3_sub(nc, hh);
            p->vel = mat4_xform_dir(&t, p->vel);
            vec3 fwd;
            angle_vectors(p->angles, &fwd, NULL, NULL);
            p->angles = angles_from_fwd(mat4_xform_dir(&t, fwd));
            /* Leaving a floor portal slowly would just drop you back in. */
            const portal *B = &g->portals[partner];
            float out = v3_dot(p->vel, B->n);
            if (B->n.z > 0.7f && out < 200.0f) p->vel = v3_mad(p->vel, B->n, 200.0f - out);
            p->on_ground = false;
            if (p->held >= 0) { g->ents[p->held].held = false; p->held = -1; }
        }
    }
}

/* ------------------------------------------------------------------------ */
/* Carried boxes                                                             */
/* ------------------------------------------------------------------------ */

static void box_bounds(const ent *e, vec3 *mins, vec3 *maxs)
{
    (void)e;
    *mins = v3(-BOX_HALF, -BOX_HALF, -BOX_HALF);
    *maxs = v3(BOX_HALF, BOX_HALF, BOX_HALF);
}

static void box_through_portal(game *g, ent *e, vec3 c0)
{
    int pi = crossed_portal(g, c0, e->origin);
    if (pi < 0) return;
    mat4 t;
    if (!game_portal_xform(g, pi, &t, NULL)) return;
    e->origin = mat4_xform_point(&t, e->origin);
    e->vel = mat4_xform_dir(&t, e->vel);
    if (e->held) { e->held = false; g->pl.held = -1; }
}

static void update_box(game *g, int idx, float dt)
{
    ent *e = &g->ents[idx];
    vec3 mins, maxs;
    box_bounds(e, &mins, &maxs);
    trace_env env;
    game_build_env(g, &env, e->origin, true);
    vec3 c0 = e->origin;
    if (e->held) {
        vec3 eye, fwd, l, u;
        game_eye(g, &eye, &fwd, &l, &u);
        vec3 target = v3_mad(eye, fwd, 60.0f);
        trace_t tr;
        trace_box(&env, e->origin, target, mins, maxs, MASK_OBJECTSOLID, &tr);
        vec3 np = tr.startsolid ? target : tr.end;
        e->vel = v3_scale(v3_sub(np, e->origin), dt > 0 ? 1.0f / dt : 0);
        if (v3_len(e->vel) > 600) e->vel = v3_scale(v3_norm(e->vel), 600);
        e->origin = np;
        if (v3_len(v3_sub(e->origin, target)) > 96) { e->held = false; g->pl.held = -1; }
        box_through_portal(g, e, c0);
        return;
    }
    unstick(&env, &e->origin, mins, maxs, MASK_OBJECTSOLID);
    e->vel.z -= GRAVITY * dt;
    if (e->on_ground) {
        float sp = sqrtf(e->vel.x * e->vel.x + e->vel.y * e->vel.y);
        float ns = WH_MAX(0.0f, sp - WH_MAX(sp, STOPSPEED) * FRICTION * dt);
        if (sp > 0.01f) { e->vel.x *= ns / sp; e->vel.y *= ns / sp; }
    }
    slide_move(&env, &e->origin, &e->vel, mins, maxs, dt, MASK_OBJECTSOLID);
    trace_t tr;
    trace_box(&env, e->origin, v3_add(e->origin, v3(0, 0, -1)), mins, maxs, MASK_OBJECTSOLID, &tr);
    e->on_ground = tr.fraction < 1.0f && tr.normal.z > 0.7f;
    if (e->on_ground && e->vel.z < 0) e->vel.z = 0;
    box_through_portal(g, e, c0);
    if (e->origin.z < g->kill_floor.z) {
        e->origin = e->spawn_origin;
        e->vel = v3(0, 0, 0);
    }
}

static bool ray_hits_aabb(vec3 o, vec3 d, vec3 mins, vec3 maxs, float maxt, float *t_out)
{
    float t0 = 0, t1 = maxt;
    for (int a = 0; a < 3; a++) {
        float od = v3_comp(o, a), dd = v3_comp(d, a), lo = v3_comp(mins, a), hi = v3_comp(maxs, a);
        if (fabsf(dd) < 1e-6f) {
            if (od < lo || od > hi) return false;
            continue;
        }
        float ta = (lo - od) / dd, tb = (hi - od) / dd;
        if (ta > tb) { float x = ta; ta = tb; tb = x; }
        if (ta > t0) t0 = ta;
        if (tb < t1) t1 = tb;
        if (t0 > t1) return false;
    }
    *t_out = t0;
    return true;
}

static void player_use(game *g)
{
    player_t *p = &g->pl;
    if (p->held >= 0) {
        g->ents[p->held].held = false;
        p->held = -1;
        return;
    }
    vec3 eye, fwd, l, u;
    game_eye(g, &eye, &fwd, &l, &u);
    trace_env env;
    game_build_env(g, &env, eye, false);
    trace_t wall;
    trace_ray(&env, eye, v3_mad(eye, fwd, USE_RANGE), MASK_OBJECTSOLID, &wall);
    float limit = wall.fraction * USE_RANGE;
    int best = -1;
    float bt = 1e9f;
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (e->removed || !e->enabled) continue;
        float t;
        if (ent_is_box(e)) {
            vec3 mins, maxs;
            box_bounds(e, &mins, &maxs);
            if (ray_hits_aabb(eye, fwd, v3_add(e->origin, mins), v3_add(e->origin, maxs), USE_RANGE, &t) && t < bt) {
                bt = t;
                best = i;
            }
        } else if (cls_is(e, "prop_button") || cls_is(e, "prop_under_button")) {
            vec3 c = v3_add(e->origin, v3(0, 0, 40));
            if (ray_hits_aabb(eye, fwd, v3_sub(c, v3(20, 20, 44)), v3_add(c, v3(20, 20, 20)), USE_RANGE, &t) && t < bt) {
                bt = t;
                best = i;
            }
        } else if (cls_is(e, "func_button") && e->model > 0) {
            const whm_model *m = &g->w->models[e->model];
            vec3 mn = v3_add(v3(m->mins[0], m->mins[1], m->mins[2]), e->ofs);
            vec3 mx = v3_add(v3(m->maxs[0], m->maxs[1], m->maxs[2]), e->ofs);
            if (ray_hits_aabb(eye, fwd, v3_sub(mn, v3(2, 2, 2)), v3_add(mx, v3(2, 2, 2)), USE_RANGE, &t) && t < bt) {
                bt = t;
                best = i;
            }
        }
    }
    if (best < 0 || bt > limit + 24) return;
    ent *e = &g->ents[best];
    if (ent_is_box(e)) {
        e->held = true;
        e->on_ground = false;
        p->held = best;
    } else {
        ent_input(g, best, "Press", "", PLAYER_IDX, PLAYER_IDX);
    }
}

/* ------------------------------------------------------------------------ */
/* Entities                                                                  */
/* ------------------------------------------------------------------------ */

static int count_seps(const char *v, char sep)
{
    int n = 0;
    for (; *v; v++) n += *v == sep;
    return n;
}

static void add_output(ent *e, const char *key, const char *value)
{
    char sep = strchr(value, 0x1b) ? 0x1b : ',';
    if (count_seps(value, sep) != 4 || e->nouts >= MAX_OUTPUTS_PER_ENT) return;
    if (!e->outs) e->outs = calloc(MAX_OUTPUTS_PER_ENT, sizeof(ent_output));
    if (!e->outs) return;
    ent_output *o = &e->outs[e->nouts];
    char buf[256];
    wh_strlcpy(buf, value, sizeof(buf));
    char *fields[5];
    char *s = buf;
    for (int i = 0; i < 5; i++) {
        fields[i] = s;
        char *c = strchr(s, sep);
        if (c) { *c = 0; s = c + 1; } else s = s + strlen(s);
    }
    wh_strlcpy(o->output, key, sizeof(o->output));
    wh_strlcpy(o->target, fields[0], sizeof(o->target));
    wh_strlcpy(o->input, fields[1], sizeof(o->input));
    wh_strlcpy(o->param, fields[2], sizeof(o->param));
    o->delay = (float)atof(fields[3]);
    o->times = atoi(fields[4]);
    if (o->times == 0) o->times = -1;
    if (!o->target[0] || !o->input[0]) return;
    e->nouts++;
}

static void queue_event(game *g, float delay, const char *target, const char *input, const char *param, int caller,
                        int activator)
{
    if (g->nev >= MAX_EVENTS) return;
    int i = g->nev++;
    g->ev[i].time = g->time + delay;
    g->ev[i].caller = caller;
    g->ev[i].activator = activator;
    wh_strlcpy(g->ev[i].target, target, sizeof(g->ev[i].target));
    wh_strlcpy(g->ev[i].input, input, sizeof(g->ev[i].input));
    wh_strlcpy(g->ev[i].param, param, sizeof(g->ev[i].param));
}

static void fire_output(game *g, int self, const char *output, int activator, const char *value)
{
    if (self < 0 || self >= g->nents) return;
    ent *e = &g->ents[self];
    for (int i = 0; i < e->nouts; i++) {
        ent_output *o = &e->outs[i];
        if (strcasecmp(o->output, output) || o->times == 0) continue;
        const char *param = o->param[0] ? o->param : (value ? value : "");
        queue_event(g, o->delay, o->target, o->input, param, self, activator);
        if (o->times > 0) o->times--;
    }
}

static void respawn_template(game *g, const char *name)
{
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (!name_matches(name, e->name)) continue;
        e->removed = false;
        e->enabled = true;
        e->origin = e->spawn_origin;
        e->angles = e->spawn_angles;
        e->vel = v3(0, 0, 0);
        e->held = false;
        if (g->pl.held == i) g->pl.held = -1;
        fire_output(g, i, "OnSpawn", PLAYER_IDX, NULL);
    }
}

static void request_level_change(game *g, const char *map, const char *landmark)
{
    if (!map || !map[0] || g->next_map[0]) return;
    wh_strlcpy(g->next_map, map, sizeof(g->next_map));
    wh_strlower(g->next_map);
    wh_strlcpy(g->next_landmark, landmark ? landmark : "", sizeof(g->next_landmark));
}

static void run_command(game *g, const char *cmd)
{
    char word[32], arg[64];
    word[0] = arg[0] = 0;
    sscanf(cmd, "%31s %63s", word, arg);
    if (!strcasecmp(word, "changelevel") || !strcasecmp(word, "map") || !strcasecmp(word, "changelevel2"))
        request_level_change(g, arg, NULL);
}

static void door_set_target(game *g, int idx, float target)
{
    ent *e = &g->ents[idx];
    target = WH_CLAMP(target, 0.0f, 1.0f);
    if (e->move_target == target) return;
    e->move_target = target;
    if (target > e->move_pos) fire_output(g, idx, "OnOpen", PLAYER_IDX, NULL);
    else fire_output(g, idx, "OnClose", PLAYER_IDX, NULL);
}

static void counter_changed(game *g, int idx, int activator)
{
    ent *e = &g->ents[idx];
    char buf[32];
    snprintf(buf, sizeof(buf), "%g", e->fval);
    fire_output(g, idx, "OutValue", activator, buf);
    if (e->fmax != e->fmin || e->fmax != 0) {
        if (e->fval >= e->fmax && e->fmax != 0) { e->fval = e->fmax; fire_output(g, idx, "OnHitMax", activator, NULL); }
        if (e->fval <= e->fmin) { e->fval = e->fmin; fire_output(g, idx, "OnHitMin", activator, NULL); }
    }
}

static void compare(game *g, int idx, int activator)
{
    ent *e = &g->ents[idx];
    if (e->fval < e->fcmp) fire_output(g, idx, "OnLessThan", activator, NULL);
    if (e->fval == e->fcmp) fire_output(g, idx, "OnEqualTo", activator, NULL);
    if (e->fval != e->fcmp) fire_output(g, idx, "OnNotEqualTo", activator, NULL);
    if (e->fval > e->fcmp) fire_output(g, idx, "OnGreaterThan", activator, NULL);
}

static void set_portal_from_ent(game *g, int idx, bool open)
{
    ent *e = &g->ents[idx];
    int pi = e->portal_index;
    if (pi < 0) return;
    if (!open) {
        close_portal(g, pi);
        return;
    }
    portal *p = &g->portals[pi];
    vec3 f, l, u;
    angle_vectors(e->angles, &f, &l, &u);
    p->o = e->origin;
    p->n = f;
    p->l = l;
    p->u = u;
    p->open = true;
    update_portal_detectors(g);
}

static void ent_input(game *g, int idx, const char *in, const char *param, int caller, int activator)
{
    if (idx == PLAYER_IDX) return; /* player inputs (health etc.) aren't modelled */
    if (idx < 0 || idx >= g->nents) return;
    ent *e = &g->ents[idx];
    if (e->removed) return;

    if (!strcasecmp(in, "Kill") || !strcasecmp(in, "KillHierarchy")) {
        e->removed = true;
        if (g->pl.held == idx) g->pl.held = -1;
        return;
    }
    if (!strncasecmp(in, "FireUser", 8)) {
        char out[16];
        snprintf(out, sizeof(out), "OnUser%c", in[8]);
        fire_output(g, idx, out, activator, NULL);
        return;
    }
    if (!strcasecmp(in, "AddOutput")) {
        char key[40], rest[160];
        if (sscanf(param, "%39s %159[^\n]", key, rest) == 2) {
            for (char *c = rest; *c; c++) if (*c == ':') *c = ',';
            add_output(e, key, rest);
        }
        return;
    }
    bool en = !strcasecmp(in, "Enable"), dis = !strcasecmp(in, "Disable"), tog = !strcasecmp(in, "Toggle");

    if (cls_is(e, "logic_relay")) {
        if (!strcasecmp(in, "Trigger") && e->enabled) {
            fire_output(g, idx, "OnTrigger", activator, NULL);
            if (e->spawnflags & 1) e->enabled = false;
        } else if (en) e->enabled = true;
        else if (dis) e->enabled = false;
        else if (tog) e->enabled = !e->enabled;
        else if (!strcasecmp(in, "CancelPending")) {
            int w = 0;
            for (int i = 0; i < g->nev; i++)
                if (g->ev[i].caller != idx) g->ev[w++] = g->ev[i];
            g->nev = w;
        }
        return;
    }
    if (cls_is(e, "logic_timer")) {
        if (en) { e->enabled = true; e->next_time = g->time + e->wait; }
        else if (dis) e->enabled = false;
        else if (tog) { e->enabled = !e->enabled; e->next_time = g->time + e->wait; }
        else if (!strcasecmp(in, "RefireTime")) e->wait = (float)atof(param);
        else if (!strcasecmp(in, "FireTimer")) fire_output(g, idx, "OnTimer", activator, NULL);
        return;
    }
    if (cls_is(e, "math_counter")) {
        float v = (float)atof(param);
        if (!strcasecmp(in, "Add")) { e->fval += v; counter_changed(g, idx, activator); }
        else if (!strcasecmp(in, "Subtract")) { e->fval -= v; counter_changed(g, idx, activator); }
        else if (!strcasecmp(in, "SetValue")) { e->fval = v; counter_changed(g, idx, activator); }
        else if (!strcasecmp(in, "SetValueNoFire")) e->fval = v;
        else if (!strcasecmp(in, "SetHitMax")) e->fmax = v;
        else if (!strcasecmp(in, "SetHitMin")) e->fmin = v;
        else if (!strcasecmp(in, "GetValue")) {
            char buf[32];
            snprintf(buf, sizeof(buf), "%g", e->fval);
            fire_output(g, idx, "OnGetValue", activator, buf);
        }
        return;
    }
    if (cls_is(e, "logic_compare")) {
        float v = (float)atof(param);
        if (!strcasecmp(in, "SetValue")) e->fval = v;
        else if (!strcasecmp(in, "SetValueCompare")) { e->fval = v; compare(g, idx, activator); }
        else if (!strcasecmp(in, "SetCompareValue")) e->fcmp = v;
        else if (!strcasecmp(in, "Compare")) compare(g, idx, activator);
        return;
    }
    if (cls_is(e, "logic_branch")) {
        bool test = false;
        if (!strcasecmp(in, "SetValue")) e->fval = (float)atof(param);
        else if (!strcasecmp(in, "SetValueTest")) { e->fval = (float)atof(param); test = true; }
        else if (!strcasecmp(in, "Toggle")) e->fval = e->fval != 0 ? 0 : 1;
        else if (!strcasecmp(in, "ToggleTest")) { e->fval = e->fval != 0 ? 0 : 1; test = true; }
        else if (!strcasecmp(in, "Test")) test = true;
        if (test) fire_output(g, idx, e->fval != 0 ? "OnTrue" : "OnFalse", activator, NULL);
        return;
    }
    if (cls_prefix(e, "func_door") || cls_is(e, "func_movelinear")) {
        if (!strcasecmp(in, "Open")) door_set_target(g, idx, 1);
        else if (!strcasecmp(in, "Close")) door_set_target(g, idx, 0);
        else if (tog) door_set_target(g, idx, e->move_target > 0.5f ? 0 : 1);
        else if (!strcasecmp(in, "SetPosition")) door_set_target(g, idx, (float)atof(param));
        else if (!strcasecmp(in, "SetSpeed")) e->move_speed = (float)atof(param);
        return;
    }
    if (cls_is(e, "func_brush") || cls_is(e, "func_wall_toggle")) {
        bool v = e->visible;
        if (en) v = true;
        else if (dis) v = false;
        else if (tog) v = !v;
        else return;
        e->visible = v;
        e->enabled = v;
        int solidity = ekvi(e, "Solidity", 0);
        e->solid = solidity == 2 ? true : (solidity == 1 ? false : v);
        return;
    }
    if (cls_is(e, "prop_portal")) {
        if (!strcasecmp(in, "SetActivatedState")) set_portal_from_ent(g, idx, atoi(param) != 0);
        else if (!strcasecmp(in, "Open")) set_portal_from_ent(g, idx, true);
        else if (!strcasecmp(in, "Fizzle") || !strcasecmp(in, "Close")) set_portal_from_ent(g, idx, false);
        return;
    }
    if (cls_is(e, "point_servercommand") || cls_is(e, "point_clientcommand")) {
        if (!strcasecmp(in, "Command")) run_command(g, param);
        return;
    }
    if (cls_is(e, "trigger_changelevel")) {
        if (!strcasecmp(in, "ChangeLevel")) request_level_change(g, ekv(e, "map"), ekv(e, "landmark"));
        else if (en) e->enabled = true;
        else if (dis) e->enabled = false;
        return;
    }
    if (cls_is(e, "point_teleport")) {
        if (!strcasecmp(in, "Teleport")) {
            const char *t = ekv(e, "target");
            if (!t) return;
            if (!strcasecmp(t, "!player") || !strcasecmp(t, "player")) {
                g->pl.origin = e->origin;
                g->pl.angles = v3(e->angles.x, e->angles.y, 0);
                g->pl.vel = v3(0, 0, 0);
                return;
            }
            for (int i = 0; i < g->nents; i++)
                if (name_matches(t, g->ents[i].name)) {
                    g->ents[i].origin = e->origin;
                    g->ents[i].vel = v3(0, 0, 0);
                }
        }
        return;
    }
    if (cls_is(e, "point_template")) {
        if (!strcasecmp(in, "ForceSpawn")) {
            for (int k = 1; k <= 16; k++) {
                char key[16];
                snprintf(key, sizeof(key), "Template%02d", k);
                const char *n = ekv(e, key);
                if (n && n[0]) respawn_template(g, n);
            }
            fire_output(g, idx, "OnEntitySpawned", activator, NULL);
        }
        return;
    }
    if (cls_is(e, "env_entity_maker")) {
        if (!strcasecmp(in, "ForceSpawn")) {
            const char *t = ekv(e, "EntityTemplate");
            for (int i = 0; t && i < g->nents; i++)
                if (cls_is(&g->ents[i], "point_template") && name_matches(t, g->ents[i].name))
                    ent_input(g, i, "ForceSpawn", "", idx, activator);
            fire_output(g, idx, "OnEntitySpawned", activator, NULL);
        }
        return;
    }
    if (cls_is(e, "game_text")) {
        if (!strcasecmp(in, "Display")) {
            const char *m = ekv(e, "message");
            if (m) set_message(g, m, ekvf(e, "holdtime", 4.0f) + 1.0f);
        }
        return;
    }
    if (cls_is(e, "func_button") || cls_is(e, "prop_button") || cls_is(e, "prop_under_button")) {
        if (!strcasecmp(in, "Press") && e->enabled && g->time >= e->next_time) {
            fire_output(g, idx, "OnPressed", activator, NULL);
            e->next_time = g->time + WH_MAX(0.5f, e->wait);
        } else if (!strcasecmp(in, "Lock")) e->enabled = false;
        else if (!strcasecmp(in, "Unlock")) e->enabled = true;
        return;
    }
    if (cls_is(e, "logic_auto")) return;
    /* Generic Enable/Disable (triggers and friends). */
    if (en) e->enabled = true;
    else if (dis) {
        e->enabled = false;
        if (e->touching && is_trigger(e)) {
            e->touching = false;
        }
    } else if (tog) e->enabled = !e->enabled;
    else if (cls_is(e, "prop_floor_button") || cls_is(e, "prop_floor_cube_button")) {
        /* PressIn / PressOut are visual-only. */
    }
    (void)caller;
}

static void dispatch(game *g, const char *target, const char *input, const char *param, int caller, int activator)
{
    if (!strcasecmp(target, "!self") || !strcasecmp(target, "!caller")) {
        ent_input(g, caller, input, param, caller, activator);
        return;
    }
    if (!strcasecmp(target, "!activator")) {
        ent_input(g, activator, input, param, caller, activator);
        return;
    }
    if (!strcasecmp(target, "!player") || !strcasecmp(target, "player")) {
        ent_input(g, PLAYER_IDX, input, param, caller, activator);
        return;
    }
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (e->removed) continue;
        if (name_matches(target, e->name) || (!strchr(target, '*') && !strcasecmp(target, e->cls)))
            ent_input(g, i, input, param, caller, activator);
    }
}

static void run_events(game *g)
{
    for (int guard = 0; guard < 8; guard++) {
        bool any = false;
        for (int i = 0; i < g->nev;) {
            if (g->ev[i].time <= g->time + 1e-4f) {
                char target[64], input[40], param[96];
                int caller = g->ev[i].caller, act = g->ev[i].activator;
                wh_strlcpy(target, g->ev[i].target, sizeof(target));
                wh_strlcpy(input, g->ev[i].input, sizeof(input));
                wh_strlcpy(param, g->ev[i].param, sizeof(param));
                g->ev[i] = g->ev[--g->nev];
                dispatch(g, target, input, param, caller, act);
                any = true;
            } else {
                i++;
            }
        }
        if (!any) break;
    }
}

static void update_portal_detectors(game *g)
{
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (e->removed || !e->enabled || e->model < 0 || !cls_is(e, "func_portal_detector")) continue;
        int link = ekvi(e, "LinkageGroupID", 0);
        int mask = 0;
        for (int k = 0; k < MAX_PORTALS; k++) {
            portal *p = &g->portals[k];
            if (p->open && p->link == link && model_contains_point(g->w, e->model, e->ofs, p->o)) mask |= 1 << p->slot;
        }
        int old = (int)e->fval;
        for (int s = 0; s < 2; s++) {
            int bit = 1 << s;
            if ((mask & bit) && !(old & bit)) {
                fire_output(g, i, "OnStartTouchPortal", PLAYER_IDX, NULL);
                fire_output(g, i, s ? "OnStartTouchPortal2" : "OnStartTouchPortal1", PLAYER_IDX, NULL);
            } else if (!(mask & bit) && (old & bit)) {
                fire_output(g, i, "OnEndTouchPortal", PLAYER_IDX, NULL);
                fire_output(g, i, s ? "OnEndTouchPortal2" : "OnEndTouchPortal1", PLAYER_IDX, NULL);
            }
        }
        if (mask == 3 && old != 3) fire_output(g, i, "OnStartTouchBothLinkedPortals", PLAYER_IDX, NULL);
        if (mask != 3 && old == 3) fire_output(g, i, "OnEndTouchBothLinkedPortals", PLAYER_IDX, NULL);
        e->fval = (float)mask;
    }
}

/* Per-frame entity logic: triggers, timers, movers, buttons. */
static void think_entities(game *g, float dt)
{
    player_t *p = &g->pl;
    vec3 pmins, pmaxs;
    player_hull(p, &pmins, &pmaxs);
    vec3 abs_min = v3_add(p->origin, pmins), abs_max = v3_add(p->origin, pmaxs);

    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (e->removed) continue;

        /* Movers */
        if ((cls_prefix(e, "func_door") || cls_is(e, "func_movelinear")) && e->move_pos != e->move_target) {
            float step = e->move_dist > 0 ? e->move_speed * dt / e->move_dist : 1.0f;
            vec3 old = e->ofs;
            if (e->move_pos < e->move_target) e->move_pos = WH_MIN(e->move_target, e->move_pos + step);
            else e->move_pos = WH_MAX(e->move_target, e->move_pos - step);
            if (!cls_is(e, "func_door_rotating"))
                e->ofs = v3_scale(e->move_dir, e->move_pos * e->move_dist);
            vec3 delta = v3_sub(e->ofs, old);
            if (p->on_ground && p->ground_model == e->model) p->origin = v3_add(p->origin, delta);
            else if (e->solid && model_overlaps_box(g->w, e->model, e->ofs, v3_add(p->origin, pmins), v3_add(p->origin, pmaxs)))
                p->origin = v3_add(p->origin, delta);
            if (e->move_pos == e->move_target)
                fire_output(g, i, e->move_pos >= 1.0f ? "OnFullyOpen" : "OnFullyClosed", PLAYER_IDX, NULL);
        }

        if (!e->enabled) continue;

        if (cls_is(e, "logic_timer") && e->wait > 0 && g->time >= e->next_time) {
            float w = e->wait;
            if (ekvi(e, "UseRandomTime", 0)) {
                float lo = ekvf(e, "LowerRandomBound", 1), hi = ekvf(e, "UpperRandomBound", 2);
                w = lo + (hi - lo) * (float)(rand() % 1000) / 1000.0f;
            }
            e->next_time = g->time + w;
            fire_output(g, i, "OnTimer", PLAYER_IDX, NULL);
        }

        /* Floor buttons are pressed by the player or a box resting on them. */
        if (cls_is(e, "prop_floor_button") || cls_is(e, "prop_floor_cube_button")) {
            vec3 bmin = v3_add(e->origin, v3(-40, -40, -4)), bmax = v3_add(e->origin, v3(40, 40, 20));
            bool pressed = abs_max.x > bmin.x && abs_min.x < bmax.x && abs_max.y > bmin.y && abs_min.y < bmax.y &&
                           abs_max.z > bmin.z && abs_min.z < bmax.z;
            for (int k = 0; k < g->nents && !pressed; k++) {
                ent *b = &g->ents[k];
                if (b->removed || !b->enabled || !ent_is_box(b) || b->held) continue;
                vec3 c = b->origin;
                pressed = c.x > bmin.x && c.x < bmax.x && c.y > bmin.y && c.y < bmax.y && c.z - BOX_HALF < bmax.z &&
                          c.z + BOX_HALF > bmin.z;
            }
            if (pressed != e->touching) {
                e->touching = pressed;
                fire_output(g, i, pressed ? "OnPressed" : "OnUnPressed", PLAYER_IDX, NULL);
            }
            continue;
        }

        if (cls_is(e, "weapon_portalgun")) {
            if (v3_len(v3_sub(v3_add(e->origin, v3(0, 0, 8)), player_center(p))) < 56) {
                int lvl = ekvi(e, "CanFirePortal2", 1) ? 2 : 1;
                if (lvl > g->gun) g->gun = lvl;
                e->removed = true;
                fire_output(g, i, "OnPlayerPickup", PLAYER_IDX, NULL);
            }
            continue;
        }

        if (e->model < 0 || !is_trigger(e) || cls_is(e, "func_noportal_volume") || cls_is(e, "func_portal_detector"))
            continue;

        int sf = e->spawnflags;
        /* Most triggers need the "clients" flag; level changes always react to the player. */
        bool player_ok = (sf & 1) || cls_is(e, "trigger_changelevel");
        bool touching = player_ok && model_overlaps_box(g->w, e->model, e->ofs, abs_min, abs_max);
        if (cls_is(e, "trigger_portal_cleanser")) {
            if (touching) {
                for (int k = 0; k < MAX_PORTALS; k++)
                    if (g->portals[k].link == 0 && g->portals[k].open) {
                        close_portal(g, k);
                        fire_output(g, i, "OnFizzle", PLAYER_IDX, NULL);
                    }
                if (p->held >= 0) {
                    ent *b = &g->ents[p->held];
                    b->held = false;
                    b->removed = true;
                    p->held = -1;
                    fire_output(g, i, "OnDissolve", PLAYER_IDX, NULL);
                }
            }
            for (int k = 0; k < g->nents; k++) {
                ent *b = &g->ents[k];
                if (b->removed || !ent_is_box(b)) continue;
                if (model_overlaps_box(g->w, e->model, e->ofs, v3_sub(b->origin, v3(BOX_HALF, BOX_HALF, BOX_HALF)),
                                       v3_add(b->origin, v3(BOX_HALF, BOX_HALF, BOX_HALF)))) {
                    b->removed = true;
                    if (b->held) { b->held = false; p->held = -1; }
                    fire_output(g, i, "OnDissolve", PLAYER_IDX, NULL);
                }
            }
        }
        if (cls_is(e, "trigger_hurt") && touching) {
            float dmg = ekvf(e, "damage", 10);
            p->health -= dmg * dt * 2.0f;
            if (dmg >= 100) p->health = 0;
        }
        if (cls_is(e, "trigger_push") && touching) {
            vec3 f;
            angle_vectors(parse_vec(ekv(e, "pushdir"), v3(0, 0, 0)), &f, NULL, NULL);
            p->vel = v3_mad(p->vel, f, ekvf(e, "speed", 40) * dt * 10.0f);
            p->on_ground = false;
        }
        if (touching && !e->touching) {
            e->touching = true;
            fire_output(g, i, "OnStartTouch", PLAYER_IDX, NULL);
            fire_output(g, i, "OnStartTouchAll", PLAYER_IDX, NULL);
            if (cls_is(e, "trigger_once") || cls_is(e, "trigger_multiple") || cls_is(e, "trigger_portal_cleanser")) {
                fire_output(g, i, "OnTrigger", PLAYER_IDX, NULL);
                e->next_time = g->time + e->wait;
                if (cls_is(e, "trigger_once")) e->removed = true;
            }
            if (cls_is(e, "trigger_changelevel") && !(sf & 2))
                request_level_change(g, ekv(e, "map"), ekv(e, "landmark"));
            if (cls_is(e, "trigger_teleport")) {
                const char *t = ekv(e, "target");
                for (int k = 0; t && k < g->nents; k++)
                    if (name_matches(t, g->ents[k].name)) {
                        p->origin = g->ents[k].origin;
                        p->angles = v3(g->ents[k].angles.x, g->ents[k].angles.y, 0);
                        p->vel = v3(0, 0, 0);
                        break;
                    }
            }
        } else if (touching && cls_is(e, "trigger_multiple") && e->wait >= 0 && g->time >= e->next_time) {
            fire_output(g, i, "OnTrigger", PLAYER_IDX, NULL);
            e->next_time = g->time + e->wait;
        } else if (!touching && e->touching) {
            e->touching = false;
            fire_output(g, i, "OnEndTouch", PLAYER_IDX, NULL);
            fire_output(g, i, "OnEndTouchAll", PLAYER_IDX, NULL);
        }
    }
}

static void spawn_entity(game *g, int i, kv_node *blk)
{
    ent *e = &g->ents[i];
    memset(e, 0, sizeof(*e));
    e->kv = blk;
    e->model = -1;
    e->portal_index = -1;
    e->enabled = true;
    e->visible = true;
    const char *cls = kv_get(blk, "classname");
    wh_strlcpy(e->cls, cls ? cls : "", sizeof(e->cls));
    const char *name = kv_get(blk, "targetname");
    wh_strlcpy(e->name, name ? name : "", sizeof(e->name));
    e->origin = parse_vec(kv_get(blk, "origin"), v3(0, 0, 0));
    e->angles = parse_vec(kv_get(blk, "angles"), v3(0, 0, 0));
    const char *ang = kv_get(blk, "angle");
    if (ang) {
        float a = (float)atof(ang);
        if (a == -1) e->angles = v3(-90, 0, 0);
        else if (a == -2) e->angles = v3(90, 0, 0);
        else e->angles.y = a;
    }
    e->spawn_origin = e->origin;
    e->spawn_angles = e->angles;
    e->spawnflags = kv_geti(blk, "spawnflags", 0);
    const char *model = kv_get(blk, "model");
    if (model && model[0] == '*') {
        int m = atoi(model + 1);
        if (m > 0 && (u32)m < g->w->nmodels) e->model = m;
    }
    e->wait = kv_getf(blk, "wait", cls_is(e, "trigger_multiple") ? 1.0f : 0.0f);
    if (kv_geti(blk, "StartDisabled", 0)) e->enabled = false;
    for (kv_node *n = blk->child; n; n = n->next)
        if (n->value && (n->key[0] == 'O' || n->key[0] == 'o')) add_output(e, n->key, n->value);

    /* Brush entity solidity. */
    if (e->model > 0) {
        e->solid = cls_prefix(e, "func_door") || cls_is(e, "func_movelinear") || cls_is(e, "func_brush") ||
                   cls_is(e, "func_wall") || cls_is(e, "func_wall_toggle") || cls_is(e, "func_button") ||
                   cls_is(e, "func_breakable") || cls_is(e, "func_physbox") || cls_is(e, "func_tracktrain") ||
                   cls_is(e, "func_rotating") || cls_is(e, "func_detail") || cls_is(e, "func_lod");
        if (cls_is(e, "func_brush")) {
            int solidity = kv_geti(blk, "Solidity", 0);
            if (solidity == 1) e->solid = false;
            if (!e->enabled) { e->visible = false; if (solidity != 2) e->solid = false; }
        }
        if (cls_is(e, "func_wall_toggle") && (e->spawnflags & 1)) { e->visible = false; e->solid = false; }
    }
    if (cls_prefix(e, "func_door") || cls_is(e, "func_movelinear")) {
        vec3 md = parse_vec(kv_get(blk, "movedir"), e->angles);
        angle_vectors(md, &e->move_dir, NULL, NULL);
        e->move_speed = kv_getf(blk, "speed", 100);
        if (e->move_speed <= 0) e->move_speed = 100;
        if (cls_is(e, "func_movelinear")) {
            e->move_dist = kv_getf(blk, "MoveDistance", 100);
            e->move_pos = e->move_target = WH_CLAMP(kv_getf(blk, "StartPosition", 0), 0, 1);
        } else if (e->model > 0) {
            const whm_model *m = &g->w->models[e->model];
            vec3 size = v3(m->maxs[0] - m->mins[0], m->maxs[1] - m->mins[1], m->maxs[2] - m->mins[2]);
            vec3 ad = v3(fabsf(e->move_dir.x), fabsf(e->move_dir.y), fabsf(e->move_dir.z));
            e->move_dist = WH_MAX(0.0f, v3_dot(ad, size) - kv_getf(blk, "lip", 0));
            if (e->spawnflags & 1) e->move_pos = e->move_target = 1; /* starts open */
        }
        e->ofs = v3_scale(e->move_dir, e->move_pos * e->move_dist);
    }
    if (cls_is(e, "logic_timer")) {
        e->wait = kv_getf(blk, "RefireTime", 1);
        e->next_time = e->wait;
    }
    if (cls_is(e, "math_counter")) {
        e->fval = kv_getf(blk, "startvalue", 0);
        e->fmin = kv_getf(blk, "min", 0);
        e->fmax = kv_getf(blk, "max", 0);
    }
    if (cls_is(e, "logic_compare")) {
        e->fval = kv_getf(blk, "InitialValue", 0);
        e->fcmp = kv_getf(blk, "CompareValue", 0);
    }
    if (cls_is(e, "logic_branch")) e->fval = kv_getf(blk, "InitialValue", 0);
    if (cls_is(e, "prop_portal")) {
        int link = WH_CLAMP(kv_geti(blk, "LinkageGroupID", 0), 0, MAX_PORTALS / 2 - 1);
        int slot = kv_geti(blk, "PortalTwo", 0) ? 1 : 0;
        e->portal_index = link * 2 + slot;
        g->portals[e->portal_index].link = link;
        g->portals[e->portal_index].slot = slot;
    }
}

bool game_start(game *g, world *w, const game_spawn *sp)
{
    memset(g, 0, sizeof(*g));
    g->w = w;
    for (int i = 0; i < MAX_PORTALS; i++) {
        g->portals[i].link = i / 2;
        g->portals[i].slot = i & 1;
    }
    g->kvroot = kv_parse(w->ents, w->nents);
    int n = 0;
    for (kv_node *b = g->kvroot ? g->kvroot->child : NULL; b; b = b->next) n++;
    g->ents = calloc(n ? n : 1, sizeof(ent));
    if (!g->ents) return false;
    for (kv_node *b = g->kvroot ? g->kvroot->child : NULL; b; b = b->next) spawn_entity(g, g->nents++, b);

    /* Entities owned by a template stay hidden until spawned. */
    for (int i = 0; i < g->nents; i++) {
        ent *t = &g->ents[i];
        if (!cls_is(t, "point_template") || (t->spawnflags & 2)) continue;
        for (int k = 1; k <= 16; k++) {
            char key[16];
            snprintf(key, sizeof(key), "Template%02d", k);
            const char *nm = ekv(t, key);
            if (!nm || !nm[0]) continue;
            for (int j = 0; j < g->nents; j++)
                if (name_matches(nm, g->ents[j].name)) { g->ents[j].removed = true; g->ents[j].is_template = true; }
        }
    }

    const whm_model *wm = &w->models[0];
    g->kill_floor = v3(0, 0, wm->mins[2] - 512);
    g->gun = sp ? sp->gun : 0;
    player_t *p = &g->pl;
    p->health = 100;
    p->held = -1;
    p->ground_model = -1;
    vec3 start = v3(0, 0, 0), ang = v3(0, 0, 0);
    bool found = false;
    for (int i = 0; i < g->nents; i++)
        if (cls_is(&g->ents[i], "info_player_start")) {
            start = g->ents[i].origin;
            ang = g->ents[i].angles;
            found = true;
            if (g->ents[i].spawnflags & 1) break; /* master spawn */
        }
    if (!found) start = v3((wm->mins[0] + wm->maxs[0]) * 0.5f, (wm->mins[1] + wm->maxs[1]) * 0.5f, wm->maxs[2] - 80);
    p->origin = start;
    p->angles = v3(ang.x, ang.y, 0);
    if (sp && sp->has_landmark) {
        for (int i = 0; i < g->nents; i++)
            if (cls_is(&g->ents[i], "info_landmark") && !strcasecmp(g->ents[i].name, sp->landmark)) {
                p->origin = v3_add(g->ents[i].origin, sp->rel_pos);
                p->angles = sp->angles;
                p->vel = sp->vel;
                break;
            }
    }
    g->spawn_pos = p->origin;
    g->spawn_ang = p->angles;

    for (int i = 0; i < g->nents; i++)
        if (cls_is(&g->ents[i], "prop_portal") && kv_geti(g->ents[i].kv, "Activated", 0)) set_portal_from_ent(g, i, true);
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (!cls_is(e, "logic_auto") || e->removed) continue;
        fire_output(g, i, "OnMapSpawn", PLAYER_IDX, NULL);
        fire_output(g, i, (sp && !sp->fresh) ? "OnMapTransition" : "OnNewGame", PLAYER_IDX, NULL);
        if (e->spawnflags & 1) e->removed = true;
    }
    run_events(g);
    return true;
}

void game_free(game *g)
{
    for (int i = 0; i < g->nents; i++) free(g->ents[i].outs);
    free(g->ents);
    kv_free(g->kvroot);
    memset(g, 0, sizeof(*g));
}

void game_eye(const game *g, vec3 *eye, vec3 *fwd, vec3 *left, vec3 *up)
{
    *eye = v3_add(g->pl.origin, v3(0, 0, g->pl.crouched ? 28 : 64));
    angle_vectors(g->pl.angles, fwd, left, up);
}

bool ent_draw_model(const game *g, int i, int *model, vec3 *ofs)
{
    const ent *e = &g->ents[i];
    if (e->removed || e->model <= 0 || !e->visible) return false;
    *model = e->model;
    *ofs = e->ofs;
    return true;
}

void game_update(game *g, const game_input *in, float dt)
{
    if (dt > 0.1f) dt = 0.1f;
    player_t *p = &g->pl;
    p->angles.y += in->look_yaw;
    p->angles.x = WH_CLAMP(p->angles.x + in->look_pitch, -89.0f, 89.0f);
    if (p->angles.y > 180) p->angles.y -= 360;
    if (p->angles.y < -180) p->angles.y += 360;
    /* Ease out any roll left from a portal. */
    p->angles.z *= 0.9f;

    if (in->fire1 && g->gun >= 1) shoot_portal(g, 0);
    if (in->fire2 && g->gun >= 2) shoot_portal(g, 1);
    if (in->use) player_use(g);

    player_move(g, in, dt);
    for (int i = 0; i < g->nents; i++) {
        ent *e = &g->ents[i];
        if (!e->removed && e->enabled && ent_is_box(e)) update_box(g, i, dt);
    }
    g->time += dt;
    think_entities(g, dt);
    run_events(g);

    if (p->origin.z < g->kill_floor.z || p->health <= 0) g->want_restart = true;
    if (g->message[0] && g->time > g->message_until) g->message[0] = 0;
}
