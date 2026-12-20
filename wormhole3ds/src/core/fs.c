#include "fs.h"
#include <stdlib.h>
#include <stdio.h>
#include <dirent.h>
#include <sys/stat.h>
#include <ctype.h>

#define MAX_MOUNTS 32
#define MAX_ARCHIVES 128

enum { SRC_NONE, SRC_DIR, SRC_VPK, SRC_ZIP };

typedef struct {
    u32 h1, h2;          /* two hashes of the lowercase path */
    u16 archive;         /* 0x7fff = inside the _dir file */
    u16 preload_len;
    u32 offset, length;
    u32 preload_ofs;     /* offset of preload bytes inside the tree blob */
} vpk_entry;

typedef struct {
    u32 h1, h2;
    u32 offset, size;    /* absolute offset of file data inside the host file */
} zip_entry;

typedef struct {
    int kind;
    char path[256];      /* folder, or VPK base path without "_dir.vpk", or zip host file */
    /* VPK */
    vpk_entry *ents;
    u32 nents;
    u8 *tree;            /* tree blob (holds preload data) */
    u32 data_base;       /* offset of embedded data in the _dir file */
    FILE *arch[MAX_ARCHIVES];
    fs_mapname *maps;
    int nmaps;
    /* ZIP */
    zip_entry *zents;
    u32 nzents;
    FILE *zf;
} mount;

static mount g_mounts[MAX_MOUNTS];
static int g_order[MAX_MOUNTS]; /* search order: mount ids */
static int g_norder;

static u32 hash2(const char *s)
{
    u32 h = 5381;
    for (; *s; s++) {
        unsigned char c = (unsigned char)tolower((unsigned char)*s);
        if (c == '\\') c = '/';
        h = h * 33 + c;
    }
    return h;
}

static void norm_path(char *dst, const char *src, size_t n)
{
    wh_strlcpy(dst, src, n);
    wh_fix_slashes(dst);
    wh_strlower(dst);
    while (dst[0] == '/') memmove(dst, dst + 1, strlen(dst));
}

static int alloc_mount(bool front)
{
    for (int i = 0; i < MAX_MOUNTS; i++)
        if (g_mounts[i].kind == SRC_NONE) {
            memset(&g_mounts[i], 0, sizeof(mount));
            if (g_norder >= MAX_MOUNTS) return -1;
            if (front) {
                memmove(g_order + 1, g_order, sizeof(int) * g_norder);
                g_order[0] = i;
            } else {
                g_order[g_norder] = i;
            }
            g_norder++;
            return i;
        }
    return -1;
}

static int cmp_vpk(const void *a, const void *b)
{
    const vpk_entry *x = a, *y = b;
    if (x->h1 != y->h1) return x->h1 < y->h1 ? -1 : 1;
    if (x->h2 != y->h2) return x->h2 < y->h2 ? -1 : 1;
    return 0;
}

static int cmp_zip(const void *a, const void *b)
{
    const zip_entry *x = a, *y = b;
    if (x->h1 != y->h1) return x->h1 < y->h1 ? -1 : 1;
    if (x->h2 != y->h2) return x->h2 < y->h2 ? -1 : 1;
    return 0;
}

int fs_mount_dir(const char *path)
{
    struct stat st;
    if (stat(path, &st) != 0 || !S_ISDIR(st.st_mode)) return -1;
    int id = alloc_mount(false);
    if (id < 0) return -1;
    g_mounts[id].kind = SRC_DIR;
    wh_strlcpy(g_mounts[id].path, path, sizeof(g_mounts[id].path));
    return id;
}

static u32 rd32(const u8 *p) { return p[0] | (p[1] << 8) | (p[2] << 16) | ((u32)p[3] << 24); }
static u16 rd16(const u8 *p) { return (u16)(p[0] | (p[1] << 8)); }

