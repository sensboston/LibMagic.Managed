// Upstream: src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of union VALUETYPE (src/file.h:204-221).

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace LibMagic.Managed.Internal;

/// <summary>
/// Managed representation of upstream <c>union VALUETYPE</c> (src/file.h:204-221).
/// The union is 128 bytes wide because of <c>char s[MAXstring]</c>; every member
/// overlaps starting at offset 0. This port keeps a single 128-byte little-endian
/// storage buffer and reinterprets it per accessor, matching the fixed little-endian
/// layout used by the rest of the port (upstream ran on mixed endianness and swapped
/// explicitly; the portable choice here is fixed little-endian).
///
/// <c>hs[2]</c>, <c>hl[4]</c> and <c>hq[8]</c> (fixed-endian byte arrays) are simply
/// the first 2, 4 and 8 bytes of the buffer and are exposed through
/// <see cref="ReadBytes(int, int)"/>/<see cref="WriteBytes"/> instead of separate members.
/// <c>us[MAXstring]</c> (unsigned view of <c>s</c>) shares the same storage as
/// <c>s[MAXstring]</c>. <c>guid[2]</c> is exposed as <see cref="GuidLow"/> and
/// <see cref="GuidHigh"/>. <c>f</c> and <c>d</c> overlap the integer members.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
    Justification = "Instantiated by unit tests and by the rule parser.")]
internal sealed class ExtractedValue
{
    /// <summary>Size of the storage, equal to <c>sizeof(union VALUETYPE)</c> (MAXstring, src/file.h:179,216).</summary>
    public const int MaxBytes = MagicLimits.MaxStringBytes;

    private readonly byte[] _storage;
    private readonly int _offset;
    private readonly int _length;
    private readonly bool _isSliced;
    private readonly ulong _slicedQ;
    private byte[]? _padded;

    public ExtractedValue()
    {
        _storage = new byte[MaxBytes];
        _offset = 0;
        _length = MaxBytes;
    }

    internal ExtractedValue(byte[] storage, int offset, int length)
    {
        _storage = storage;
        _offset = offset;
        _length = length;
        _isSliced = true;
        if (length >= 8)
        {
            _slicedQ = BinaryPrimitives.ReadUInt64LittleEndian(storage.AsSpan(offset));
        }
        else
        {
            ulong v = 0;
            for (int i = length - 1; i >= 0; i--)
            {
                v = (v << 8) | storage[offset + i];
            }
            _slicedQ = v;
        }
    }

    /// <summary>Zeroes all 128 bytes of the union.</summary>
    public void Clear() => Array.Clear(_storage, _offset, _length);

    /// <summary>Reads up to <paramref name="count"/> bytes starting at <paramref name="offset"/> (views <c>hs</c>, <c>hl</c>, <c>hq</c> and the raw <c>s</c>/<c>us</c> bytes).</summary>
    public ReadOnlySpan<byte> ReadBytes(int offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset + count > MaxBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Read exceeds union storage.");
        }

        if (offset + count <= _length)
        {
            return _storage.AsSpan(_offset + offset, count);
        }

        byte[] padded = Volatile.Read(ref _padded) ?? MaterializePadded();
        return padded.AsSpan(offset, count);
    }

    private byte[] MaterializePadded()
    {
        var padded = new byte[MaxBytes];
        if (_length > 0)
        {
            _storage.AsSpan(_offset, _length).CopyTo(padded);
        }

        return Interlocked.CompareExchange(ref _padded, padded, null) ?? padded;
    }

    /// <summary>Writes <paramref name="bytes"/> starting at <paramref name="offset"/> (used to store unescaped string patterns into <c>value.s</c>).</summary>
    public void WriteBytes(ReadOnlySpan<byte> bytes, int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (offset + bytes.Length > MaxBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes), "Write exceeds union storage.");
        }

        bytes.CopyTo(_storage.AsSpan(_offset + offset));
    }

    // Signed integer members (int8_t sb .. int64_t sq, src/file.h:206-209)
    public sbyte Sb { get => (sbyte)B; set => _storage[_offset] = (byte)value; }

    public short Sh { get => (short)H; set => BinaryPrimitives.WriteInt16LittleEndian(_storage.AsSpan(_offset), value); }

    public int Sl { get => (int)L; set => BinaryPrimitives.WriteInt32LittleEndian(_storage.AsSpan(_offset), value); }

    public long Sq { get => (long)Q; set => BinaryPrimitives.WriteInt64LittleEndian(_storage.AsSpan(_offset), value); }

    // Unsigned integer members (uint8_t b .. uint64_t q, src/file.h:210-213)
    public byte B { get => _isSliced ? (byte)_slicedQ : _storage[_offset]; set => _storage[_offset] = value; }

    public ushort H
    {
        get => _isSliced ? (ushort)_slicedQ : BinaryPrimitives.ReadUInt16LittleEndian(_storage.AsSpan(_offset));
        set => BinaryPrimitives.WriteUInt16LittleEndian(_storage.AsSpan(_offset), value);
    }

    public uint L
    {
        get => _isSliced ? (uint)_slicedQ : BinaryPrimitives.ReadUInt32LittleEndian(_storage.AsSpan(_offset));
        set => BinaryPrimitives.WriteUInt32LittleEndian(_storage.AsSpan(_offset), value);
    }

    public ulong Q
    {
        get => _isSliced ? _slicedQ : BinaryPrimitives.ReadUInt64LittleEndian(_storage.AsSpan(_offset));
        set => BinaryPrimitives.WriteUInt64LittleEndian(_storage.AsSpan(_offset), value);
    }

    // guid[2] (src/file.h:218)
    public ulong GuidLow { get => Q; set => Q = value; }

    public ulong GuidHigh
    {
        get
        {
            if (_length >= 16)
            {
                return BinaryPrimitives.ReadUInt64LittleEndian(_storage.AsSpan(_offset + 8));
            }

            if (_length <= 8)
            {
                return 0;
            }

            ulong v = 0;
            for (int i = _length - 1; i >= 8; i--)
            {
                v = (v << 8) | _storage[_offset + i];
            }

            return v;
        }
        set => BinaryPrimitives.WriteUInt64LittleEndian(_storage.AsSpan(_offset + 8), value);
    }

    // float f; double d; (src/file.h:219-220), overlapping the integer members
    public float F { get => BitConverter.Int32BitsToSingle((int)L); set => BinaryPrimitives.WriteSingleLittleEndian(_storage.AsSpan(_offset), value); }

    public double D { get => BitConverter.Int64BitsToDouble((long)Q); set => BinaryPrimitives.WriteDoubleLittleEndian(_storage.AsSpan(_offset), value); }
}
