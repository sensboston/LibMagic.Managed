/* Generate the printf oracle TSV: Format \t Type \t Value \t EscapedExpected.
   Reads cases.txt (Format \t Type \t Value) on stdin, writes TSV on stdout.
   Expected strings come from real glibc printf = the oracle. */
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static char outbuf[65536];

static int render(char *buf, size_t size, const char *fmt, ...)
{
    va_list ap;
    va_start(ap, fmt);
    int n = vsnprintf(buf, size, fmt, ap);
    va_end(ap);
    return n;
}

static void unescape(char *dst, const char *src)
{
    char *d = dst;
    for (const char *s = src; *s; s++)
    {
        if (*s == '\\' && s[1])
        {
            switch (*++s)
            {
            case 'n': *d++ = '\n'; break;
            case 't': *d++ = '\t'; break;
            case 'r': *d++ = '\r'; break;
            case '\\': *d++ = '\\'; break;
            case '0': *d++ = '\0'; break;
            case 'x':
            {
                int v = 0;
                if (sscanf(s + 1, "%2x", &v) == 1) { *d++ = (char)v; s += 2; }
                break;
            }
            default: *d++ = *s; break;
            }
        }
        else
        {
            *d++ = *s;
        }
    }
    *d = '\0';
}

static void esc(FILE *out, const char *s)
{
    for (; *s; s++)
    {
        unsigned char c = (unsigned char)*s;
        switch (c)
        {
        case '\\': fputs("\\\\", out); break;
        case '\n': fputs("\\n", out); break;
        case '\t': fputs("\\t", out); break;
        case '\r': fputs("\\r", out); break;
        case '\0': fputs("\\0", out); break;
        default:
            if (c < 0x20 || c == 0x7F || c >= 0x80) fprintf(out, "\\x%02x", c);
            else fputc(c, out);
            break;
        }
    }
}

static int parse_len_mod(const char *fmt, char **spec_out)
{
    const char *p = strchr(fmt, '%');
    if (!p) return -1;
    p++;
    while (*p && strchr("#0+ -", *p)) p++;
    while (*p && *p >= '0' && *p <= '9') p++;
    if (*p == '.') { p++; while (*p && *p >= '0' && *p <= '9') p++; }
    int len = 0;
    if (p[0] == 'h' && p[1] == 'h') { len = 1; p += 2; }
    else if (*p == 'h') { len = 2; p++; }
    else if (*p == 'l' && p[1] == 'l') { len = 4; p += 2; }
    else if (*p == 'l') { len = 3; p++; }
    else if (*p == 'L' || *p == 'q') { len = 4; p++; }
    *spec_out = (char *)p;
    return len;
}

int main(void)
{
    char line[2048], fmt[512], typ[32], val[1024];
    while (fgets(line, sizeof line, stdin))
    {
        size_t n = strlen(line);
        while (n && (line[n-1] == '\n' || line[n-1] == '\r')) line[--n] = '\0';
        char *tab1 = strchr(line, '\t');
        char *tab2 = tab1 ? strchr(tab1 + 1, '\t') : NULL;
        if (!tab1 || !tab2) continue;
        *tab1 = '\0'; *tab2 = '\0';
        strcpy(fmt, line);
        strcpy(typ, tab1 + 1);
        strcpy(val, tab2 + 1);

        char unval[1024];
        unescape(unval, val);

        char *spec;
        int len = parse_len_mod(fmt, &spec);
        if (len < 0) continue;

        long long sv = 0;
        unsigned long long uv = 0;
        double dv = 0;
        const char *sv_str = NULL;
        int is_null = 0;
        int is_signed = strcmp(typ, "i8") == 0 || strcmp(typ, "i16") == 0 ||
            strcmp(typ, "i32") == 0 || strcmp(typ, "i64") == 0 || strcmp(typ, "chr") == 0;

        if (strcmp(typ, "f64") == 0) dv = strtod(unval, NULL);
        else if (strcmp(typ, "str") == 0) { if (strcmp(unval, "<NULL>") == 0) is_null = 1; else sv_str = unval; }
        else if (is_signed) sv = strtoll(unval, NULL, 0);
        else uv = strtoull(unval, NULL, 0);

        switch (len)
        {
        case 1:  if (is_signed) sv = (signed char)(int)sv; else uv = (unsigned char)uv; break;
        case 2:  if (is_signed) sv = (short)sv; else uv = (unsigned short)uv; break;
        case 3:  if (is_signed) sv = (long)sv; else uv = (unsigned long)uv; break;
        case 4:  break;
        default: if (is_signed) sv = (int)sv; else uv = (unsigned int)uv; break;
        }

        int printed;
        char spec_char = *spec;
        if (spec_char == 's')
            printed = render(outbuf, sizeof outbuf, fmt, is_null ? (char *)NULL : sv_str);
        else if (spec_char == 'c')
            printed = render(outbuf, sizeof outbuf, fmt, (int)(is_signed ? sv : uv));
        else if (spec_char == 'd' || spec_char == 'i')
        {
            if (len == 4) printed = render(outbuf, sizeof outbuf, fmt, sv);
            else if (len == 3) printed = render(outbuf, sizeof outbuf, fmt, (long)sv);
            else printed = render(outbuf, sizeof outbuf, fmt, (int)sv);
        }
        else if (spec_char == 'u' || spec_char == 'o' || spec_char == 'x' || spec_char == 'X')
        {
            if (len == 4) printed = render(outbuf, sizeof outbuf, fmt, uv);
            else if (len == 3) printed = render(outbuf, sizeof outbuf, fmt, (unsigned long)uv);
            else printed = render(outbuf, sizeof outbuf, fmt, (unsigned int)uv);
        }
        else
            printed = render(outbuf, sizeof outbuf, fmt, dv);

        if (printed < 0) continue;

        esc(stdout, fmt); fputc('\t', stdout);
        esc(stdout, typ); fputc('\t', stdout);
        esc(stdout, val); fputc('\t', stdout);
        esc(stdout, outbuf); fputc('\n', stdout);
    }
    return 0;
}
