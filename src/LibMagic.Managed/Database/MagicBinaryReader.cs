// Managed counterpart of apprentice_map() in src/apprentice.c (FILE5_48).
// See docs/ARCHITECTURE.md section 4.2 for the LMDB v1 wire layout.
using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Database;

internal static class MagicBinaryReader
{
    private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    internal static MagicDatabase Read(Stream input, bool trustedEmbedded = false)
    {
        try
        {
            using var header = new BinaryReader(input, Encoding.UTF8, leaveOpen: true);
            if (header.ReadUInt32() != MagicBinaryFormat.Signature) { throw Invalid("bad signature"); }
            if (header.ReadUInt16() != MagicBinaryFormat.Version) { throw Invalid("unsupported format version"); }
            ushort flags = header.ReadUInt16();
            if (flags is not (0 or MagicBinaryFormat.Brotli)) { throw Invalid("unknown header flags"); }
            if (header.ReadInt32() != MagicBinaryFormat.UpstreamVersion) { throw Invalid("unsupported upstream version"); }
            int storedLength = header.ReadInt32();
            int bodyLength = header.ReadInt32();
            if ((uint)storedLength > MagicBinaryFormat.MaxBodyBytes || (uint)bodyLength > MagicBinaryFormat.MaxBodyBytes ||
                (flags == 0 && storedLength != bodyLength)) { throw Invalid("invalid payload lengths"); }

            Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
            input.ReadExactly(digest);
            if (input.CanSeek && input.Length - input.Position != storedLength) { throw Invalid("payload length mismatch"); }
            byte[] body = new byte[storedLength];
            input.ReadExactly(body);
            if (input.ReadByte() != -1) { throw Invalid("trailing data after payload"); }
            if (!trustedEmbedded && !digest.SequenceEqual(SHA256.HashData(body))) { throw Invalid("SHA-256 checksum mismatch"); }
            if (flags == MagicBinaryFormat.Brotli)
            {
                using var decoder = new BrotliDecoder();
                byte[] decoded = new byte[bodyLength];
                OperationStatus status = decoder.Decompress(body, decoded, out int consumed, out int written);
                if (status != OperationStatus.Done || consumed != body.Length || written != decoded.Length)
                {
                    throw Invalid("damaged Brotli payload or incorrect decoded length");
                }

                body = decoded;
            }

            return new BodyReader(body, trustedEmbedded).ReadDatabase();
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Truncated LMDB header or payload.", ex);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("Invalid UTF-8 in LMDB string table.", ex);
        }
    }

    private static InvalidDataException Invalid(string reason) => new("Invalid LMDB: " + reason + ".");

