using LibMagic.Managed.Internal;
using Entry = (int Start, int Count);

namespace LibMagic.Managed.Engine;

// Derived from the prepared pass order, never serialized. Merge Common with ForByte(b)
// by original Start. Each conditional entry occurs in at most two buckets, not 256 copies
// of every fallback rule. Construction and storage are linear in the number of roots.
internal sealed class RootDispatch
{
    private readonly Entry[] _entries; // common prefix, then 256 packed buckets
    private readonly int[] _offsets;

    private RootDispatch(Entry[] entries, int[] offsets) => (_entries, _offsets) = (entries, offsets);

    internal ReadOnlySpan<Entry> Common => _entries.AsSpan(0, _offsets[0]);

    internal ReadOnlySpan<Entry> ForByte(byte b) => _entries.AsSpan(_offsets[b], _offsets[b + 1] - _offsets[b]);

    // -1 means always evaluate. In particular: no relative/negative/indirect offsets,
    // truncating ranges, case/word/whitespace flags, negation or empty needles.
    private static int Key(MagicRule r) =>
        r.ContinuationLevel == 0 && r.Type == MagicFileType.String && r.Relation == (byte)'=' &&
        r.ValueLength != 0 && r.Offset == 0 && r.StringRange == 0 && r.StringFlags == 0 &&
        (r.Flags & ~(RuleFlags.BinTest | RuleFlags.TextTest)) == 0 ? r.Value.B : -1;

    internal static RootDispatch? Build(MagicRule[] rules, Entry[] pass)
    {
        Span<int> cursor = stackalloc int[256];
        cursor.Clear();
        int common = 0, previous = -1;
        foreach (var entry in pass)
        {
            int key = Key(rules[entry.Start]);
            if (key < 0 || previous < 0) { common++; }
            else
            {
                cursor[key]++;
                if (key != previous) { cursor[previous]++; }
            }
            previous = key;
        }
        if (common == pass.Length) { return null; } // nothing to coalesce, e.g. Magdir TEXTTEST

        var offsets = new int[257];
        offsets[0] = common;
        for (int i = 0; i < cursor.Length; i++)
        {
            offsets[i + 1] = checked(offsets[i] + cursor[i]);
            cursor[i] = offsets[i];
        }
        var entries = new Entry[offsets[^1]];
        int next = 0;
        previous = -1;
        foreach (var entry in pass)
        {
            int key = Key(rules[entry.Start]);
            if (key < 0 || previous < 0) { entries[next++] = entry; }
            else
            {
                // Keep first mismatching literal after a possible match as well as ALL
                // possible matches. Only *adjacent*, definitely failed roots are elided:
                // the first checks limits, resets Offset/EndOffset and copies the front
                // window to Value. Conversion zeroes Value's last byte. If a later
                // needle is too long to convert, its length is <= MaxBytes, so the
                // short copy already zero-padded that byte. Neither path touches
                // Search, continuation/print state or the trace on a mismatch.
                entries[cursor[key]++] = entry;
                if (key != previous) { entries[cursor[previous]++] = entry; }
            }
            previous = key;
        }
        return new RootDispatch(entries, offsets);
    }
}
