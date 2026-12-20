/*
 * whmconv: convert maps from your own game files on a PC (faster than on the
 * 3DS). Copy the resulting .whm files to sdmc:/3ds/wormhole3ds/cache/.
 *
 *   whmconv <game folder> [<game folder> ...] --list
 *   whmconv <game folder> [...] --map <name> [--out file.whm] [--tex 128]
 *   whmconv <game folder> [...] --all --outdir <dir> [--tex 128]
 *
 * Pass the mod folder first (e.g. .../Portal/portal) and then any shared
 * folders it relies on (e.g. .../Portal/hl2), like the engine's search path.
 */
#include "../src/core/common.h"
#include "../src/core/fs.h"
#include "../src/core/whm.h"
#include <stdio.h>
#include <stdlib.h>

static void progress(int pm, const char *stage)
{
    fprintf(stderr, "\r  %-24s %3d%%", stage, pm / 10);
    if (pm >= 1000) fprintf(stderr, "\n");
}

int main(int argc, char **argv)
{
    const char *map = NULL, *out = NULL, *outdir = ".";
    bool list = false, all = false;
    wh_convert_opts opts = { 128 };
    int mounted = 0;
    for (int i = 1; i < argc; i++) {
        if (!strcmp(argv[i], "--list")) list = true;
        else if (!strcmp(argv[i], "--all")) all = true;
        else if (!strcmp(argv[i], "--map") && i + 1 < argc) map = argv[++i];
        else if (!strcmp(argv[i], "--out") && i + 1 < argc) out = argv[++i];
        else if (!strcmp(argv[i], "--outdir") && i + 1 < argc) outdir = argv[++i];
        else if (!strcmp(argv[i], "--tex") && i + 1 < argc) opts.max_tex_dim = atoi(argv[++i]);
        else {
            int n = fs_mount_game_folder(argv[i]);
            if (!n) { fprintf(stderr, "not a folder: %s\n", argv[i]); return 1; }
            mounted += n;
        }
    }
    if (!mounted || (!list && !map && !all)) {
        fprintf(stderr, "usage: whmconv <game folder>... (--list | --map NAME [--out F] | --all [--outdir D]) [--tex N]\n");
        return 1;
    }
    static fs_mapname maps[4096];
    int nm = fs_list_maps(maps, 4096);
    if (list) {
        for (int i = 0; i < nm; i++) printf("%s\n", maps[i].name);
        return 0;
    }
    int failures = 0;
    for (int i = 0; i < (all ? nm : 1); i++) {
        const char *name = all ? maps[i].name : map;
        char path[512], err[256];
        if (out && !all) snprintf(path, sizeof(path), "%s", out);
        else snprintf(path, sizeof(path), "%s/%s.whm", outdir, name);
        fprintf(stderr, "%s\n", name);
        if (!whm_convert(name, path, &opts, progress, err, sizeof(err))) {
            fprintf(stderr, "\n  failed: %s\n", err);
            failures++;
        }
    }
    fs_unmount_all();
    return failures ? 2 : 0;
}