int fs_mount_vpk(const char *dirpath)
{
    FILE *f = fopen(dirpath, "rb");
    if (!f) return -1;
    u8 hdr[28];
    if (fread(hdr, 1, 12, f) != 12 || rd32(hdr) != 0x55aa1234) { fclose(f); return -1; }
    u32 ver = rd32(hdr + 4), tree_size = rd32(hdr + 8);
    u32 hdr_size = 12;
    if (ver == 2) {
        if (fread(hdr + 12, 1, 16, f) != 16) { fclose(f); return -1; }
        hdr_size = 28;
    } else if (ver != 1) {
        fclose(f);
        return -1;
    }
    u8 *tree = malloc(tree_size + 1);
    if (!tree || fread(tree, 1, tree_size, f) != tree_size) { free(tree); fclose(f); return -1; }
    fclose(f);
    tree[tree_size] = 0;

    int id = alloc_mount(false);
    if (id < 0) { free(tree); return -1; }
    mount *m = &g_mounts[id];
    m->kind = SRC_VPK;
    m->tree = tree;
    m->data_base = hdr_size + tree_size;
    wh_strlcpy(m->path, dirpath, sizeof(m->path));
    size_t pl = strlen(m->path);
    if (pl > 8 && !strcmp(m->path + pl - 8, "_dir.vpk")) m->path[pl - 8] = 0;

    u32 cap = 1024;
    m->ents = malloc(sizeof(vpk_entry) * cap);
    int mapcap = 0;
    u32 p = 0;
    char full[512];
    while (p < tree_size) {
        const char *ext = (const char *)tree + p;
        p += (u32)strlen(ext) + 1;
        if (!ext[0]) break;
        while (p < tree_size) {
            const char *dir = (const char *)tree + p;
            p += (u32)strlen(dir) + 1;
            if (!dir[0]) break;
            while (p < tree_size) {
                const char *name = (const char *)tree + p;
                p += (u32)strlen(name) + 1;
                if (!name[0]) break;
                if (p + 18 > tree_size) goto done;
                const u8 *e = tree + p;
                vpk_entry ve;
                ve.preload_len = rd16(e + 4);
                ve.archive = rd16(e + 6);
                ve.offset = rd32(e + 8);
                ve.length = rd32(e + 12);
                ve.preload_ofs = p + 18;
                p += 18 + ve.preload_len;
                if (!strcmp(dir, " "))
                    snprintf(full, sizeof(full), "%s.%s", name, ext);
                else
                    snprintf(full, sizeof(full), "%s/%s.%s", dir, name, ext);
                char low[512];
                norm_path(low, full, sizeof(low));
                ve.h1 = wh_hash_str(low);
                ve.h2 = hash2(low);
                if (m->nents == cap) {
                    cap *= 2;
                    m->ents = realloc(m->ents, sizeof(vpk_entry) * cap);
                }
                m->ents[m->nents++] = ve;
                if (!strcmp(ext, "bsp") && (!strcmp(dir, "maps") || !strcmp(dir, "MAPS"))) {
                    if (m->nmaps == mapcap) {
                        mapcap = mapcap ? mapcap * 2 : 32;
                        m->maps = realloc(m->maps, sizeof(fs_mapname) * mapcap);
                    }
                    wh_strlcpy(m->maps[m->nmaps].name, name, 64);
                    wh_strlower(m->maps[m->nmaps].name);
                    m->nmaps++;
                }
            }
        }
    }
done:
    qsort(m->ents, m->nents, sizeof(vpk_entry), cmp_vpk);
    return id;
}

int fs_mount_zip(const char *file, u32 offset, u32 size, bool front)
{
    if (size < 22) return -1;
    FILE *f = fopen(file, "rb");
    if (!f) return -1;
    /* Find the end-of-central-directory record in the last 64 KiB. */
    u32 tail = size < 65557 ? size : 65557;
    u8 *buf = malloc(tail);
    if (!buf) { fclose(f); return -1; }
    fseek(f, (long)(offset + size - tail), SEEK_SET);
    if (fread(buf, 1, tail, f) != tail) { free(buf); fclose(f); return -1; }
    int eocd = -1;
    for (int i = (int)tail - 22; i >= 0; i--)
        if (rd32(buf + i) == 0x06054b50) { eocd = i; break; }
    if (eocd < 0) { free(buf); fclose(f); return -1; }
    u32 count = rd16(buf + eocd + 10);
    u32 cd_size = rd32(buf + eocd + 12);
    u32 cd_ofs = rd32(buf + eocd + 16);
    free(buf);
    if (cd_ofs + cd_size > size) { fclose(f); return -1; }
    u8 *cd = malloc(cd_size);
    fseek(f, (long)(offset + cd_ofs), SEEK_SET);
    if (!cd || fread(cd, 1, cd_size, f) != cd_size) { free(cd); fclose(f); return -1; }

    int id = alloc_mount(front);
    if (id < 0) { free(cd); fclose(f); return -1; }
    mount *m = &g_mounts[id];
    m->kind = SRC_ZIP;
    m->zf = f;
    wh_strlcpy(m->path, file, sizeof(m->path));
    m->zents = calloc(count ? count : 1, sizeof(zip_entry));
    u32 p = 0;
    for (u32 i = 0; i < count && p + 46 <= cd_size; i++) {
        if (rd32(cd + p) != 0x02014b50) break;
        u16 method = rd16(cd + p + 10);
        u32 csize = rd32(cd + p + 20);
        u16 nlen = rd16(cd + p + 28), xlen = rd16(cd + p + 30), clen = rd16(cd + p + 32);
        u32 lofs = rd32(cd + p + 42);
        char name[512];
        u32 n = nlen < 511 ? nlen : 511;
        memcpy(name, cd + p + 46, n);
        name[n] = 0;
        p += 46 + nlen + xlen + clen;
        if (method != 0) continue; /* only stored entries (what Source writes) */
        u8 lh[30];
        fseek(f, (long)(offset + lofs), SEEK_SET);
        if (fread(lh, 1, 30, f) != 30 || rd32(lh) != 0x04034b50) continue;
        zip_entry ze;
        char low[512];
        norm_path(low, name, sizeof(low));
        ze.h1 = wh_hash_str(low);
        ze.h2 = hash2(low);
        ze.offset = offset + lofs + 30 + rd16(lh + 26) + rd16(lh + 28);
        ze.size = csize;
        m->zents[m->nzents++] = ze;
    }
    free(cd);
    qsort(m->zents, m->nzents, sizeof(zip_entry), cmp_zip);
    return id;
}

