/* Test-only instrumentation for FILE5_48 src/softmagic.c. Do not change struct
 * magic, sort keys, annotations, matching decisions, or the output buffer. */
typedef void (*oracle_callback)(unsigned, unsigned, int, unsigned, const char *,
    const char *, const char *, int, const char *);
static oracle_callback observe;
void oracle_set_observer(oracle_callback cb) { observe = cb; }

static void oracle_visit(oracle_callback cb, const struct magic *m, int flag,
    const char *result)
{
    if (cb == NULL) return;
    char apple[sizeof(m->apple) + 1] = {0};
    memcpy(apple, m->apple, sizeof(m->apple));
    cb(m->lineno, m->type, m->offset, m->cont_level, m->mimetype, apple,
        m->ext, flag, result);
}

/* Separate from end-to-end coverage: render every stored field, including
 * named trees and branches not reached by any particular input. */
int oracle_render_fields(struct magic_set *db, oracle_callback cb)
{
    struct magic_set *out = magic_open(0);
    if (out == NULL) return -1;
    const int flags[] = {MAGIC_MIME_TYPE, MAGIC_APPLE, MAGIC_EXTENSION};
    for (int s = 0; s < MAGIC_SETS; s++) {
        struct mlist *head = db->mlist[s];
        for (struct mlist *ml = head->next; ml != head; ml = ml->next) {
            for (size_t i = 0; i < ml->nmagic; i++) {
                struct magic *m = &ml->magic[i];
                const char *fields[] = {m->mimetype, m->apple, m->ext};
                for (size_t j = 0; j < 3; j++) {
                    if (!fields[j][0]) continue;
                    out->flags = flags[j];
                    if (file_reset(out, 0) == -1 || handle_annotation(out, m, 1) != 1)
                        goto fail;
                    const char *result = file_getbuffer(out);
                    if (result == NULL) goto fail;
                    oracle_visit(cb, m, flags[j], result);
                }
            }
        }
    }
    magic_close(out);
    return 0;
fail:
    magic_close(out);
    return -1;
}
