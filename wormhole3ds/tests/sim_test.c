/*
 * Headless tests for the Wormhole3DS core: converts the synthetic test game
 * (tests/make_testgame.py) and plays it without a screen.
 */
#include "../src/core/common.h"
#include "../src/core/fs.h"
#include "../src/core/whm.h"
#include "../src/core/world.h"
#include "../src/core/game.h"
#include "../src/core/vtf.h"
#include <stdio.h>
#include <stdlib.h>

static int failures, checks;
#define CHECK(cond, ...)                                       \
    do {                                                       \
        checks++;                                              \
        if (!(cond)) {                                         \
            failures++;                                        \
            printf("FAIL %s:%d: ", __FILE__, __LINE__);        \
            printf(__VA_ARGS__);                               \
            printf("\n");                                      \
        }                                                      \
    } while (0)

static void step(game *g, game_input in, int frames)
{
    for (int i = 0; i < frames; i++) {
        game_update(g, &in, 1.0f / 30.0f);
        in.jump = in.use = in.fire1 = in.fire2 = false;
        in.look_yaw = in.look_pitch = 0;
    }
}

static void face(game *g, float pitch, float yaw)
{
    g->pl.angles = v3(pitch, yaw, 0);
}

static bool branch_value(game *g, const char *name)
{
    for (int i = 0; i < g->nents; i++)
        if (!strcmp(g->ents[i].name, name)) return g->ents[i].fval != 0;
    return false;
}

static int find_ent(game *g, const char *cls)
{
    for (int i = 0; i < g->nents; i++)
        if (!strcmp(g->ents[i].cls, cls)) return i;
    return -1;
}

static void test_tiling(void)
{
    /* 8x8 image: the bottom-left pixel goes first in memory. */
    u8 rgba[8 * 8 * 4];
    memset(rgba, 0, sizeof(rgba));
    u8 *bl = rgba + (7 * 8 + 0) * 4; /* row 7 = bottom */
    bl[0] = 255; bl[3] = 255;
    u8 *tr = rgba + (0 * 8 + 7) * 4; /* top right */
    tr[2] = 255; tr[3] = 255;
    u16 out[64];
    tex_encode_3ds(rgba, 8, 8, WH_TEX_RGB565, (u8 *)out);
    CHECK(out[0] == 0xF800, "bottom-left texel first (got %04x)", out[0]);
    CHECK(out[63] == 0x001F, "top-right texel last (got %04x)", out[63]);
}

