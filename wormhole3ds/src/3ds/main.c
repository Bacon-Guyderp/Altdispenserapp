/*
 * Wormhole3DS - 3DS front end.
 *
 * Top screen: the game. Bottom screen: menus, status and text from the map.
 * Game data comes only from the user's own files in sdmc:/3ds/wormhole3ds/game.
 */
#include <3ds.h>
#include <citro3d.h>
#include <stdio.h>
#include <stdlib.h>
#include <dirent.h>
#include <sys/stat.h>
#include <strings.h>
#include "../core/common.h"
#include "../core/fs.h"
#include "../core/whm.h"
#include "../core/world.h"
#include "../core/game.h"
#include "render.h"

#define ROOT     "sdmc:/3ds/wormhole3ds"
#define GAMEDIR  ROOT "/game"
#define CACHEDIR ROOT "/cache"
#define SETTINGS ROOT "/settings.txt"
#define MAX_MAPS 512

extern bool g_clip_flip;

static PrintConsole s_con;

typedef struct {
    int tex_size;
    float look_speed;
    bool invert_y;
} settings;

static settings s_set = { 128, 1.0f, false };

static fs_mapname s_maps[MAX_MAPS];
static int s_nmaps;

/* ------------------------------------------------------------------------ */

static void con_log(const char *msg)
{
    printf("%s\n", msg);
}

static void parse_color(const char *v, u32 *out)
{
    unsigned int c;
    if (sscanf(v, "%x", &c) == 1) *out = c & 0xFFFFFF;
}

static void load_settings(void)
{
    FILE *f = fopen(SETTINGS, "r");
    if (!f) {
        f = fopen(SETTINGS, "w");
        if (f) {
            fprintf(f, "# Wormhole3DS settings\n"
                       "# Largest texture edge when converting maps: 64, 128 or 256.\n"
                       "# 128 suits an original 3DS; 256 needs a New 3DS. Delete the cache folder after changing it.\n"
                       "texture_size=128\n"
                       "look_speed=1.0\n"
                       "invert_y=0\n"
                       "fov=62\n"
                       "portal_color_1=20D0C0\n"
                       "portal_color_2=E040B0\n"
                       "# Troubleshooting: set to 1 if looking into a portal shows only the wall.\n"
                       "portal_clip_flip=0\n");
            fclose(f);
        }
        return;
    }
    char line[128];
    while (fgets(line, sizeof(line), f)) {
        char key[64], val[64];
        if (line[0] == '#' || sscanf(line, " %63[^=]=%63s", key, val) != 2) continue;
        if (!strcmp(key, "texture_size")) s_set.tex_size = WH_CLAMP(atoi(val), 64, 512);
        else if (!strcmp(key, "look_speed")) s_set.look_speed = WH_CLAMP((float)atof(val), 0.1f, 5.0f);
        else if (!strcmp(key, "invert_y")) s_set.invert_y = atoi(val) != 0;
        else if (!strcmp(key, "fov")) g_render_settings.fov = WH_CLAMP((float)atof(val), 40.0f, 90.0f);
        else if (!strcmp(key, "portal_color_1")) parse_color(val, &g_render_settings.portal_color[0]);
        else if (!strcmp(key, "portal_color_2")) parse_color(val, &g_render_settings.portal_color[1]);
        else if (!strcmp(key, "portal_clip_flip")) g_clip_flip = atoi(val) != 0;
    }
    fclose(f);
}

static int cmp_str(const void *a, const void *b) { return strcasecmp((const char *)a, (const char *)b); }

/* Mount every folder in game/ like the engine's search path: mod folders
 * first, shared "hl2" content last. */
static int mount_game(void)
{
    fs_unmount_all();
    DIR *d = opendir(GAMEDIR);
    if (!d) return 0;
    char names[32][64];
    int n = 0;
    struct dirent *e;
    while ((e = readdir(d)) && n < 32) {
        if (e->d_name[0] == '.') continue;
        char full[300];
        snprintf(full, sizeof(full), "%s/%s", GAMEDIR, e->d_name);
        struct stat st;
        if (stat(full, &st) == 0 && S_ISDIR(st.st_mode)) wh_strlcpy(names[n++], e->d_name, 64);
    }
    closedir(d);
    qsort(names, n, 64, cmp_str);
    int mounted = 0;
    for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < n; i++) {
            bool shared = !strcasecmp(names[i], "hl2") || !strcasecmp(names[i], "platform");
            if (shared != (pass == 1)) continue;
            char full[300];
            snprintf(full, sizeof(full), "%s/%s", GAMEDIR, names[i]);
            mounted += fs_mount_game_folder(full);
        }
    mounted += fs_mount_game_folder(GAMEDIR);
    return mounted;
}

