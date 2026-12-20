/*
 * Gameplay: player movement, portals, carried objects and the map entity
 * input/output system. Platform-independent; the 3DS layer feeds input and
 * draws what this exposes.
 */
#ifndef WH_GAME_H
#define WH_GAME_H

#include "world.h"
#include "kv.h"

#define PORTAL_HW 32.0f      /* half width  */
#define PORTAL_HH 54.0f      /* half height */
#define MAX_PORTALS 8
#define MAX_EVENTS 256
#define MAX_OUTPUTS_PER_ENT 48

typedef struct {
    bool open;
    int link;           /* linkage group; the player's pair is group 0 */
    int slot;           /* 0 = primary, 1 = secondary */
    vec3 o, n, l, u;    /* centre, normal (out of the wall), left, up */
} portal;

typedef struct {
    char output[40];
    char target[64];
    char input[40];
    char param[96];
    float delay;
    int times;          /* -1 = unlimited */
} ent_output;

typedef struct ent {
    char cls[48];
    char name[64];
    vec3 origin, angles;
    vec3 spawn_origin, spawn_angles;
    int model;              /* brush model index or -1 */
    vec3 ofs;               /* brush model displacement (doors etc.) */
    int spawnflags;
    bool removed, enabled, touching, solid, visible, is_template;
    kv_node *kv;
    ent_output *outs;
    int nouts;
    /* class state */
    float fval, fmin, fmax, fcmp;   /* counters / compare / branch / timer */
    float next_time, wait;
    float move_pos, move_target, move_speed, move_dist; /* doors: 0..1 */
    vec3 move_dir;
    vec3 vel;               /* carried boxes */
    bool on_ground, held;
    int portal_index;       /* prop_portal -> index into game.portals */
} ent;

typedef struct {
    float move_fwd, move_side;  /* -1..1 */
    float look_yaw, look_pitch; /* degrees this frame */
    bool jump, crouch, use;     /* jump/use: pressed this frame; crouch: held */
    bool fire1, fire2;          /* pressed this frame */
} game_input;

typedef struct {
    vec3 origin;            /* feet */
    vec3 vel;
    vec3 angles;            /* pitch, yaw, roll */
    bool on_ground, crouched;
    int ground_model;
    float health;
    int held;               /* entity index of the carried box or -1 */
} player_t;

typedef struct {
    bool fresh;             /* started from the menu (not a level change) */
    int gun;                /* 0 none, 1 primary only, 2 both */
    bool has_landmark;      /* carry the player over relative to a landmark */
    char landmark[64];
    vec3 rel_pos, vel, angles;
} game_spawn;

typedef struct {
    world *w;
    kv_node *kvroot;
    ent *ents;
    int nents;
    player_t pl;
    portal portals[MAX_PORTALS];
    int gun;
    float time;
    struct { float time; int caller, activator; char target[64], input[40], param[96]; } ev[MAX_EVENTS];
    int nev;
    char next_map[64];      /* set when the map asks for a level change */
    char next_landmark[64];
    bool want_restart;      /* player died */
    char message[160];      /* on-screen text from the map (game_text) or the engine */
    float message_until;
    float shot_flash[2];    /* time a portal shot failed (for feedback) */
    vec3 spawn_pos, spawn_ang;
    vec3 kill_floor;        /* below this z the player is reset */
} game;

bool game_start(game *g, world *w, const game_spawn *sp);
void game_free(game *g);
void game_update(game *g, const game_input *in, float dt);

void game_eye(const game *g, vec3 *eye, vec3 *fwd, vec3 *left, vec3 *up);
/* Matrix taking points through portal a to the other side of its partner. */
bool game_portal_xform(const game *g, int a, mat4 *out, int *partner);
int  game_portal_partner(const game *g, int a);

/* Fill the parts of a trace env for an object (adds solid brush entities, and
 * portal holes if the box is inside an open portal's opening). */
void game_build_env(const game *g, trace_env *e, vec3 center, bool with_holes);

/* Helpers for the renderer */
bool ent_draw_model(const game *g, int i, int *model, vec3 *ofs);
bool ent_is_box(const ent *e);

#endif
