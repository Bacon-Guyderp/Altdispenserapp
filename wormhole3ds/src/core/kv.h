/*
 * KeyValues text parser (Valve's text format used by VMT materials and the
 * BSP entity lump). Keys may repeat; order is preserved.
 */
#ifndef WH_KV_H
#define WH_KV_H

#include "common.h"

typedef struct kv_node {
    char *key;              /* never NULL ("" for anonymous blocks) */
    char *value;            /* NULL for blocks */
    struct kv_node *child;  /* first child for blocks */
    struct kv_node *next;
} kv_node;

/* Parse text into a list of top-level nodes. Everything is allocated in one
 * arena freed by kv_free(). Returns NULL on empty input. */
kv_node *kv_parse(const char *text, size_t len);
void kv_free(kv_node *root);

kv_node *kv_find(kv_node *first, const char *key);        /* case-insensitive */
const char *kv_get(kv_node *block, const char *key);      /* value of a child */
float kv_getf(kv_node *block, const char *key, float def);
int kv_geti(kv_node *block, const char *key, int def);

#endif
