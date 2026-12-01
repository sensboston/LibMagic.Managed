// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Exact field values for a selection of Magdir files
// (bgcode, rpm, apple, uf2, keyman, pcjr, rtf, android, windows, compress), plus m4 and
// fortran, which pin down !:strength and the "/range" + "/l" string modifiers.
//
// Every expected number below was read from the upstream parser's own output: the
// FILE5_48 tree was compiled with a patched load_1() that prints each struct magic in
// file order, and the resulting 25,013-line dump was compared field by field against
// this port (zero differences). "L<n>" in the comments is that dump's line number,
// which is the line in the Magdir file at tag FILE5_48.
//
// Note on the two "and" spellings, which the expectations below depend on:
//   "0 byte&0x80 =0x80" - no space before '&', so get_op() sees the mask operator:
//                        mask_op=OPAND, num_mask=0x80 (src/apprentice.c:2331-2358).
//   ">8 lelong &0x0001" - a space before '&', so get_op() looks at the space, the mask
//                        clause is skipped and '&' becomes the *relation* instead.
// Both are exercised below; they differ in exactly that way upstream too.

using System.Text;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class MagicTextParserMagdirTests
{
    /// <summary>
    /// The description of a rule that has none. Upstream appends "\0" and the file name
    /// so apprentice_sort() can tell such rules apart (strlcpy(m->desc + 1, file, ...),
    /// src/apprentice.c:2439-2442); the C dump and this port both stop at the NUL.
    /// </summary>
    private static string NoDescription(string file) => "\0" + file;

    [Fact]
    public void BgcodeParsesSignatureAndContinuations()
    {
        // Magdir/bgcode:5-9
        // 0    string   GCDE  Binary G-code
        // !:ext bgcode,bgc
        // >4   ulelong  x     Version %u
        // >>8  uleshort 0     \b, no checksum
        // >>8  uleshort 1     \b, CRC32 checksum
        MagicTextParser parser = MagdirFiles.Parse("bgcode");

        Assert.Equal(4, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(5u, level0.LineNumber);
        Assert.Equal(0, level0.ContinuationLevel);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal((byte)'=', level0.Relation);
        Assert.Equal(0, level0.Offset);
        Assert.Equal(4, level0.ValueLength);
        Assert.Equal(0x45444347UL, level0.Value.Q);
        Assert.Equal("GCDE", Encoding.Latin1.GetString(level0.Value.ReadBytes(0, 4)));
        Assert.Equal("Binary G-code", level0.Description);
        Assert.Equal("bgcode,bgc", level0.Extensions);
        Assert.Equal(string.Empty, level0.MimeType);

        // The SUS "u" spelling resolves to the very same FILE types as the keywords.
        MagicRule version = parser.Rules[1];
        Assert.Equal(7u, version.LineNumber);
        Assert.Equal(1, version.ContinuationLevel);
        Assert.Equal(MagicFileType.LeLong, version.Type);
        Assert.Equal((byte)'x', version.Relation);
        Assert.Equal(4, version.Offset);
        Assert.Equal("Version %u", version.Description);

        MagicRule noChecksum = parser.Rules[2];
        Assert.Equal(8u, noChecksum.LineNumber);
        Assert.Equal(2, noChecksum.ContinuationLevel);
        Assert.Equal(MagicFileType.LeShort, noChecksum.Type);
        Assert.Equal((byte)'=', noChecksum.Relation);
        Assert.Equal(8, noChecksum.Offset);
        Assert.Equal(0UL, noChecksum.Value.Q);
        Assert.Equal(", no checksum", noChecksum.Description);

        MagicRule crc32 = parser.Rules[3];
        Assert.Equal(9u, crc32.LineNumber);
        Assert.Equal(2, crc32.ContinuationLevel);
        Assert.Equal(MagicFileType.LeShort, crc32.Type);
        Assert.Equal(8, crc32.Offset);
        Assert.Equal(1UL, crc32.Value.Q);
        Assert.Equal(", CRC32 checksum", crc32.Description);
    }

    [Fact]
    public void M4ParsesSearchRangeRegexAndStrengthFactor()
    {
        // Magdir/m4:5-9. Two entries of two rules each, then "!:strength + 15".
        MagicTextParser parser = MagdirFiles.Parse("m4");

        Assert.Equal(4, parser.Rules.Count);

        // 0 search/8192 dnl
        MagicRule search = parser.Rules[0];
        Assert.Equal(5u, search.LineNumber);
        Assert.Equal(MagicFileType.Search, search.Type);
        Assert.Equal(8192u, search.StringRange);
        Assert.Equal(3, search.ValueLength);
        Assert.Equal(0x6C6E64UL, search.Value.Q); // "dnl"
        Assert.Equal(0x2000UL, search.NumericMask); // num_mask aliases str_range|str_flags
        Assert.Equal(NoDescription("m4"), search.Description);

        // >0 regex \^dnl\  M4 macro processor script text
        MagicRule regex = parser.Rules[1];
        Assert.Equal(6u, regex.LineNumber);
        Assert.Equal(1, regex.ContinuationLevel);
        Assert.Equal(MagicFileType.Regex, regex.Type);
        Assert.Equal(0u, regex.StringRange);
        Assert.Equal(5, regex.ValueLength);
        Assert.Equal("M4 macro processor script text", regex.Description);
        Assert.Equal("text/x-m4", regex.MimeType);

        // Second entry, "0 search/8192 AC_DEFUN".
        MagicRule search2 = parser.Rules[2];
        Assert.Equal(8u, search2.LineNumber);
        Assert.Equal(0, search2.ContinuationLevel);
        Assert.Equal(MagicFileType.Search, search2.Type);
        Assert.Equal(8192u, search2.StringRange);
        Assert.Equal(8, search2.ValueLength);
        Assert.Equal(0x4E554645445F4341UL, search2.Value.Q);

        // "!:strength + 15" lands on the level 0 rule of the *current* entry, i.e. the
        // first rule (parse_strength() uses me->mp[0], src/apprentice.c:2478), not on the
        // last rule where "!:mime" went.
        Assert.Equal(MagicChars.FactorOpPlus, search2.StrengthFactorOp);
        Assert.Equal(15, search2.StrengthFactor);
        Assert.Equal(MagicChars.FactorOpNone, parser.Rules[3].StrengthFactorOp);
        Assert.Equal(0, parser.Rules[3].StrengthFactor);

        // "!:mime text/x-m4" belongs to the last rule of the entry.
        Assert.Equal("text/x-m4", parser.Rules[3].MimeType);
        Assert.Equal(13, parser.Rules[3].ValueLength);

        // The first entry carries neither a factor op nor the strength value.
        Assert.Equal(MagicChars.FactorOpNone, search.StrengthFactorOp);
        Assert.Equal(0, search.StrengthFactor);
    }

    [Fact]
    public void FortranParsesRegexRangeLineCountAndStrength()
    {
        // Magdir/fortran:6-9
        // 0   regex/100l  !\^[^Cc\ \t].*$
        // >0  regex/100l  \^[Cc][\ \t]  FORTRAN program text
        // !:mime text/x-fortran
        // !:strength - 5
        MagicTextParser parser = MagdirFiles.Parse("fortran");

        Assert.Equal(2, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(6u, level0.LineNumber);
        Assert.Equal(MagicFileType.Regex, level0.Type);
        Assert.Equal(100u, level0.StringRange);   // "100" from "/100l"
        Assert.Equal((byte)'!', level0.Relation);
        Assert.Equal(NoDescription("fortran"), level0.Description);
        Assert.Equal(11, level0.ValueLength);

        // "l" sets REGEX_LINE_COUNT (BIT(11)), which upstream shares with PSTRING_4_LE.
        Assert.Equal(StringModifierFlags.RegexLineCount, level0.StringFlags);

        // num_mask aliases the str_range/str_flags word pair; the dump folds them into
        // the single 64-bit value 0x80000000064 (str_flags << 32 | str_range).
        Assert.Equal(0x80000000064UL, level0.NumericMask);

        MagicRule continuation = parser.Rules[1];
        Assert.Equal(7u, continuation.LineNumber);
        Assert.Equal(1, continuation.ContinuationLevel);
        Assert.Equal(MagicFileType.Regex, continuation.Type);
        Assert.Equal(100u, continuation.StringRange);
        Assert.Equal((byte)'=', continuation.Relation);
        Assert.Equal("FORTRAN program text", continuation.Description);
        Assert.Equal("text/x-fortran", continuation.MimeType);

        // "!:strength - 5" applies to the level 0 rule (mp[0]).
        Assert.Equal(MagicChars.FactorOpMinus, level0.StrengthFactorOp);
        Assert.Equal(5, level0.StrengthFactor);
        Assert.Equal(MagicChars.FactorOpNone, continuation.StrengthFactorOp);
    }

    [Fact]
    public void Uf2ParsesSearchRangeMasksAndBackspaceDescriptions()
    {
        // Magdir/uf2:10-17 (and the related flag rules further down).
        MagicTextParser parser = MagdirFiles.Parse("uf2");

        Assert.Equal(80, parser.Rules.Count);

        // 0 string UF2\n  UF2 firmware image
        MagicRule level0 = parser.Rules[0];
        Assert.Equal(10u, level0.LineNumber);
        Assert.Equal(0, level0.ContinuationLevel);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal(4, level0.ValueLength);
        Assert.Equal(0x0A324655UL, level0.Value.Q);
        Assert.Equal("UF2 firmware image", level0.Description);
        Assert.Equal("uf2", level0.Extensions);

        // ">8 lelong &0x0001  \b, not main flash": the space before '&' keeps it a
        // *relation*, so no mask and the value is 0x0001.
        MagicRule notMainFlash = parser.Rules[1];
        Assert.Equal(15u, notMainFlash.LineNumber);
        Assert.Equal(1, notMainFlash.ContinuationLevel);
        Assert.Equal(MagicFileType.LeLong, notMainFlash.Type);
        Assert.Equal(8, notMainFlash.Offset);
        Assert.Equal((byte)'&', notMainFlash.Relation);
        Assert.Equal(MagicOperator.OpAnd, notMainFlash.MaskOp);
        Assert.Equal(0UL, notMainFlash.NumericMask);
        Assert.Equal(0x0001UL, notMainFlash.Value.Q);
        Assert.Equal(", not main flash", notMainFlash.Description);

        Assert.Equal(0x1000UL, parser.Rules[2].Value.Q);
        Assert.Equal(", file container", parser.Rules[2].Description);
        Assert.Equal(0x2000UL, parser.Rules[3].Value.Q);
        Assert.Equal(", family", parser.Rules[3].Description);

        // ">8 lelong&0x2000 0  \b, file size": no space, so this one *is* a mask.
        MagicRule fileSize = parser.Rules.Single(r => r.LineNumber == 101);
        Assert.Equal((byte)'=', fileSize.Relation);
        Assert.Equal(MagicOperator.OpAnd, fileSize.MaskOp);
        Assert.Equal(0x2000UL, fileSize.NumericMask);
        Assert.Equal(0UL, fileSize.Value.Q);
        Assert.Equal(", file size", fileSize.Description);

        // >8 lelong &0x4000  \b, MD5 checksum present
        MagicRule md5 = parser.Rules.Single(r => r.LineNumber == 103);
        Assert.Equal((byte)'&', md5.Relation);
        Assert.Equal(0x4000UL, md5.Value.Q);
        Assert.Equal(", MD5 checksum present", md5.Description);

        // >8 lelong &0x8000  \b, extension tags present
        MagicRule tags = parser.Rules.Single(r => r.LineNumber == 104);
        Assert.Equal((byte)'&', tags.Relation);
        Assert.Equal(0x8000UL, tags.Value.Q);
        Assert.Equal(", extension tags present", tags.Description);

        // >>28 lelong x  %#08x
        MagicRule digest = parser.Rules.Single(r => r.LineNumber == 102);
        Assert.Equal(2, digest.ContinuationLevel);
        Assert.Equal(28, digest.Offset);
        Assert.Equal((byte)'x', digest.Relation);
        Assert.Equal("%#08x", digest.Description);
    }

    [Fact]
    public void KeymanParsesBinaryStringAndMaskOperator()
    {
        // Magdir/keyman:10-14
        // 0    string/b  KXTS  Keyman Compiled Keyboard File
        // !:ext kmx
        // !:mime application/vnd.keyman.kmx
        // >4   lelong    x     version 0x%x
        // >>48 lelong    &32   KMX+ Data
        MagicTextParser parser = MagdirFiles.Parse("keyman");

        Assert.Equal(3, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(10u, level0.LineNumber);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal(StringModifierFlags.StringBinTest, level0.StringFlags);
        Assert.Equal(4, level0.ValueLength);
        Assert.Equal(0x5354584BUL, level0.Value.Q); // "KXTS"
        Assert.Equal("Keyman Compiled Keyboard File", level0.Description);
        Assert.Equal("application/vnd.keyman.kmx", level0.MimeType);
        Assert.Equal("kmx", level0.Extensions);

        // Directives that precede further continuation lines still attach to the last
        // rule parsed so far (parse_extra(), src/apprentice.c:2543).
        Assert.Equal(13u, parser.Rules[1].LineNumber);
        Assert.Equal(MagicFileType.LeLong, parser.Rules[1].Type);
        Assert.Equal((byte)'x', parser.Rules[1].Relation);
        Assert.Equal(4, parser.Rules[1].Offset);
        Assert.Equal(string.Empty, parser.Rules[1].MimeType);

        // "lelong &32 KMX+ Data" (space before '&') is the *relation* form.
        MagicRule masked = parser.Rules[2];
        Assert.Equal(14u, masked.LineNumber);
        Assert.Equal(2, masked.ContinuationLevel);
        Assert.Equal(MagicFileType.LeLong, masked.Type);
        Assert.Equal((byte)'&', masked.Relation);
        Assert.Equal(MagicOperator.OpAnd, masked.MaskOp);
        Assert.Equal(0UL, masked.NumericMask);
        Assert.Equal(48, masked.Offset);
        Assert.Equal(0x20UL, masked.Value.Q);
        Assert.Equal("KMX+ Data", masked.Description);
    }

    [Fact]
    public void PcjrParsesBigEndianShortsAndOffsets()
    {
        // Magdir/pcjr:6-8
        // 0      string  PCjr
        // >0x80  beshort 0x55aa  PCjr Cartridge image
        // >0x200 beshort 0x55aa  PCjr Cartridge image
        MagicTextParser parser = MagdirFiles.Parse("pcjr");

        Assert.Equal(3, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(6u, level0.LineNumber);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal(4, level0.ValueLength);
        Assert.Equal(0x726A4350UL, level0.Value.Q); // "PCjr" little-endian
        Assert.Equal(NoDescription("pcjr"), level0.Description);

        MagicRule first = parser.Rules[1];
        Assert.Equal(7u, first.LineNumber);
        Assert.Equal(MagicFileType.BeShort, first.Type);
        Assert.Equal(0x80, first.Offset);
        Assert.Equal(0x55AAUL, first.Value.Q);
        Assert.Equal("PCjr Cartridge image", first.Description);

        MagicRule second = parser.Rules[2];
        Assert.Equal(8u, second.LineNumber);
        Assert.Equal(MagicFileType.BeShort, second.Type);
        Assert.Equal(0x200, second.Offset);
        Assert.Equal(0x55AAUL, second.Value.Q);
        Assert.Equal("PCjr Cartridge image", second.Description);
    }

    [Fact]
    public void RtfParsesNotEqualRelationsAndUseType()
    {
        // Magdir/rtf:11-19
        // 0   string {\rtf
        // >5  ubyte  !0xAB
        // >>5 ubyte  !0x5C   Rich Text Format data
        // !:mime text/rtf  /  !:apple ????RTF  /  !:ext rtf
        // >>>0 use rtf-info
        MagicTextParser parser = MagdirFiles.Parse("rtf");

        Assert.Equal(34, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(11u, level0.LineNumber);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal(5, level0.ValueLength);
        Assert.Equal(0x6674725C7BUL, level0.Value.Q); // "{\rtf"
        Assert.Equal(NoDescription("rtf"), level0.Description);

        MagicRule notAb = parser.Rules[1];
        Assert.Equal(13u, notAb.LineNumber);
        Assert.Equal(1, notAb.ContinuationLevel);
        Assert.Equal(5, notAb.Offset);
        Assert.Equal(MagicFileType.Byte, notAb.Type); // "ubyte" -> UNSIGNED + FILE_BYTE
        Assert.Equal((byte)'!', notAb.Relation);
        Assert.Equal(0xABUL, notAb.Value.Q);
        Assert.Equal(NoDescription("rtf"), notAb.Description);

        MagicRule notBackslash = parser.Rules[2];
        Assert.Equal(15u, notBackslash.LineNumber);
        Assert.Equal(2, notBackslash.ContinuationLevel);
        Assert.Equal((byte)'!', notBackslash.Relation);
        Assert.Equal(0x5CUL, notBackslash.Value.Q);
        Assert.Equal("Rich Text Format data", notBackslash.Description);
        Assert.Equal("text/rtf", notBackslash.MimeType);
        Assert.Equal("????RTF", notBackslash.AppleType);
        Assert.Equal("rtf", notBackslash.Extensions);

        // >>>0 use rtf-info
        MagicRule use = parser.Rules[3];
        Assert.Equal(19u, use.LineNumber);
        Assert.Equal(3, use.ContinuationLevel);
        Assert.Equal(MagicFileType.Use, use.Type);
        Assert.Equal((byte)'=', use.Relation);
        Assert.Equal(0, use.Offset);
        Assert.Equal(8, use.ValueLength); // strlen("rtf-info")
        Assert.Equal(0x6F666E692D667472UL, use.Value.Q);

        // The three directives above went to the ">>5 ubyte" rule (parse_extra).
        Assert.Equal(string.Empty, parser.Rules[0].MimeType);
        Assert.Equal(string.Empty, parser.Rules[1].MimeType);
        Assert.Equal("text/rtf", parser.Rules[2].MimeType);
    }

    [Fact]
    public void AndroidParsesRegexAndStringRelations()
    {
        // Magdir/android:11-14
        // 0  string dex\n
        // >0 regex  dex\n[0-9]{2}  Dalvik dex file
        // >>4 string >000           version %s
        MagicTextParser parser = MagdirFiles.Parse("android");

        Assert.Equal(117, parser.Rules.Count);

        Assert.Equal(11u, parser.Rules[0].LineNumber);
        Assert.Equal(MagicFileType.String, parser.Rules[0].Type);
        Assert.Equal(0x0A786564UL, parser.Rules[0].Value.Q); // "dex\n"

        MagicRule regex = parser.Rules[1];
        Assert.Equal(12u, regex.LineNumber);
        Assert.Equal(1, regex.ContinuationLevel);
        Assert.Equal(MagicFileType.Regex, regex.Type);
        Assert.Equal((byte)'=', regex.Relation);
        Assert.Equal(12, regex.ValueLength);
        Assert.Equal("Dalvik dex file", regex.Description);

        // The stored pattern is the getstr()-unescaped text, so "\n" is already a raw
        // newline byte by the time it reaches the engine.
        Assert.Equal("dex\n[0-9]{2}", Encoding.Latin1.GetString(regex.Value.ReadBytes(0, 12)));

        MagicRule version = parser.Rules[2];
        Assert.Equal(13u, version.LineNumber);
        Assert.Equal(2, version.ContinuationLevel);
        Assert.Equal(MagicFileType.String, version.Type);
        Assert.Equal((byte)'>', version.Relation);
        Assert.Equal(4, version.Offset);
        Assert.Equal(3, version.ValueLength);
        Assert.Equal("version %s", version.Description);
    }

    [Fact]
    public void AppleParsesSearchTextTestAndStringEscapes()
    {
        // Magdir/apple:6-8
        // 0 search/1/t FiLeStArTfIlEsTaRt binscii (apple ][) text
        // 0 string     \x0aGL            Binary II (apple ][) data
        // 0 string     \x76\xff          Squeezed (apple ][) data
        MagicTextParser parser = MagdirFiles.Parse("apple");

        Assert.Equal(429, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(6u, level0.LineNumber);
        Assert.Equal(MagicFileType.Search, level0.Type);
        Assert.Equal(1u, level0.StringRange);                                   // "/1"
        Assert.Equal(StringModifierFlags.StringTextTest, level0.StringFlags);   // "/t"
        Assert.Equal(0x2000000001UL, level0.NumericMask); // str_flags<<32 | str_range
        Assert.Equal(18, level0.ValueLength);
        Assert.Equal("binscii (apple ][) text", level0.Description);

        // "\x0aGL" -> 0x0a 0x47 0x4c
        MagicRule binary2 = parser.Rules[1];
        Assert.Equal(7u, binary2.LineNumber);
        Assert.Equal(MagicFileType.String, binary2.Type);
        Assert.Equal(3, binary2.ValueLength);
        Assert.Equal(0x4C470AUL, binary2.Value.Q);
        Assert.Equal("Binary II (apple ][) data", binary2.Description);

        // "\x76\xff" -> 0x76 0xff
        MagicRule squeezed = parser.Rules[2];
        Assert.Equal(8u, squeezed.LineNumber);
        Assert.Equal(2, squeezed.ValueLength);
        Assert.Equal(0xFF76UL, squeezed.Value.Q);
        Assert.Equal("Squeezed (apple ][) data", squeezed.Description);
    }

    [Fact]
    public void CompressParsesMaskOperatorsAndDirectives()
    {
        // Magdir/compress:12-17
        // 0  string   \037\235  compress'd data
        // !:mime application/x-compress  /  !:apple LZIVZIVU  /  !:ext Z
        // >2 byte&0x80 >0   block compressed
        // >2 byte&0x1f x    %d bits
        MagicTextParser parser = MagdirFiles.Parse("compress");

        Assert.Equal(223, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(12u, level0.LineNumber);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal(2, level0.ValueLength);
        Assert.Equal(0x9D1FUL, level0.Value.Q); // bytes 0x1f 0x9d, leading byte lowest
        Assert.Equal("compress'd data", level0.Description);
        Assert.Equal("application/x-compress", level0.MimeType);
        Assert.Equal("LZIVZIVU", level0.AppleType);
        Assert.Equal("Z", level0.Extensions);

        // "byte&0x80 >0": no space, so '&' is mask_op with num_mask 0x80. The mask is
        // sign-extended through the rule type, so the *whole* alias word pair becomes
        // 0xFFFFFFFFFFFFFF80 (str_range = 0xFFFFFF80, str_flags = 0xFFFFFFFF) -
        // exactly the 18446744073709551488 / 4294967168 / 4294967295 triple upstream
        // prints. The following '>' is the relation.
        MagicRule block = parser.Rules[1];
        Assert.Equal(16u, block.LineNumber);
        Assert.Equal(1, block.ContinuationLevel);
        Assert.Equal(2, block.Offset);
        Assert.Equal(MagicFileType.Byte, block.Type);
        Assert.Equal(MagicOperator.OpAnd, block.MaskOp);
        Assert.Equal(0xFFFFFFFFFFFFFF80UL, block.NumericMask);
        Assert.Equal(0xFFFFFF80u, block.StringRange);
        Assert.Equal(0xFFFFFFFFu, (uint)block.StringFlags);
        Assert.Equal((byte)'>', block.Relation);
        Assert.Equal(0UL, block.Value.Q);
        Assert.Equal("block compressed", block.Description);

        // "byte&0x1f x": relation 'x' takes no value.
        MagicRule bits = parser.Rules[2];
        Assert.Equal(17u, bits.LineNumber);
        Assert.Equal(MagicOperator.OpAnd, bits.MaskOp);
        Assert.Equal(0x1FUL, bits.NumericMask);
        Assert.Equal(0x1Fu, bits.StringRange);
        Assert.Equal(0u, (uint)bits.StringFlags);
        Assert.Equal((byte)'x', bits.Relation);
        Assert.Equal(0UL, bits.Value.Q);
        Assert.Equal("%d bits", bits.Description);
    }

    [Fact]
    public void RpmParsesSignedBigEndianValueAndFlags()
    {
        // Magdir/rpm:7-14
        // 0 belong 0xedabeedb RPM
        // !:mime application/x-rpm
        // >4   byte    x  v%d
        // >5   byte    x  \b.%d
        // >6   beshort 1  src
        // >6   beshort 0  bin
        // >>8  beshort 1  i386/x86_64
        MagicTextParser parser = MagdirFiles.Parse("rpm");

        Assert.Equal(45, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(7u, level0.LineNumber);
        Assert.Equal(MagicFileType.BeLong, level0.Type);
        // 0xedabeedb goes through strtoull -> int32 (-339997989) -> CAST(uint64_t, ...),
        // i.e. sign-extended to 0xFFFFFFFFEDABEEDB, which the oracle prints verbatim.
        Assert.Equal(0xFFFFFFFFEDABEEDBUL, level0.Value.Q);
        Assert.Equal("RPM", level0.Description);
        Assert.Equal("application/x-rpm", level0.MimeType);

        Assert.Equal(9u, parser.Rules[1].LineNumber);
        Assert.Equal(MagicFileType.Byte, parser.Rules[1].Type);
        Assert.Equal((byte)'x', parser.Rules[1].Relation);
        Assert.Equal(4, parser.Rules[1].Offset);
        Assert.Equal("v%d", parser.Rules[1].Description);

        Assert.Equal(10u, parser.Rules[2].LineNumber);
        Assert.Equal(5, parser.Rules[2].Offset);
        Assert.Equal(".%d", parser.Rules[2].Description); // leading "\b" dropped

        Assert.Equal(11u, parser.Rules[3].LineNumber);
        Assert.Equal(MagicFileType.BeShort, parser.Rules[3].Type);
        Assert.Equal(6, parser.Rules[3].Offset);
        Assert.Equal(1UL, parser.Rules[3].Value.Q);
        Assert.Equal("src", parser.Rules[3].Description);

        // >>8 beshort 1 i386/x86_64 is a level-2 rule of the src/bin entry.
        MagicRule deep = parser.Rules.Single(r => r.LineNumber == 13);
        Assert.Equal(2, deep.ContinuationLevel);
        Assert.Equal(8, deep.Offset);
        Assert.Equal(1UL, deep.Value.Q);
        Assert.Equal("i386/x86_64", deep.Description);
    }

    [Fact]
    public void WindowsParsesHexEscapesAndSignedByteValues()
    {
        // Magdir/windows:26-34
        // 0      string  \xCF\xAD\x12\xFE
        // >0x7C  ulelong >0         MS Outlook Express DBX file
        // !:mime application/x-ms-dbx  /  !:ext dbx
        // >>4    byte    =0xC5      \b, message database
        // >>4    byte    =0xC6      \b, folder database
        MagicTextParser parser = MagdirFiles.Parse("windows");

        Assert.Equal(641, parser.Rules.Count);

        MagicRule level0 = parser.Rules[0];
        Assert.Equal(26u, level0.LineNumber);
        Assert.Equal(MagicFileType.String, level0.Type);
        Assert.Equal(4, level0.ValueLength);
        Assert.Equal(0xFE12ADCFUL, level0.Value.Q);
        Assert.Equal(NoDescription("windows"), level0.Description);

        MagicRule dbx = parser.Rules[1];
        Assert.Equal(28u, dbx.LineNumber);
        Assert.Equal(1, dbx.ContinuationLevel);
        Assert.Equal(0x7C, dbx.Offset);
        Assert.Equal(MagicFileType.LeLong, dbx.Type);
        Assert.Equal((byte)'>', dbx.Relation);
        Assert.Equal(0UL, dbx.Value.Q);
        Assert.Equal("MS Outlook Express DBX file", dbx.Description);
        Assert.Equal("application/x-ms-dbx", dbx.MimeType);
        Assert.Equal("dbx", dbx.Extensions);

        // "=0xC5" on a byte is sign-extended to -0x3b, i.e. 0xFFFFFFFFFFFFFFC5.
        MagicRule message = parser.Rules[2];
        Assert.Equal(33u, message.LineNumber);
        Assert.Equal(2, message.ContinuationLevel);
        Assert.Equal(4, message.Offset);
        Assert.Equal(MagicFileType.Byte, message.Type);
        Assert.Equal((byte)'=', message.Relation);
        Assert.Equal(0xFFFFFFFFFFFFFFC5UL, message.Value.Q);
        Assert.Equal(", message database", message.Description);

        MagicRule folder = parser.Rules[3];
        Assert.Equal(34u, folder.LineNumber);
        Assert.Equal(0xFFFFFFFFFFFFFFC6UL, folder.Value.Q);
        Assert.Equal(", folder database", folder.Description);
    }
}