static void ensure_dirs(void)
{
    mkdir("sdmc:/3ds", 0777);
    mkdir(ROOT, 0777);
    mkdir(GAMEDIR, 0777);
    mkdir(CACHEDIR, 0777);
}

/* ------------------------------------------------------------------------ */

static void progress(int pm, const char *stage)
{
    printf("\x1b[12;0H\x1b[2K  %s\n\x1b[2K  [", stage);
    int bars = pm * 30 / 1000;
    for (int i = 0; i < 30; i++) putchar(i < bars ? '#' : '.');
    printf("] %3d%%", pm / 10);
    gfxFlushBuffers();
}

static bool cache_path_for(const char *map, char *out, size_t n)
{
    snprintf(out, n, "%s/%s.whm", CACHEDIR, map);
    return true;
}

/* Load (converting first if needed) a map. */
static bool open_map(const char *map, world *w, char *err, size_t errlen)
{
    char path[300];
    cache_path_for(map, path, sizeof(path));
    consoleClear();
    printf("\x1b[2;0H  Loading %s\n", map);
    if (world_load(w, path, linearAlloc, linearFree, err, errlen)) {
        if (w->hdr.tex_max_dim == (u32)s_set.tex_size) return true;
        world_free(w);
    }
    printf("\n  First visit: converting the map\n  from your game files...\n");
    wh_convert_opts opts = { s_set.tex_size };
    u64 t0 = osGetTime();
    if (!whm_convert(map, path, &opts, progress, err, errlen)) return false;
    printf("\n\n  Converted in %.1f s\n", (osGetTime() - t0) / 1000.0);
    return world_load(w, path, linearAlloc, linearFree, err, errlen);
}

/* ------------------------------------------------------------------------ */

static void show_setup_help(void)
{
    consoleClear();
    printf("\x1b[1;0H Wormhole3DS\n\n"
           " No game files found.\n\n"
           " Copy the game folders from your\n"
           " own PC installation to:\n\n"
           "  sdmc:/3ds/wormhole3ds/game/\n\n"
           " For Portal (2007) that is:\n"
           "  .../Portal/portal -> game/portal\n"
           "  .../Portal/hl2    -> game/hl2\n\n"
           " Only the *.vpk files and the maps\n"
           " and materials folders are needed.\n\n"
           " Press START to exit.");
}

static int menu_select(int current)
{
    int sel = current < 0 ? 0 : current;
    int top = 0;
    const int rows = 22;
    for (;;) {
        if (sel < top) top = sel;
        if (sel >= top + rows) top = sel - rows + 1;
        consoleClear();
        printf("\x1b[0;0H Wormhole3DS - choose a map (%d)\n", s_nmaps);
        for (int i = 0; i < rows && top + i < s_nmaps; i++) {
            char cached[300];
            cache_path_for(s_maps[top + i].name, cached, sizeof(cached));
            struct stat st;
            bool have = stat(cached, &st) == 0;
            printf("%s%-30.30s%s\n", top + i == sel ? " >" : "  ", s_maps[top + i].name, have ? " *" : "");
        }
        printf("\x1b[24;0H A play  B/START quit  * converted\n");
        printf(" L/R page   X delete converted map");
        gfxFlushBuffers();
        for (;;) {
            if (!aptMainLoop()) return -1;
            gspWaitForVBlank();
            hidScanInput();
            u32 k = hidKeysDown() | (hidKeysDownRepeat() & (KEY_DUP | KEY_DDOWN));
            if (k & (KEY_START | KEY_B)) return -1;
            if (k & KEY_A) return sel;
            int old = sel;
            if (k & KEY_DUP) sel = (sel + s_nmaps - 1) % s_nmaps;
            if (k & KEY_DDOWN) sel = (sel + 1) % s_nmaps;
            if (k & KEY_L) sel = WH_MAX(0, sel - rows);
            if (k & KEY_R) sel = WH_MIN(s_nmaps - 1, sel + rows);
            if (k & KEY_X) {
                char cached[300];
                cache_path_for(s_maps[sel].name, cached, sizeof(cached));
                remove(cached);
                break;
            }
            if (sel != old) break;
        }
    }
}