int main(int argc, char **argv)
{
    if (argc < 3) {
        fprintf(stderr, "usage: sim_test <testgame folder> <scratch dir>\n");
        return 1;
    }
    test_tiling();

    CHECK(fs_mount_game_folder(argv[1]) >= 2, "mount folder + vpk");
    fs_mapname maps[16];
    int nm = fs_list_maps(maps, 16);
    CHECK(nm == 2 && !strcmp(maps[0].name, "test_room"), "map list (%d)", nm);
    CHECK(fs_exists("materials/dev/test_wall.vmt"), "vpk lookup");
    CHECK(fs_exists("MATERIALS\\DEV\\TEST_WALL.VTF"), "case-insensitive lookup");
    CHECK(fs_exists("materials/dev/test_floor.vtf"), "loose file lookup");
    u32 sz = 0;
    char *vmt = fs_load("materials/dev/test_wall.vmt", &sz);
    CHECK(vmt && strstr(vmt, "$basetexture"), "preload + archive bytes joined");
    free(vmt);

    char out[512], err[256];
    snprintf(out, sizeof(out), "%s/test_room.whm", argv[2]);
    wh_convert_opts opts = { 128 };
    bool ok = whm_convert("test_room", out, &opts, NULL, err, sizeof(err));
    CHECK(ok, "convert: %s", err);
    if (!ok) return 1;

    world w;
    ok = world_load(&w, out, NULL, NULL, err, sizeof(err));
    CHECK(ok, "load: %s", err);
    if (!ok) return 1;
    printf("map: %u textures, %u lightmap pages, %u verts, %u batches, %u models, %u brushes\n", w.ntex, w.lm_pages,
           w.nverts, w.nbatches, w.nmodels, w.nbrushes);
    CHECK(w.nmodels == 4, "models");
    CHECK(w.ntex >= 5, "textures (%u)", w.ntex);
    int missing = 0, patched = 0, glass = 0;
    for (u32 i = 0; i < w.ntex; i++) {
        if (w.tex[i].flags & WHM_TF_MISSING) missing++;
        if (!strcmp(w.tex[i].name, "dev/test_floor") && !(w.tex[i].flags & WHM_TF_MISSING)) patched++;
        if (!strcmp(w.tex[i].name, "dev/test_glass")) glass = (w.tex[i].flags & WHM_TF_TRANSLUCENT) && w.tex[i].fmt == WH_TEX_RGBA4444;
    }
    CHECK(missing == 1, "exactly the door texture is missing (%d)", missing);
    CHECK(patched == 1, "pakfile patch material resolved to its base texture");
    CHECK(glass, "translucent glass keeps alpha");
    CHECK(w.models[1].num_batches > 0 && w.models[2].num_batches == 0, "door drawn, trigger not");
    for (u32 i = 0; i < w.nverts; i++) {
        float lu = w.verts[i].lm[0], lv = w.verts[i].lm[1];
        if (lu < 0 || lu > 1 || lv < 0 || lv > 1) { CHECK(0, "lightmap uv in range"); break; }
    }
    int noportal_sides = 0;
    for (u32 i = 0; i < w.nsides; i++) noportal_sides += !!(w.sides[i].flags & WHM_SIDE_NOPORTAL);
    CHECK(noportal_sides > 0, "noportal sides marked");

    /* Texture data readable at its offset. */
    u8 *td = malloc(w.tex[0].data_size);
    CHECK(world_read(&w, w.tex[0].data_ofs, w.tex[0].data_size, td), "read texture");
    free(td);

    /* ---------------- gameplay ---------------- */
    game g;
    game_spawn sp = { 0 };
    sp.fresh = true;
    CHECK(game_start(&g, &w, &sp), "game start");
    game_input idle = { 0 };
    step(&g, idle, 30);
    CHECK(g.pl.on_ground, "player lands on floor (z=%.1f)", g.pl.origin.z);
    CHECK(fabsf(g.pl.origin.z) < 0.5f, "standing at floor height (z=%.2f)", g.pl.origin.z);
    CHECK(g.message[0] && strstr(g.message, "Test chamber"), "logic_auto -> relay -> game_text");
    CHECK(branch_value(&g, "visit_flag"), "trigger_once at spawn -> counter -> branch");

    /* Walk onto the portal device (it is 70 units ahead). */
    CHECK(g.gun == 0, "no gun at start");
    game_input fwd = { 0 };
    fwd.move_fwd = 1;
    face(&g, 0, -90);
    step(&g, fwd, 15);
    CHECK(g.gun == 2, "picked up portal device (gun=%d, y=%.0f)", g.gun, g.pl.origin.y);

    /* Jump. */
    float z0 = g.pl.origin.z;
    game_input jump = { 0 };
    jump.jump = true;
    step(&g, jump, 1);
    step(&g, idle, 8);
    CHECK(g.pl.origin.z > z0 + 30, "jump height (%.1f)", g.pl.origin.z - z0);
    step(&g, idle, 30);
    CHECK(g.pl.on_ground, "landed again");

    /* Walls block: run into the north wall. */
    face(&g, 0, 90);
    step(&g, fwd, 90);
    CHECK(g.pl.origin.y <= 512 - 16 + 0.5f && g.pl.origin.y > 480, "stopped by wall (y=%.2f)", g.pl.origin.y);

    /* Step up onto the 16-unit block. */
    g.pl.origin = v3(-250, 120, 0);
    g.pl.vel = v3(0, 0, 0);
    face(&g, 0, 90);
    step(&g, fwd, 30);
    CHECK(g.pl.origin.z > 15.5f, "climbed step (z=%.1f)", g.pl.origin.z);

    /* The north wall is metal: portals must fail there. */
    g.pl.origin = v3(0, 0, 0);
    face(&g, 0, 90);
    game_input f1 = { 0 };
    f1.fire1 = true;
    step(&g, f1, 1);
    CHECK(!g.portals[0].open, "no portal on noportal surface");

    /* Glass blocks the shot. */
    g.pl.origin = v3(100, 200, 0);
    face(&g, 0, 0);
    step(&g, f1, 1);
    CHECK(!g.portals[0].open, "no portal through/on glass");

    /* Place portals on east and west walls. */
    g.pl.origin = v3(0, -200, 0);
    face(&g, 0, 0);    /* east */
    step(&g, f1, 1);
    CHECK(g.portals[0].open, "primary portal on east wall");
    game_input f2 = { 0 };
    f2.fire2 = true;
    face(&g, 0, 180);  /* west */
    step(&g, f2, 1);
    CHECK(g.portals[1].open, "secondary portal on west wall");
    if (g.portals[0].open) {
        portal *p = &g.portals[0];
        CHECK(fabsf(p->o.x - 512) < 0.6f && p->n.x < -0.99f, "east portal on the wall plane (x=%.2f)", p->o.x);
        CHECK(p->o.z >= PORTAL_HH - 0.5f, "portal nudged above the floor (z=%.1f)", p->o.z);
    }

    /* Walk into the east portal and come out of the west one. */
    if (g.portals[0].open && g.portals[1].open) {
        g.pl.origin = v3(g.portals[0].o.x - 120, g.portals[0].o.y, 0);
        g.pl.vel = v3(0, 0, 0);
        face(&g, 0, 0);
        int frames = 0;
        while (frames < 120 && g.pl.origin.x > 0) { step(&g, fwd, 1); frames++; }
        CHECK(g.pl.origin.x < -400, "came out of the west portal (x=%.1f after %d frames)", g.pl.origin.x, frames);
        CHECK(fabsf(g.pl.angles.y) < 1.0f || fabsf(fabsf(g.pl.angles.y) - 360) < 1.0f,
              "facing out of the exit portal (yaw=%.1f)", g.pl.angles.y);
        CHECK(g.pl.vel.x > 50, "momentum carried through (vx=%.1f)", g.pl.vel.x);
    }

    /* Carry the cube onto the floor button: the door opens. */
    int cube = find_ent(&g, "prop_weighted_cube");
    CHECK(cube >= 0, "cube exists");
    step(&g, idle, 15);
    CHECK(g.ents[cube].on_ground && fabsf(g.ents[cube].origin.z - 16) < 1.0f, "cube rests on the floor (z=%.1f)",
          g.ents[cube].origin.z);
    g.pl.origin = v3(-300, -230, 0);
    g.pl.vel = v3(0, 0, 0);
    face(&g, 30, -90);
    game_input use = { 0 };
    use.use = true;
    step(&g, use, 1);
    CHECK(g.pl.held == cube, "picked up cube");
    /* Walk to the button with the cube. */
    for (int i = 0; i < 200; i++) {
        vec3 target = v3(300, -255, 0);
        vec3 d = v3_sub(target, g.pl.origin);
        d.z = 0;
        if (v3_len(d) < 8) break;
        face(&g, 30, atan2f(d.y, d.x) * 180.0f / (float)M_PI);
        step(&g, fwd, 1);
    }
    face(&g, 60, -90);
    step(&g, idle, 10);
    step(&g, use, 1); /* drop */
    CHECK(g.pl.held == -1, "dropped cube");
    g.pl.origin = v3(0, 0, 0); /* step away so only the cube presses it */
    step(&g, idle, 60);
    int btn = find_ent(&g, "prop_floor_button");
    CHECK(g.ents[btn].touching, "cube holds the button down (cube at %.0f %.0f %.0f)", g.ents[cube].origin.x,
          g.ents[cube].origin.y, g.ents[cube].origin.z);
    CHECK(branch_value(&g, "door_open_flag"), "door fully open");

    /* Walk through the door down the corridor to the level change. */
    g.pl.origin = v3(0, -450, 0);
    face(&g, 0, -90);
    step(&g, fwd, 150);
    CHECK(!strcmp(g.next_map, "test_room2") && !strcmp(g.next_landmark, "lm"), "level change requested (%s)",
          g.next_map);

    /* Load the next map relative to the landmark. */
    vec3 rel = v3_sub(g.pl.origin, v3(0, -780, 0));
    game_free(&g);
    world_free(&w);
    snprintf(out, sizeof(out), "%s/test_room2.whm", argv[2]);
    ok = whm_convert("test_room2", out, &opts, NULL, err, sizeof(err)) && world_load(&w, out, NULL, NULL, err, sizeof(err));
    CHECK(ok, "second map: %s", err);
    if (ok) {
        game_spawn sp2 = { 0 };
        sp2.gun = 2;
        sp2.has_landmark = true;
        wh_strlcpy(sp2.landmark, "lm", sizeof(sp2.landmark));
        sp2.rel_pos = rel;
        CHECK(game_start(&g, &w, &sp2), "start second map");
        CHECK(fabsf(g.pl.origin.y - (-780 + rel.y)) < 0.01f && g.gun == 2, "carried over at the landmark");
        game_free(&g);
        world_free(&w);
    }
    fs_unmount_all();
    printf("%d/%d checks passed\n", checks - failures, checks);
    return failures ? 1 : 0;
}
