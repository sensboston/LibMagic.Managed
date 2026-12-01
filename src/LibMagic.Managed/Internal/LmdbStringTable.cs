using System.Text;

namespace LibMagic.Managed.Internal;

internal sealed class LmdbStringTable
{
    private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    private readonly byte[] _body;
    private readonly int[] _offsets;
    private readonly int[] _lengths;
    private readonly string?[] _cache;

    internal LmdbStringTable(byte[] body, int[] offsets, int[] lengths)
    {
        _body = body;
        _offsets = offsets;
        _lengths = lengths;
        _cache = new string?[offsets.Length];
        if (_cache.Length > 0)
        {
            _cache[0] = string.Empty;
        }
    }

    internal int Count => _offsets.Length;

    internal string Get(int index)
    {
        string? cached = Volatile.Read(ref _cache[index]);
        if (cached is not null)
        {
            return cached;
        }

        int len = _lengths[index];
        string decoded = len == 0 ? string.Empty : Utf8.GetString(_body, _offsets[index], len);
        return Interlocked.CompareExchange(ref _cache[index], decoded, null) ?? decoded;
    }
}
