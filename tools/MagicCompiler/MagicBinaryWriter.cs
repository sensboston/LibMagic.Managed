// Managed counterpart of apprentice_compile() in src/apprentice.c (FILE5_48).
// The input has already gone through PrepareEntries: never reorder continuation trees here.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Database;

internal static class MagicBinaryWriter
{
    internal static void Write(MagicTextParser parser, Stream output, bool compress = true)
    {
        if (parser.Rules.Count > MagicBinaryFormat.MaxRows)
        {
            throw new InvalidDataException("Too many rules for LMDB v1.");
        }

        var strings = new Pool<string>();
        var annotations = new Pool<(int Mime, int Ext, int Apple)>();
        strings.Intern(string.Empty);
        annotations.Intern((0, 0, 0));
        using var records = new MemoryStream();
        using (var writer = new BinaryWriter(records, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(parser.Rules.Count);
            foreach (MagicRule rule in parser.Rules)
            {
                WriteRule(writer, rule, strings, annotations);
            }

            WritePass(writer, parser, RuleFlags.BinTest);
            WritePass(writer, parser, RuleFlags.TextTest);
            var names = parser.Entries.Where(e => parser.Rules[e.Start].Type == MagicFileType.Name).ToArray();
            writer.Write(names.Length);
            foreach (var entry in names)
            {
                writer.Write(entry.Start);
                writer.Write(strings.Intern(parser.Rules[entry.Start].ReadValueCString()));
            }
        }

        using var stored = new MemoryStream();
        int bodyLength;
        using (var brotli = compress ? new BrotliStream(stored, CompressionLevel.SmallestSize, leaveOpen: true) : null)
        {
            using var tables = new MemoryStream();
            using (var writer = new BinaryWriter(tables, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(strings.Items.Count);
                foreach (string value in strings.Items)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(value);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                }

                writer.Write(annotations.Items.Count);
                foreach (var (mime, ext, apple) in annotations.Items)
                {
                    writer.Write(mime);
                    writer.Write(ext);
                    writer.Write(apple);
                }
            }

            if (tables.Length + records.Length > MagicBinaryFormat.MaxBodyBytes)
            {
                throw new InvalidDataException("The LMDB body is too large.");
            }

            bodyLength = (int)(tables.Length + records.Length);
            Stream payloadStream = (Stream?)brotli ?? stored;
            tables.WriteTo(payloadStream);
            records.WriteTo(payloadStream);
        }

        if (stored.Length > MagicBinaryFormat.MaxBodyBytes)
        {
            throw new InvalidDataException("The stored LMDB body is too large.");
        }

        using var header = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        header.Write(MagicBinaryFormat.Signature);
        header.Write(MagicBinaryFormat.Version);
        header.Write(compress ? MagicBinaryFormat.Brotli : (ushort)0);
        header.Write(MagicBinaryFormat.UpstreamVersion);
        header.Write((int)stored.Length);
        header.Write(bodyLength);
        ReadOnlySpan<byte> payload = stored.GetBuffer().AsSpan(0, (int)stored.Length);
        header.Write(SHA256.HashData(payload));
        header.Write(payload);
    }

    private static void WriteRule(BinaryWriter writer, MagicRule rule, Pool<string> strings,
        Pool<(int Mime, int Ext, int Apple)> annotations)
    {
        writer.Write((ushort)rule.Flags);
        writer.Write(rule.ContinuationLevel);
        writer.Write(rule.StrengthFactor);
        writer.Write(rule.Relation);
        writer.Write(rule.ValueLength);
        writer.Write((byte)rule.Type);
        writer.Write((byte)rule.IndirectType);
        writer.Write((byte)rule.IndirectOp);
        writer.Write((byte)rule.MaskOp);
        writer.Write((byte)rule.Condition);
        writer.Write(rule.StrengthFactorOp);
        writer.Write(rule.Offset);
        writer.Write(rule.IndirectOffset);
        writer.Write(rule.LineNumber);
        writer.Write(rule.NextSiblingIndex);
        writer.Write(rule.NumericMask); // also contains StringRange and StringFlags
        writer.Write(strings.Intern(rule.Description));
        writer.Write(strings.Intern(rule.SourceFile));
        writer.Write(annotations.Intern((strings.Intern(rule.MimeType), strings.Intern(rule.Extensions),
            strings.Intern(rule.AppleType))));

        // ValueLength alone is not the storage size (numeric values, GUID, pstring).
        // Preserve all bits of the union and elide only the zero tail.
        ReadOnlySpan<byte> value = rule.Value.ReadBytes(0, ExtractedValue.MaxBytes).TrimEnd((byte)0);
        writer.Write((byte)value.Length);
        writer.Write(value);
    }

    private static void WritePass(BinaryWriter writer, MagicTextParser parser, RuleFlags pass)
    {
        var entries = parser.Entries.Where(e => parser.Rules[e.Start].IsInPass(pass)).ToArray();
        writer.Write(entries.Length);
        foreach (var entry in entries) { writer.Write(entry.Start); }
    }

    private sealed class Pool<T> where T : notnull
    {
        private readonly Dictionary<T, int> _ids = [];
        internal List<T> Items { get; } = [];

        internal int Intern(T value)
        {
            if (_ids.TryGetValue(value, out int id)) { return id; }
            id = Items.Count;
            if (id == MagicBinaryFormat.MaxRows) { throw new InvalidDataException("Too many LMDB table rows."); }
            _ids.Add(value, id);
            Items.Add(value);
            return id;
        }
    }
}
