/*
 * Game filesystem: layered search over loose folders, VPK archives and the
 * ZIP "pakfile" embedded in a BSP. Paths are game-relative ("materials/x.vmt"),
 * matched case-insensitively.
 */
#ifndef WH_FS_H
#define WH_FS_H

#include "common.h"
#include <stdio.h>

typedef struct {
    FILE *f;          /* file holding the data (not owned when from a VPK archive cache) */
    bool own_f;
    u32 base;         /* offset of the data inside f */
    u32 size;         /* total size of the logical file (preload + data) */
    const u8 *preload;/* VPK preload bytes (prefix of the file) */
    u32 preload_len;
    char host[300];   /* path of the file on disk that holds the data */
} wh_file;

int  fs_mount_dir(const char *path);              /* returns mount id or -1 */
int  fs_mount_vpk(const char *dir_vpk_path);      /* path to xxx_dir.vpk */
int  fs_mount_zip(const char *file, u32 offset, u32 size, bool front);
void fs_unmount(int id);
void fs_unmount_all(void);

/* Mount a game folder the way the Source engine does: its loose files and every
 * *_dir.vpk inside it. Returns the number of sources mounted. */
int  fs_mount_game_folder(const char *path);

bool fs_open(const char *path, wh_file *out);
bool fs_read(wh_file *f, u32 offset, u32 len, void *dst);
void fs_close(wh_file *f);
bool fs_exists(const char *path);
void *fs_load(const char *path, u32 *size_out); /* malloc'd, NUL-terminated */

/* Enumerate maps/<name>.bsp across all mounts (deduplicated, sorted). */
typedef struct { char name[64]; } fs_mapname;
int  fs_list_maps(fs_mapname *out, int max);

#endif