void fs_unmount(int id)
{
    if (id < 0 || id >= MAX_MOUNTS || g_mounts[id].kind == SRC_NONE) return;
    mount *m = &g_mounts[id];
    for (int i = 0; i < MAX_ARCHIVES; i++)
        if (m->arch[i]) fclose(m->arch[i]);
    if (m->zf) fclose(m->zf);
    free(m->ents);
    free(m->tree);
    free(m->maps);
    free(m->zents);
    memset(m, 0, sizeof(*m));
    for (int i = 0; i < g_norder; i++)
        if (g_order[i] == id) {
            memmove(g_order + i, g_order + i + 1, sizeof(int) * (g_norder - i - 1));
            g_norder--;
            break;
        }
}

void fs_unmount_all(void)
{
    while (g_norder > 0) fs_unmount(g_order[0]);
}

static int cmp_name(const void *a, const void *b) { return strcmp(((const fs_mapname *)a)->name, ((const fs_mapname *)b)->name); }

int fs_mount_game_folder(const char *path)
{
    int n = 0;
    if (fs_mount_dir(path) >= 0) n++;
    else return 0;
    DIR *d = opendir(path);
    if (!d) return n;
    fs_mapname vpks[64];
    int nv = 0;
    struct dirent *e;
    while ((e = readdir(d)) && nv < 64) {
        size_t l = strlen(e->d_name);
        if (l > 8) {
            char low[256];
            wh_strlcpy(low, e->d_name, sizeof(low));
            wh_strlower(low);
            if (!strcmp(low + l - 8, "_dir.vpk")) wh_strlcpy(vpks[nv++].name, e->d_name, 64);
        }
    }
    closedir(d);
    qsort(vpks, nv, sizeof(fs_mapname), cmp_name);
    for (int i = 0; i < nv; i++) {
        char full[512];
        snprintf(full, sizeof(full), "%s/%s", path, vpks[i].name);
        if (fs_mount_vpk(full) >= 0) n++;
        else wh_log("Could not read archive %s", vpks[i].name);
    }
    return n;
}

/* Open a loose file, trying the path as given and lowercase. */
static FILE *open_loose(const char *root, const char *rel, char *full, size_t n)
{
    snprintf(full, n, "%s/%s", root, rel);
    return fopen(full, "rb");
}

static FILE *vpk_archive(mount *m, u16 idx)
{
    if (idx == 0x7fff) {
        if (!m->arch[MAX_ARCHIVES - 1]) {
            char full[300];
            snprintf(full, sizeof(full), "%s_dir.vpk", m->path);
            m->arch[MAX_ARCHIVES - 1] = fopen(full, "rb");
        }
        return m->arch[MAX_ARCHIVES - 1];
    }
    if (idx >= MAX_ARCHIVES - 1) return NULL;
    if (!m->arch[idx]) {
        char full[300];
        snprintf(full, sizeof(full), "%s_%03u.vpk", m->path, (unsigned)idx);
        m->arch[idx] = fopen(full, "rb");
    }
    return m->arch[idx];
}