static int map_index(const char *name)
{
    for (int i = 0; i < s_nmaps; i++)
        if (!strcasecmp(s_maps[i].name, name)) return i;
    return -1;
}

static void draw_status(const game *g, const char *map, float fps, bool paused)
{
    printf("\x1b[0;0H\x1b[2K %-26.26s %4.0f fps\n", map, fps);
    printf("\x1b[2K Portal device: %s\n", g->gun == 0 ? "none" : (g->gun == 1 ? "one portal" : "both portals"));
    printf("\x1b[3;0H\x1b[2K");
    printf("\x1b[4;0H\x1b[2K\x1b[5;0H\x1b[2K\x1b[6;0H\x1b[2K\x1b[7;0H\x1b[2K");
    if (g->message[0]) printf("\x1b[4;0H %.150s", g->message);
    printf("\x1b[10;0H");
    if (paused) {
        printf("\x1b[2K   PAUSED\n\x1b[2K\n\x1b[2K   START  resume\n\x1b[2K   SELECT restart this map\n"
               "\x1b[2K   X      back to the map list\n\x1b[2K   B      quit\n");
    } else {
        printf("\x1b[2K Circle pad  move\n\x1b[2K C-stick / D-pad / touch  look\n"
               "\x1b[2K L or ZL  primary portal\n\x1b[2K R or ZR  secondary portal\n"
               "\x1b[2K B jump   A use / carry   Y crouch\n\x1b[2K START pause\n");
    }
    gfxFlushBuffers();
}

typedef enum { RUN_QUIT, RUN_MENU, RUN_CHANGE, RUN_RESTART } run_result;

static run_result play(game *g, const char *map)
{
    bool paused = false;
    u64 last = osGetTime();
    float fps = 30, fps_acc = 0;
    int fps_n = 0;
    touchPosition prev_touch = { 0, 0 };
    bool touching = false;
    consoleClear();
    for (;;) {
        if (!aptMainLoop()) return RUN_QUIT;
        hidScanInput();
        u32 down = hidKeysDown(), held = hidKeysHeld();
        u64 now = osGetTime();
        float dt = (now - last) / 1000.0f;
        last = now;
        fps_acc += dt;
        if (++fps_n == 15) { fps = fps_acc > 0 ? 15 / fps_acc : 0; fps_acc = 0; fps_n = 0; }

        if (down & KEY_START) {
            paused = !paused;
            consoleClear();
        }
        if (paused) {
            if (down & KEY_SELECT) return RUN_RESTART;
            if (down & KEY_X) return RUN_MENU;
            if (down & KEY_B) return RUN_QUIT;
            draw_status(g, map, fps, true);
            render_frame(g);
            continue;
        }

        game_input in;
        memset(&in, 0, sizeof(in));
        circlePosition cp, cs;
        hidCircleRead(&cp);
        hidCstickRead(&cs);
        in.move_fwd = WH_CLAMP(cp.dy / 150.0f, -1.0f, 1.0f);
        in.move_side = WH_CLAMP(cp.dx / 150.0f, -1.0f, 1.0f);
        if (fabsf(in.move_fwd) < 0.12f) in.move_fwd = 0;
        if (fabsf(in.move_side) < 0.12f) in.move_side = 0;
        float yaw_rate = 0, pitch_rate = 0; /* -1..1 */
        if (abs(cs.dx) > 12) yaw_rate = -cs.dx / 146.0f;
        if (abs(cs.dy) > 12) pitch_rate = -cs.dy / 146.0f;
        if (held & KEY_DLEFT) yaw_rate = 1;
        if (held & KEY_DRIGHT) yaw_rate = -1;
        if (held & KEY_DUP) pitch_rate = -1;
        if (held & KEY_DDOWN) pitch_rate = 1;
        float inv = s_set.invert_y ? -1.0f : 1.0f;
        in.look_yaw = yaw_rate * 150.0f * s_set.look_speed * dt;
        in.look_pitch = pitch_rate * 110.0f * s_set.look_speed * dt * inv;
        if (held & KEY_TOUCH) {
            touchPosition tp;
            hidTouchRead(&tp);
            if (touching) {
                in.look_yaw -= (tp.px - prev_touch.px) * 0.35f * s_set.look_speed;
                in.look_pitch += (tp.py - prev_touch.py) * 0.35f * s_set.look_speed * inv;
            }
            prev_touch = tp;
            touching = true;
        } else {
            touching = false;
        }
        in.jump = (down & KEY_B) != 0;
        in.use = (down & KEY_A) != 0;
        in.crouch = (held & KEY_Y) != 0;
        in.fire1 = (down & (KEY_L | KEY_ZL)) != 0;
        in.fire2 = (down & (KEY_R | KEY_ZR)) != 0;

        game_update(g, &in, dt);
        if (g->next_map[0]) return RUN_CHANGE;
        if (g->want_restart) return RUN_RESTART;
        draw_status(g, map, fps, false);
        render_frame(g);
    }
}