    private ref struct BodyReader(byte[] body, bool trustedEmbedded)
    {
        private readonly byte[] _body = body;
        private readonly bool _trustedEmbedded = trustedEmbedded;
        private ReadOnlySpan<byte> _remaining = body;

        internal MagicDatabase ReadDatabase()
        {
            if (_trustedEmbedded)
            {
                return ReadDatabaseLazy();
            }

            var strings = new string[ReadCount(sizeof(int))];
            for (int i = 0; i < strings.Length; i++) { strings[i] = Utf8.GetString(Take(ReadInt32())); }
            if (strings.Length == 0 || strings[0].Length != 0) { throw Invalid("missing empty string"); }

            var annotations = new (string Mime, string Ext, string Apple)[ReadCount(3 * sizeof(int))];
            for (int i = 0; i < annotations.Length; i++)
            {
                annotations[i] = (At(strings, ReadInt32()), At(strings, ReadInt32()), At(strings, ReadInt32()));
            }

            if (annotations.Length == 0 || annotations[0] != (string.Empty, string.Empty, string.Empty))
            {
                throw Invalid("missing empty annotation");
            }

            var rules = new MagicRule[ReadCount(MagicBinaryFormat.RulePrefixBytes)];
            int binaryCount = 0, textCount = 0, nameCount = 0;
            for (int i = 0; i < rules.Length; i++)
            {
                MagicRule rule = ReadRule(strings, annotations);
                rules[i] = rule;
                if (rule.ContinuationLevel == 0)
                {
                    if (rule.IsInPass(RuleFlags.BinTest)) { binaryCount++; }
                    if (rule.IsInPass(RuleFlags.TextTest)) { textCount++; }
                    if (rule.Type == MagicFileType.Name) { nameCount++; }
                }
            }

            CheckSiblingJumps(rules);
            var binary = ReadPass(rules, binaryCount, RuleFlags.BinTest);
            var text = ReadPass(rules, textCount, RuleFlags.TextTest);
            var names = new Dictionary<string, (int Start, int Count)>(nameCount, StringComparer.Ordinal);
            if (ReadCount(2 * sizeof(int)) != nameCount) { throw Invalid("name table length mismatch"); }
            int previous = -1;
            for (int i = 0; i < nameCount; i++)
            {
                var entry = ReadEntry(rules, ref previous);
                string name = At(strings, ReadInt32());
                if (rules[entry.Start].Type != MagicFileType.Name || rules[entry.Start].ReadValueCString() != name)
                {
                    throw Invalid("incorrect name table entry");
                }

                names.TryAdd(name, entry); // file_magicfind(): first matching definition wins
            }

            if (!_remaining.IsEmpty) { throw Invalid("trailing data in rule tables"); }
            return new MagicDatabase(rules, binary, text, names);
        }

        private MagicDatabase ReadDatabaseLazy()
        {
            int strCount = ReadCount(sizeof(int));
            var offsets = new int[strCount];
            var lengths = new int[strCount];
            for (int i = 0; i < strCount; i++)
            {
                int len = ReadInt32();
                int offset = _body.Length - _remaining.Length;
                Take(len);
                offsets[i] = offset;
                lengths[i] = len;
            }
            if (strCount == 0 || lengths[0] != 0) { throw Invalid("missing empty string"); }
            var stringTable = new LmdbStringTable(_body, offsets, lengths);

            int annCount = ReadCount(3 * sizeof(int));
            var annMime = new int[annCount];
            var annExt = new int[annCount];
            var annApple = new int[annCount];
            for (int i = 0; i < annCount; i++)
            {
                annMime[i] = ReadInt32();
                annExt[i] = ReadInt32();
                annApple[i] = ReadInt32();
            }
            if (annCount == 0 || annMime[0] != 0 || annExt[0] != 0 || annApple[0] != 0)
            {
                throw Invalid("missing empty annotation");
            }

            var rules = new MagicRule[ReadCount(MagicBinaryFormat.RulePrefixBytes)];
            int binaryCount = 0, textCount = 0, nameCount = 0;
            for (int i = 0; i < rules.Length; i++)
            {
                MagicRule rule = ReadRuleLazy(stringTable, annMime, annExt, annApple);
                rules[i] = rule;
                if (rule.ContinuationLevel == 0)
                {
                    if (rule.IsInPass(RuleFlags.BinTest)) { binaryCount++; }
                    if (rule.IsInPass(RuleFlags.TextTest)) { textCount++; }
                    if (rule.Type == MagicFileType.Name) { nameCount++; }
                }
            }

            var binary = ReadPass(rules, binaryCount, RuleFlags.BinTest);
            var text = ReadPass(rules, textCount, RuleFlags.TextTest);
            var names = new Dictionary<string, (int Start, int Count)>(nameCount, StringComparer.Ordinal);
            if (ReadCount(2 * sizeof(int)) != nameCount) { throw Invalid("name table length mismatch"); }
            int previous = -1;
            for (int i = 0; i < nameCount; i++)
            {
                var entry = ReadEntry(rules, ref previous);
                int nameId = ReadInt32();
                string name = stringTable.Get(nameId);
                names.TryAdd(name, entry);
            }

            if (!_remaining.IsEmpty) { throw Invalid("trailing data in rule tables"); }
            return new MagicDatabase(rules, binary, text, names);
        }

        private MagicRule ReadRuleLazy(LmdbStringTable strings, int[] annMime, int[] annExt, int[] annApple)
        {
            ReadOnlySpan<byte> r = Take(MagicBinaryFormat.RulePrefixBytes);
            int valLen = r[48];
            int valOffset = _body.Length - _remaining.Length;
            Take(valLen);
            int annId = BinaryPrimitives.ReadInt32LittleEndian(r[44..]);
            var rule = new MagicRule(new ExtractedValue(_body, valOffset, valLen))
            {
                Flags = (RuleFlags)BinaryPrimitives.ReadUInt16LittleEndian(r),
                ContinuationLevel = r[2], StrengthFactor = r[3], Relation = r[4], ValueLength = r[5],
                Type = (MagicFileType)r[6], IndirectType = (MagicFileType)r[7],
                IndirectOp = (MagicOperator)r[8], MaskOp = (MagicOperator)r[9],
                Condition = (RuleCondition)r[10], StrengthFactorOp = r[11],
                Offset = BinaryPrimitives.ReadInt32LittleEndian(r[12..]),
                IndirectOffset = BinaryPrimitives.ReadInt32LittleEndian(r[16..]),
                LineNumber = BinaryPrimitives.ReadUInt32LittleEndian(r[20..]),
                NextSiblingIndex = BinaryPrimitives.ReadInt32LittleEndian(r[24..]),
                NumericMask = BinaryPrimitives.ReadUInt64LittleEndian(r[28..]),
            };
            rule.SetLazyStrings(
                strings,
                BinaryPrimitives.ReadInt32LittleEndian(r[36..]),
                BinaryPrimitives.ReadInt32LittleEndian(r[40..]),
                annMime[annId],
                annExt[annId],
                annApple[annId]);
            return rule;
        }

        private MagicRule ReadRule(string[] strings, (string Mime, string Ext, string Apple)[] annotations)
        {
            ReadOnlySpan<byte> r = Take(MagicBinaryFormat.RulePrefixBytes);
            if (r[6] == 0 || r[6] >= (byte)MagicFileType.NamesSize || r[7] >= (byte)MagicFileType.NamesSize ||
                r[10] > (byte)RuleCondition.Else || r[48] > ExtractedValue.MaxBytes ||
                r[5] > ExtractedValue.MaxBytes)
            {
                throw Invalid("invalid rule type, condition or value length");
            }

            var annotation = At(annotations, BinaryPrimitives.ReadInt32LittleEndian(r[44..]));
            var rule = new MagicRule
            {
                Flags = (RuleFlags)BinaryPrimitives.ReadUInt16LittleEndian(r),
                ContinuationLevel = r[2], StrengthFactor = r[3], Relation = r[4], ValueLength = r[5],
                Type = (MagicFileType)r[6], IndirectType = (MagicFileType)r[7],
                IndirectOp = (MagicOperator)r[8], MaskOp = (MagicOperator)r[9],
                Condition = (RuleCondition)r[10], StrengthFactorOp = r[11],
                Offset = BinaryPrimitives.ReadInt32LittleEndian(r[12..]),
                IndirectOffset = BinaryPrimitives.ReadInt32LittleEndian(r[16..]),
                LineNumber = BinaryPrimitives.ReadUInt32LittleEndian(r[20..]),
                NextSiblingIndex = BinaryPrimitives.ReadInt32LittleEndian(r[24..]),
                NumericMask = BinaryPrimitives.ReadUInt64LittleEndian(r[28..]),
                Description = At(strings, BinaryPrimitives.ReadInt32LittleEndian(r[36..])),
                SourceFile = At(strings, BinaryPrimitives.ReadInt32LittleEndian(r[40..])),
                MimeType = annotation.Mime, Extensions = annotation.Ext, AppleType = annotation.Apple,
            };
            rule.Value.WriteBytes(Take(r[48]), 0);

            // Recreate the derived runtime cache before publishing the shared database.
            // The text parser skips getvalue() for the unconditional 'x' relation.
            if (rule.Type == MagicFileType.Regex && rule.Relation != (byte)'x')
            {
                bool ignoreCase = (rule.StringFlags & StringModifierFlags.StringIgnoreCase) != 0;
                if (!PosixRegex.TryCompile(rule.Value.ReadBytes(0, rule.ValueLength), ignoreCase, null, out var regex))
                {
                    throw Invalid("bad regex pattern");
                }

                rule.CompiledRegex = regex;
            }

            return rule;
        }

        private static void CheckSiblingJumps(MagicRule[] rules)
        {
            if (rules.Length != 0 && rules[0].ContinuationLevel != 0) { throw Invalid("missing entry root"); }
            // Walking backwards, every jump we follow has already been checked.
            for (int i = rules.Length - 1; i >= 0; i--)
            {
                int next = i + 1;
                while (next < rules.Length && rules[next].ContinuationLevel > rules[i].ContinuationLevel)
                {
                    next = EndOfSubtree(rules, next);
                }

                if (rules[i].NextSiblingIndex != (next == rules.Length ? -1 : next)) { throw Invalid("bad sibling jump"); }
            }
        }

        private (int Start, int Count)[] ReadPass(MagicRule[] rules, int expected, RuleFlags mode)
        {
            if (ReadCount(sizeof(int)) != expected) { throw Invalid("pass index length mismatch"); }
            var entries = new (int Start, int Count)[expected];
            int previous = -1;
            for (int i = 0; i < entries.Length; i++)
            {
                entries[i] = ReadEntry(rules, ref previous);
                if (!rules[entries[i].Start].IsInPass(mode)) { throw Invalid("wrong pass for entry"); }
            }

            return entries;
        }

        private (int Start, int Count) ReadEntry(MagicRule[] rules, ref int previous)
        {
            int start = ReadInt32();
            if (start <= previous || (uint)start >= (uint)rules.Length || rules[start].ContinuationLevel != 0)
            {
                throw Invalid("invalid or out-of-order entry reference");
            }

            previous = start;
            return (start, EndOfSubtree(rules, start) - start);
        }

        private static int EndOfSubtree(MagicRule[] rules, int index) =>
            rules[index].NextSiblingIndex == -1 ? rules.Length : rules[index].NextSiblingIndex;

        private static T At<T>(T[] table, int index) =>
            (uint)index < (uint)table.Length ? table[index] : throw Invalid("table reference out of range");

        private int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

        private int ReadCount(int minimumRowBytes)
        {
            int count = ReadInt32();
            if ((uint)count > MagicBinaryFormat.MaxRows || count > _remaining.Length / minimumRowBytes)
            {
                throw Invalid("table count out of range");
            }

            return count;
        }

        private ReadOnlySpan<byte> Take(int length)
        {
            if ((uint)length > (uint)_remaining.Length) { throw Invalid("truncated table or invalid field length"); }
            var slice = _remaining[..length];
            _remaining = _remaining[length..];
            return slice;
        }
    }
}
