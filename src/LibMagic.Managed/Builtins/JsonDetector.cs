// Upstream: src/is_json.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_is_json(), json_parse(), json_parse_object(), json_parse_array(),
// json_parse_string(), json_parse_number(), json_parse_const(), and json_skip_space().

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins;

/// <summary>
/// Port of upstream <c>src/is_json.c</c>: parses RFC 7159/8259 JSON objects/arrays and
/// newline-delimited JSON (<c>application/x-ndjson</c>) matching upstream grammar quirks
/// and <c>lvl &gt; 500</c> nesting guard.
/// </summary>
internal static class JsonDetector
{
    private const int JsonArray = 0;
    private const int JsonConstant = 1;
    private const int JsonNumber = 2;
    private const int JsonObject = 3;
    private const int JsonString = 4;
    private const int JsonArrayN = 5;
    private const int JsonMax = 6;

    /// <summary>
    /// Port of <c>file_is_json()</c> (<c>src/is_json.c:405-445</c>).
    /// Returns <c>1</c> if JSON or NDJSON matched, or <c>0</c> otherwise.
    /// </summary>
    public static int Detect(ReadOnlySpan<byte> input, SoftMagicEngine.MatchState state)
    {
        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        Span<int> stats = stackalloc int[JsonMax];
        int pos = 0;
        int jt = JsonParse(input, ref pos, stats, level: 0);
        if (jt == 0)
        {
            return 0;
        }

        string mimeType = jt == 1 ? "application/json" : "application/x-ndjson";
        state.Metadata.MimeType ??= mimeType;

        MagicFlags mime = state.Flags & MagicFlags.Mime;
        if (mime == MagicFlags.MimeEncoding)
        {
            return 1;
        }

        if (mime != 0)
        {
            state.Output.Append(mimeType);
            return 1;
        }

        state.Output.Append(jt == 1 ? "JSON text data" : "New Line Delimited JSON text data");
        return 1;
    }

    private static int JsonParse(ReadOnlySpan<byte> buf, ref int pos, Span<int> stats, int level)
    {
        int uc = JsonSkipSpace(buf, pos);
        int ouc = uc;
        if (uc == buf.Length)
        {
            pos = uc;
            return CheckTopLevel(buf, uc, ouc, rv: false, stats, level);
        }

        // Upstream guards recursion via `if (lvl > 500) return 0;` (src/is_json.c:340).
        // Note: both JsonParse and container parsers pass `level + 1`, so max array/object
        // nesting depth is 251 (empty innermost) / 250 (with inner value).
        if (level > 500)
        {
            return 0;
        }

        bool rv;
        int kind;
        byte first = buf[uc++];
        switch (first)
        {
            case (byte)'"':
                rv = JsonParseString(buf, ref uc);
                kind = JsonString;
                break;
            case (byte)'[':
                rv = JsonParseArray(buf, ref uc, stats, level + 1);
                kind = JsonArray;
                break;
            case (byte)'{':
                rv = JsonParseObject(buf, ref uc, stats, level + 1);
                kind = JsonObject;
                break;
            case (byte)'t':
                rv = JsonParseConst(buf, ref uc, "rue"u8);
                kind = JsonConstant;
                break;
            case (byte)'f':
                rv = JsonParseConst(buf, ref uc, "alse"u8);
                kind = JsonConstant;
                break;
            case (byte)'n':
                rv = JsonParseConst(buf, ref uc, "ull"u8);
                kind = JsonConstant;
                break;
            default:
                uc--;
                rv = JsonParseNumber(buf, ref uc);
                kind = JsonNumber;
                break;
        }

        if (rv)
        {
            stats[kind]++;
        }

        uc = JsonSkipSpace(buf, uc);
        pos = uc;

        if (level == 0)
        {
            return CheckTopLevel(buf, uc, ouc, rv, stats, level);
        }

        return rv ? 1 : 0;
    }

    private static int CheckTopLevel(
        ReadOnlySpan<byte> buf,
        int uc,
        int ouc,
        bool rv,
        Span<int> stats,
        int level)
    {
        if (level != 0 || !rv)
        {
            return 0;
        }

        if (uc == buf.Length)
        {
            return (stats[JsonArrayN] != 0 || stats[JsonObject] != 0) ? 1 : 0;
        }

        int nextPos = uc;
        if (buf[ouc] == buf[uc] && JsonParse(buf, ref nextPos, stats, level: 1) != 0)
        {
            return (stats[JsonArrayN] != 0 || stats[JsonObject] != 0) ? 2 : 0;
        }

        return 0;
    }