int main(void)
{
    gfxInitDefault();
    osSetSpeedupEnable(true); /* New 3DS: 804 MHz + L2 cache */
    consoleInit(GFX_BOTTOM, &s_con);
    hidSetRepeatParameters(18, 4);
    wh_set_log(con_log);
    ensure_dirs();
    load_settings();
    if (!render_init()) {
        printf("Graphics init failed.\nPress START to exit.");
        while (aptMainLoop()) { hidScanInput(); if (hidKeysDown() & KEY_START) break; gspWaitForVBlank(); }
        gfxExit();
        return 0;
    }

    mount_game();
    s_nmaps = fs_list_maps(s_maps, MAX_MAPS);
    if (!s_nmaps) {
        show_setup_help();
        while (aptMainLoop()) {
            hidScanInput();
            if (hidKeysDown() & KEY_START) break;
            gspWaitForVBlank();
        }
        render_exit();
        gfxExit();
        return 0;
    }

    int sel = 0;
    char map[64];
    game_spawn sp;
    memset(&sp, 0, sizeof(sp));
    bool from_menu = true;
    world w;
    game g;
    memset(&w, 0, sizeof(w));
    memset(&g, 0, sizeof(g));
    for (;;) {
        if (from_menu) {
            sel = menu_select(sel);
            if (sel < 0) break;
            wh_strlcpy(map, s_maps[sel].name, sizeof(map));
            memset(&sp, 0, sizeof(sp));
            sp.fresh = true;
            sp.gun = 2; /* starting a map from the list gives the full device */
        }
        char err[256] = "";
        bool ok = open_map(map, &w, err, sizeof(err)) && render_load_world(&w, err, sizeof(err));
        if (!ok) {
            printf("\n\n  Could not load %s:\n  %s\n\n  Press A for the map list.", map, err);
            world_free(&w);
            while (aptMainLoop()) {
                hidScanInput();
                if (hidKeysDown() & (KEY_A | KEY_START)) break;
                gspWaitForVBlank();
            }
            from_menu = true;
            continue;
        }
        /* If the map has a portal device to pick up, start without one. */
        if (sp.fresh) {
            if (strstr(w.ents, "\"weapon_portalgun\"")) sp.gun = 0;
        }
        game_start(&g, &w, &sp);
        game_spawn restart_sp = sp;
        run_result r = play(&g, map);
        if (r == RUN_CHANGE) {
            memset(&sp, 0, sizeof(sp));
            sp.fresh = false;
            sp.gun = g.gun;
            if (g.next_landmark[0]) {
                for (int i = 0; i < g.nents; i++)
                    if (!strcasecmp(g.ents[i].cls, "info_landmark") && !strcasecmp(g.ents[i].name, g.next_landmark)) {
                        sp.has_landmark = true;
                        wh_strlcpy(sp.landmark, g.next_landmark, sizeof(sp.landmark));
                        sp.rel_pos = v3_sub(g.pl.origin, g.ents[i].origin);
                        sp.vel = g.pl.vel;
                        sp.angles = g.pl.angles;
                        break;
                    }
            }
            wh_strlcpy(map, g.next_map, sizeof(map));
            int idx = map_index(map);
            if (idx >= 0) sel = idx;
            from_menu = idx < 0;
            if (idx < 0) printf("\n  The map asked for '%s', which isn't in your game files.", map);
        } else if (r == RUN_RESTART) {
            sp = restart_sp;
            from_menu = false;
        } else {
            from_menu = true;
        }
        game_free(&g);
        render_unload_world();
        world_free(&w);
        if (r == RUN_QUIT) break;
    }
    fs_unmount_all();
    render_exit();
    gfxExit();
    return 0;
}