bool fs_open(const char *path, wh_file *out)
{
    char low[512];
    norm_path(low, path, sizeof(low));
    u32 h1 = wh_hash_str(low), h2 = hash2(low);
    memset(out, 0, sizeof(*out));
    for (int oi = 0; oi < g_norder; oi++) {
        mount *m = &g_mounts[g_order[oi]];
        if (m->kind == SRC_DIR) {
            FILE *f = open_loose(m->path, low, out->host, sizeof(out->host));
            if (!f) f = open_loose(m->path, path, out->host, sizeof(out->host));
            if (f) {
                fseek(f, 0, SEEK_END);
                out->f = f;
                out->own_f = true;
                out->base = 0;
                out->size = (u32)ftell(f);
                return true;
            }
        } else if (m->kind == SRC_VPK) {
            vpk_entry key = { h1, h2, 0, 0, 0, 0, 0 };
            vpk_entry *e = bsearch(&key, m->ents, m->nents, sizeof(vpk_entry), cmp_vpk);
            if (e) {
                out->preload = m->tree + e->preload_ofs;
                out->preload_len = e->preload_len;
                out->size = e->preload_len + e->length;
                if (e->length) {
                    out->f = vpk_archive(m, e->archive);
                    if (!out->f) continue;
                    out->base = e->archive == 0x7fff ? m->data_base + e->offset : e->offset;
                    if (e->archive == 0x7fff)
                        snprintf(out->host, sizeof(out->host), "%s_dir.vpk", m->path);
                    else
                        snprintf(out->host, sizeof(out->host), "%s_%03u.vpk", m->path, (unsigned)e->archive);
                }
                return true;
            }
        } else if (m->kind == SRC_ZIP) {
            zip_entry key = { h1, h2, 0, 0 };
            zip_entry *e = bsearch(&key, m->zents, m->nzents, sizeof(zip_entry), cmp_zip);
            if (e) {
                out->f = m->zf;
                wh_strlcpy(out->host, m->path, sizeof(out->host));
                out->base = e->offset;
                out->size = e->size;
                return true;
            }
        }
    }
    return false;
}

bool fs_read(wh_file *f, u32 offset, u32 len, void *dst)
{
    if ((u64)offset + len > f->size) return false;
    u8 *d = dst;
    if (offset < f->preload_len) {
        u32 n = WH_MIN(len, f->preload_len - offset);
        memcpy(d, f->preload + offset, n);
        d += n;
        len -= n;
        offset += n;
    }
    if (!len) return true;
    if (!f->f) return false;
    if (fseek(f->f, (long)(f->base + offset - f->preload_len), SEEK_SET) != 0) return false;
    return fread(d, 1, len, f->f) == len;
}

void fs_close(wh_file *f)
{
    if (f->own_f && f->f) fclose(f->f);
    memset(f, 0, sizeof(*f));
}

bool fs_exists(const char *path)
{
    wh_file f;
    if (!fs_open(path, &f)) return false;
    fs_close(&f);
    return true;
}

void *fs_load(const char *path, u32 *size_out)
{
    wh_file f;
    if (!fs_open(path, &f)) return NULL;
    u8 *buf = malloc(f.size + 1);
    if (!buf || !fs_read(&f, 0, f.size, buf)) {
        free(buf);
        fs_close(&f);
        return NULL;
    }
    buf[f.size] = 0;
    if (size_out) *size_out = f.size;
    fs_close(&f);
    return buf;
}

int fs_list_maps(fs_mapname *out, int max)
{
    int n = 0;
    for (int oi = 0; oi < g_norder; oi++) {
        mount *m = &g_mounts[g_order[oi]];
        if (m->kind == SRC_VPK) {
            for (int i = 0; i < m->nmaps && n < max; i++) out[n++] = m->maps[i];
        } else if (m->kind == SRC_DIR) {
            char dp[300];
            snprintf(dp, sizeof(dp), "%s/maps", m->path);
            DIR *d = opendir(dp);
            if (!d) continue;
            struct dirent *e;
            while ((e = readdir(d)) && n < max) {
                char low[256];
                wh_strlcpy(low, e->d_name, sizeof(low));
                wh_strlower(low);
                size_t l = strlen(low);
                if (l > 4 && l < 64 && !strcmp(low + l - 4, ".bsp")) {
                    low[l - 4] = 0;
                    wh_strlcpy(out[n++].name, low, 64);
                }
            }
            closedir(d);
        }
    }
    qsort(out, n, sizeof(fs_mapname), cmp_name);
    int w = 0;
    for (int i = 0; i < n; i++)
        if (!w || strcmp(out[w - 1].name, out[i].name)) out[w++] = out[i];
    return w;
}