    private static bool JsonParseObject(ReadOnlySpan<byte> buf, ref int pos, Span<int> stats, int level)
    {
        int uc = pos;
        while (uc < buf.Length)
        {
            uc = JsonSkipSpace(buf, uc);
            if (uc == buf.Length)
            {
                break;
            }

            if (buf[uc] == (byte)'}')
            {
                pos = uc + 1;
                return true;
            }

            if (buf[uc++] != (byte)'"')
            {
                break;
            }

            if (!JsonParseString(buf, ref uc))
            {
                break;
            }

            uc = JsonSkipSpace(buf, uc);
            if (uc == buf.Length)
            {
                break;
            }

            if (buf[uc++] != (byte)':')
            {
                break;
            }

            if (JsonParse(buf, ref uc, stats, level + 1) == 0)
            {
                break;
            }

            if (uc == buf.Length)
            {
                break;
            }

            switch (buf[uc++])
            {
                case (byte)',':
                    continue;
                case (byte)'}':
                    pos = uc;
                    return true;
                default:
                    pos = uc - 1;
                    return false;
            }
        }

        pos = uc;
        return false;
    }

    private static bool JsonParseArray(ReadOnlySpan<byte> buf, ref int pos, Span<int> stats, int level)
    {
        int uc = pos;
        while (uc < buf.Length)
        {
            uc = JsonSkipSpace(buf, uc);
            if (uc == buf.Length)
            {
                break;
            }

            if (buf[uc] == (byte)']')
            {
                stats[JsonArrayN]++;
                pos = uc + 1;
                return true;
            }

            if (JsonParse(buf, ref uc, stats, level + 1) == 0)
            {
                break;
            }

            if (uc == buf.Length)
            {
                break;
            }

            switch (buf[uc])
            {
                case (byte)',':
                    uc++;
                    continue;
                case (byte)']':
                    stats[JsonArrayN]++;
                    pos = uc + 1;
                    return true;
                default:
                    pos = uc;
                    return false;
            }
        }

        pos = uc;
        return false;
    }

    private static bool JsonParseString(ReadOnlySpan<byte> buf, ref int pos)
    {
        int uc = pos;
        while (uc < buf.Length)
        {
            switch (buf[uc++])
            {
                case 0:
                    pos = uc;
                    return false;
                case (byte)'\\':
                    if (uc == buf.Length)
                    {
                        pos = uc;
                        return false;
                    }

                    switch (buf[uc++])
                    {
                        case 0:
                            pos = uc;
                            return false;
                        case (byte)'"':
                        case (byte)'\\':
                        case (byte)'/':
                        case (byte)'b':
                        case (byte)'f':
                        case (byte)'n':
                        case (byte)'r':
                        case (byte)'t':
                            continue;
                        case (byte)'u':
                            if (buf.Length - uc < 4)
                            {
                                pos = buf.Length;
                                return false;
                            }

                            for (int i = 0; i < 4; i++)
                            {
                                if (!JsonIsHexDigit(buf[uc++]))
                                {
                                    pos = uc;
                                    return false;
                                }
                            }

                            continue;
                        default:
                            pos = uc;
                            return false;
                    }
                case (byte)'"':
                    pos = uc;
                    return true;
                default:
                    continue;
            }
        }

        pos = uc;
        return false;
    }

    private static bool JsonParseNumber(ReadOnlySpan<byte> buf, ref int pos)
    {
        int uc = pos;
        bool got = false;
        if (uc == buf.Length)
        {
            return false;
        }

        if (buf[uc] == (byte)'-')
        {
            uc++;
        }

        for (; uc < buf.Length; uc++)
        {
            if (!JsonIsDigit(buf[uc]))
            {
                break;
            }

            got = true;
        }

        if (uc == buf.Length)
        {
            pos = uc;
            return got;
        }

        if (buf[uc] == (byte)'.')
        {
            uc++;
        }

        for (; uc < buf.Length; uc++)
        {
            if (!JsonIsDigit(buf[uc]))
            {
                break;
            }

            got = true;
        }

        if (uc == buf.Length)
        {
            pos = uc;
            return got;
        }

        if (got && (buf[uc] == (byte)'e' || buf[uc] == (byte)'E'))
        {
            uc++;
            got = false;
            if (uc == buf.Length)
            {
                pos = uc;
                return false;
            }

            if (buf[uc] == (byte)'+' || buf[uc] == (byte)'-')
            {
                uc++;
            }

            for (; uc < buf.Length; uc++)
            {
                if (!JsonIsDigit(buf[uc]))
                {
                    break;
                }

                got = true;
            }
        }

        pos = uc;
        return got;
    }

    private static bool JsonParseConst(ReadOnlySpan<byte> buf, ref int pos, ReadOnlySpan<byte> rest)
    {
        int uc = pos;
        int end = uc + rest.Length;
        pos = end > buf.Length ? buf.Length : end;
        for (int i = 0; i < rest.Length && uc < buf.Length; i++, uc++)
        {
            if (buf[uc] != rest[i])
            {
                return false;
            }
        }

        return true;
    }

    private static int JsonSkipSpace(ReadOnlySpan<byte> buf, int pos)
    {
        while (pos < buf.Length && buf[pos] is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t')
        {
            pos++;
        }

        return pos;
    }

    private static bool JsonIsDigit(byte uc) => uc is >= (byte)'0' and <= (byte)'9';

    private static bool JsonIsHexDigit(byte uc) =>
        JsonIsDigit(uc) || uc is (>= (byte)'a' and <= (byte)'f') or (>= (byte)'A' and <= (byte)'F');
}
