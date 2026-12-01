/* Linux benchmark worker. Only this driver is ours; link upstream libmagic unchanged. */
#define _POSIX_C_SOURCE 200809L
#include <inttypes.h>
#include <locale.h>
#include <magic.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

struct sample {
    char *path;
    unsigned char *bytes;
    size_t len;
    uint64_t ns;
    int ok;
};

static void die(const char *message) {
    fprintf(stderr, "native worker: %s\n", message);
    exit(1);
}

static uint64_t now(void) {
    struct timespec t;
    if (clock_gettime(CLOCK_MONOTONIC, &t)) die("clock_gettime");
    return (uint64_t)t.tv_sec * 1000000000 + t.tv_nsec;
}

static void print_value(const char *s) {
    if (!s) die("no diagnostic from libmagic");
    for (; *s; ++s) printf("%02x", (unsigned char)*s);
    putchar('\n');
}

int main(int argc, char **argv) {
    if (argc != 2 || magic_version() != 548) die("expected FILE5_48 and a path list");
    setlocale(LC_ALL, "C");
    tzset();
    magic_t ms = magic_open(MAGIC_NONE);
    if (!ms || magic_load(ms, "Magdir")) die("cannot load pinned Magdir");
    size_t cap = 0;
    if (magic_getparam(ms, MAGIC_PARAM_BYTES_MAX, &cap) || cap != 7 * 1024 * 1024) die("wrong byte limit");
    FILE *list = fopen(argv[1], "r");
    if (!list) die("cannot open path list");
    char *line = NULL;
    size_t space = 0, count = 0;
    struct sample *items = NULL;
    while (getline(&line, &space, list) >= 0) {
        line[strcspn(line, "\n")] = 0;
        items = realloc(items, (count + 1) * sizeof(*items));
        if (!items) die("out of memory");
        struct sample *s = &items[count++];
        FILE *file = fopen(line, "rb");
        if (!file || fseek(file, 0, SEEK_END)) die("cannot open input");
        long n = ftell(file);
        if (n < 0 || fseek(file, 0, SEEK_SET)) die("cannot measure input");
        s->len = (size_t)n < cap ? (size_t)n : cap;
        s->path = strdup(line);
        s->bytes = malloc(s->len ? s->len : 1);
        if (!s->path || !s->bytes || fread(s->bytes, 1, s->len, file) != s->len) die("cannot preload input");
        fclose(file);
    }
    if (ferror(list) || !count) die("invalid path list");
    fclose(list);
    puts("ready\t1000000000\tFILE5_48");
    fflush(stdout);
    while (getline(&line, &space, stdin) >= 0) {
        int path, mime, reverse, verify;
        if (sscanf(line, "%d %d %d %d", &path, &mime, &reverse, &verify) != 4) die("invalid request");
        if (magic_setflags(ms, mime ? MAGIC_MIME_TYPE : MAGIC_NONE)) die("magic_setflags");
        uint64_t start = now();
        for (size_t j = 0; j < count; ++j) {
            struct sample *s = &items[reverse ? count - 1 - j : j];
            uint64_t t = now();
            const char *result = path ? magic_file(ms, s->path) : magic_buffer(ms, s->bytes, s->len);
            s->ns = now() - t;
            s->ok = result != NULL;
            if (verify) { /* Untimed verification pass, result pointer is valid until the next call. */
                printf("%s\t", result ? "ok" : "error");
                print_value(result ? result : magic_error(ms));
            }
        }
        uint64_t total = now() - start;
        if (!verify) {
            printf("time\t%" PRIu64 "\t-\n", total);
            for (size_t i = 0; i < count; ++i) printf("%" PRIu64 "\t%d\n", items[i].ns, items[i].ok);
        }
        puts("end");
        fflush(stdout);
    }
    for (size_t i = 0; i < count; ++i) { free(items[i].path); free(items[i].bytes); }
    free(items);
    free(line);
    magic_close(ms);
    return ferror(stdin) != 0;
}
