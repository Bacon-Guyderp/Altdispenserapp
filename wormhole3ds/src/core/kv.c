#include "kv.h"
#include <stdlib.h>
#include <ctype.h>
#include <strings.h>

/* The arena is a header followed by node and string storage. The root node
 * returned to callers is the first node in the arena, so kv_free can find the
 * block by stepping back over the header. */
typedef struct {
    size_t cap, used;
} arena_hdr;

typedef struct {
    arena_hdr *a;
} arena;

static void *aalloc(arena *ar, size_t n)
{
    n = (n + 7) & ~(size_t)7;
    if (ar->a->used + n > ar->a->cap) return NULL;
    void *p = (u8 *)(ar->a + 1) + ar->a->used;
    ar->a->used += n;
    return p;
}

typedef struct {
    const char *s, *end;
} lexer;

/* Returns 1 for a string token, '{' / '}' for braces, 0 at end. */
static int next_tok(lexer *lx, const char **tok, size_t *tlen)
{
    for (;;) {
        while (lx->s < lx->end && isspace((unsigned char)*lx->s)) lx->s++;
        if (lx->s >= lx->end) return 0;
        if (lx->s + 1 < lx->end && lx->s[0] == '/' && lx->s[1] == '/') {
            while (lx->s < lx->end && *lx->s != '\n') lx->s++;
            continue;
        }
        break;
    }
    char c = *lx->s;
    if (c == '{' || c == '}') { lx->s++; return c; }
    if (c == '"') {
        const char *st = ++lx->s;
        while (lx->s < lx->end && *lx->s != '"') lx->s++;
        *tok = st;
        *tlen = (size_t)(lx->s - st);
        if (lx->s < lx->end) lx->s++;
        return 1;
    }
    const char *st = lx->s;
    while (lx->s < lx->end && !isspace((unsigned char)*lx->s) && *lx->s != '{' && *lx->s != '}' && *lx->s != '"')
        lx->s++;
    *tok = st;
    *tlen = (size_t)(lx->s - st);
    return 1;
}

static char *dupstr(arena *ar, const char *s, size_t n)
{
    char *d = aalloc(ar, n + 1);
    if (!d) return NULL;
    memcpy(d, s, n);
    d[n] = 0;
    return d;
}

/* Parses nodes until '}' or end. Returns first node. */
static kv_node *parse_list(arena *ar, lexer *lx, int depth)
{
    kv_node *first = NULL, *last = NULL;
    for (;;) {
        const char *tok = NULL;
        size_t tl = 0;
        int t = next_tok(lx, &tok, &tl);
        if (t == 0 || t == '}') break;
        kv_node *n = aalloc(ar, sizeof(kv_node));
        if (!n) break;
        memset(n, 0, sizeof(*n));
        if (t == '{') {
            n->key = dupstr(ar, "", 0);
            if (depth < 32) n->child = parse_list(ar, lx, depth + 1);
        } else {
            n->key = dupstr(ar, tok, tl);
            const char *vt = NULL;
            size_t vl = 0;
            const char *save = lx->s;
            int t2 = next_tok(lx, &vt, &vl);
            if (t2 == '{') {
                if (depth < 32) n->child = parse_list(ar, lx, depth + 1);
            } else if (t2 == 1) {
                n->value = dupstr(ar, vt, vl);
                /* Skip a conditional like [$WIN32] after a value. */
                const char *s2 = lx->s;
                while (s2 < lx->end && (*s2 == ' ' || *s2 == '\t')) s2++;
                if (s2 < lx->end && *s2 == '[') {
                    while (s2 < lx->end && *s2 != ']' && *s2 != '\n') s2++;
                    if (s2 < lx->end && *s2 == ']') lx->s = s2 + 1;
                }
            } else {
                lx->s = save;
                n->value = dupstr(ar, "", 0);
                if (t2 == '}') {
                    /* let the caller see the brace */
                }
            }
        }
        if (!n->key) break;
        if (last) last->next = n; else first = n;
        last = n;
    }
    return first;
}

kv_node *kv_parse(const char *text, size_t len)
{
    size_t cap = len * 3 + 4096 + sizeof(kv_node);
    arena_hdr *hdr = malloc(sizeof(arena_hdr) + cap);
    if (!hdr) return NULL;
    hdr->cap = cap;
    hdr->used = 0;
    arena ar = { hdr };
    /* Reserve the root slot first so its address identifies the arena. */
    kv_node *root = aalloc(&ar, sizeof(kv_node));
    memset(root, 0, sizeof(*root));
    root->key = dupstr(&ar, "", 0);
    lexer lx = { text, text + len };
    root->child = parse_list(&ar, &lx, 0);
    return root;
}

void kv_free(kv_node *root)
{
    if (!root) return;
    free((arena_hdr *)root - 1);
}

kv_node *kv_find(kv_node *first, const char *key)
{
    for (kv_node *n = first; n; n = n->next)
        if (!strcasecmp(n->key, key)) return n;
    return NULL;
}

const char *kv_get(kv_node *block, const char *key)
{
    if (!block) return NULL;
    kv_node *n = kv_find(block->child, key);
    return n ? n->value : NULL;
}

float kv_getf(kv_node *block, const char *key, float def)
{
    const char *v = kv_get(block, key);
    return v && *v ? (float)atof(v) : def;
}

int kv_geti(kv_node *block, const char *key, int def)
{
    const char *v = kv_get(block, key);
    return v && *v ? atoi(v) : def;
}
