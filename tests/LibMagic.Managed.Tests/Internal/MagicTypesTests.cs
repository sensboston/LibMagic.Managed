// Upstream: src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Verifies every rule-type constant equals its exact numeric value in src/file.h.
// All expected values below are transcribed from src/file.h at tag FILE5_48,
// not from the C# enums.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Internal;

public sealed class MagicFileTypeTests
{
    [Fact]
    public void MagicFileTypeValuesMatchUpstreamFileHeader()
    {
        Assert.Equal(0, (byte)MagicFileType.Invalid);    // FILE_INVALID     src/file.h:245
        Assert.Equal(1, (byte)MagicFileType.Byte);       // FILE_BYTE        src/file.h:246
        Assert.Equal(2, (byte)MagicFileType.Short);      // FILE_SHORT       src/file.h:247
        Assert.Equal(3, (byte)MagicFileType.Default);    // FILE_DEFAULT     src/file.h:248
        Assert.Equal(4, (byte)MagicFileType.Long);       // FILE_LONG        src/file.h:249
        Assert.Equal(5, (byte)MagicFileType.String);     // FILE_STRING      src/file.h:250
        Assert.Equal(6, (byte)MagicFileType.Date);       // FILE_DATE        src/file.h:251
        Assert.Equal(7, (byte)MagicFileType.BeShort);    // FILE_BESHORT     src/file.h:252
        Assert.Equal(8, (byte)MagicFileType.BeLong);     // FILE_BELONG      src/file.h:253
        Assert.Equal(9, (byte)MagicFileType.BeDate);     // FILE_BEDATE      src/file.h:254
        Assert.Equal(10, (byte)MagicFileType.LeShort);   // FILE_LESHORT     src/file.h:255
        Assert.Equal(11, (byte)MagicFileType.LeLong);    // FILE_LELONG      src/file.h:256
        Assert.Equal(12, (byte)MagicFileType.LeDate);    // FILE_LEDATE      src/file.h:257
        Assert.Equal(13, (byte)MagicFileType.PString);   // FILE_PSTRING     src/file.h:258
        Assert.Equal(14, (byte)MagicFileType.LDate);     // FILE_LDATE       src/file.h:259
        Assert.Equal(15, (byte)MagicFileType.BeLDate);   // FILE_BELDATE     src/file.h:260
        Assert.Equal(16, (byte)MagicFileType.LeLDate);   // FILE_LELDATE     src/file.h:261
        Assert.Equal(17, (byte)MagicFileType.Regex);     // FILE_REGEX       src/file.h:262
        Assert.Equal(18, (byte)MagicFileType.BeString16);// FILE_BESTRING16  src/file.h:263
        Assert.Equal(19, (byte)MagicFileType.LeString16);// FILE_LESTRING16  src/file.h:264
        Assert.Equal(20, (byte)MagicFileType.Search);    // FILE_SEARCH      src/file.h:265
        Assert.Equal(21, (byte)MagicFileType.MeDate);    // FILE_MEDATE      src/file.h:266
        Assert.Equal(22, (byte)MagicFileType.MeLDate);   // FILE_MELDATE     src/file.h:267
        Assert.Equal(23, (byte)MagicFileType.MeLong);    // FILE_MELONG      src/file.h:268
        Assert.Equal(24, (byte)MagicFileType.Quad);      // FILE_QUAD        src/file.h:269
        Assert.Equal(25, (byte)MagicFileType.LeQuad);    // FILE_LEQUAD      src/file.h:270
        Assert.Equal(26, (byte)MagicFileType.BeQuad);    // FILE_BEQUAD      src/file.h:271
        Assert.Equal(27, (byte)MagicFileType.QDate);     // FILE_QDATE       src/file.h:272
        Assert.Equal(28, (byte)MagicFileType.LeQDate);   // FILE_LEQDATE     src/file.h:273
        Assert.Equal(29, (byte)MagicFileType.BeQDate);   // FILE_BEQDATE     src/file.h:274
        Assert.Equal(30, (byte)MagicFileType.QLDate);    // FILE_QLDATE      src/file.h:275
        Assert.Equal(31, (byte)MagicFileType.LeQLDate);  // FILE_LEQLDATE    src/file.h:276
        Assert.Equal(32, (byte)MagicFileType.BeQLDate);  // FILE_BEQLDATE    src/file.h:277
        Assert.Equal(33, (byte)MagicFileType.Float);     // FILE_FLOAT       src/file.h:278
        Assert.Equal(34, (byte)MagicFileType.BeFloat);   // FILE_BEFLOAT     src/file.h:279
        Assert.Equal(35, (byte)MagicFileType.LeFloat);   // FILE_LEFLOAT     src/file.h:280
        Assert.Equal(36, (byte)MagicFileType.Double);    // FILE_DOUBLE      src/file.h:281
        Assert.Equal(37, (byte)MagicFileType.BeDouble);  // FILE_BEDOUBLE    src/file.h:282
        Assert.Equal(38, (byte)MagicFileType.LeDouble);  // FILE_LEDOUBLE    src/file.h:283
        Assert.Equal(39, (byte)MagicFileType.BeId3);     // FILE_BEID3       src/file.h:284
        Assert.Equal(40, (byte)MagicFileType.LeId3);     // FILE_LEID3       src/file.h:285
        Assert.Equal(41, (byte)MagicFileType.Indirect);  // FILE_INDIRECT    src/file.h:286
        Assert.Equal(42, (byte)MagicFileType.QWDDate);   // FILE_QWDATE      src/file.h:287
        Assert.Equal(43, (byte)MagicFileType.LeQWDDate); // FILE_LEQWDATE    src/file.h:288
        Assert.Equal(44, (byte)MagicFileType.BeQWDDate); // FILE_BEQWDATE    src/file.h:289
        Assert.Equal(45, (byte)MagicFileType.Name);      // FILE_NAME        src/file.h:290
        Assert.Equal(46, (byte)MagicFileType.Use);       // FILE_USE         src/file.h:291
        Assert.Equal(47, (byte)MagicFileType.Clear);     // FILE_CLEAR       src/file.h:292
        Assert.Equal(48, (byte)MagicFileType.Der);       // FILE_DER         src/file.h:293
        Assert.Equal(49, (byte)MagicFileType.Guid);      // FILE_GUID        src/file.h:294
        Assert.Equal(50, (byte)MagicFileType.LeGuid);    // FILE_LEGUID      src/file.h:295
        Assert.Equal(51, (byte)MagicFileType.BeGuid);    // FILE_BEGUID      src/file.h:296
        Assert.Equal(52, (byte)MagicFileType.Offset);    // FILE_OFFSET      src/file.h:297
        Assert.Equal(53, (byte)MagicFileType.BeVarInt);  // FILE_BEVARINT    src/file.h:298
        Assert.Equal(54, (byte)MagicFileType.LeVarInt);  // FILE_LEVARINT    src/file.h:299
        Assert.Equal(55, (byte)MagicFileType.MsDosDate); // FILE_MSDOSDATE   src/file.h:300
        Assert.Equal(56, (byte)MagicFileType.LeMsDosDate);// FILE_LEMSDOSDATE src/file.h:301
        Assert.Equal(57, (byte)MagicFileType.BeMsDosDate);// FILE_BEMSDOSDATE src/file.h:302
        Assert.Equal(58, (byte)MagicFileType.MsDosTime); // FILE_MSDOSTIME   src/file.h:303
        Assert.Equal(59, (byte)MagicFileType.LeMsDosTime);// FILE_LEMSDOSTIME src/file.h:304
        Assert.Equal(60, (byte)MagicFileType.BeMsDosTime);// FILE_BEMSDOSTIME src/file.h:305
        Assert.Equal(61, (byte)MagicFileType.Octal);     // FILE_OCTAL       src/file.h:306
        Assert.Equal(62, (byte)MagicFileType.NamesSize); // FILE_NAMES_SIZE  src/file.h:307
    }

    [Fact]
    public void MagicFileTypeCoversAllUpstreamNames()
    {
        // FILE_INVALID..FILE_OCTAL plus FILE_NAMES_SIZE (62 is the array-size sentinel, not a usable type).
        Assert.Equal(63, Enum.GetValues<MagicFileType>().Length);
    }

    [Fact]
    public void RuleFlagsValuesMatchUpstreamFileHeader()
    {
        Assert.Equal(0x0000, (ushort)RuleFlags.None);        // (no bits set) src/file.h:224-235
        Assert.Equal(0x0001, (ushort)RuleFlags.Indir);       // INDIR        src/file.h:226
        Assert.Equal(0x0002, (ushort)RuleFlags.OffAdd);      // OFFADD       src/file.h:227
        Assert.Equal(0x0004, (ushort)RuleFlags.IndirOffAdd); // INDIROFFADD  src/file.h:228
        Assert.Equal(0x0008, (ushort)RuleFlags.Unsigned);    // UNSIGNED     src/file.h:229
        Assert.Equal(0x0010, (ushort)RuleFlags.NoSpace);     // NOSPACE      src/file.h:230
        Assert.Equal(0x0020, (ushort)RuleFlags.BinTest);     // BINTEST      src/file.h:231
        Assert.Equal(0x0040, (ushort)RuleFlags.TextTest);    // TEXTTEST     src/file.h:233
        Assert.Equal(0x0080, (ushort)RuleFlags.OffNegative); // OFFNEGATIVE  src/file.h:234
        Assert.Equal(0x0100, (ushort)RuleFlags.OffPositive); // OFFPOSITIVE  src/file.h:235
    }

    [Fact]
    public void MagicOperatorValuesMatchUpstreamFileHeader()
    {
        Assert.Equal(0x00, (byte)MagicOperator.OpAnd);       // FILE_OPAND      src/file.h:344
        Assert.Equal(0x01, (byte)MagicOperator.OpOr);        // FILE_OPOR       src/file.h:345
        Assert.Equal(0x02, (byte)MagicOperator.OpXor);       // FILE_OPXOR      src/file.h:346
        Assert.Equal(0x03, (byte)MagicOperator.OpAdd);       // FILE_OPADD      src/file.h:347
        Assert.Equal(0x04, (byte)MagicOperator.OpMinus);     // FILE_OPMINUS    src/file.h:348
        Assert.Equal(0x05, (byte)MagicOperator.OpMultiply);  // FILE_OPMULTIPLY src/file.h:349
        Assert.Equal(0x06, (byte)MagicOperator.OpDivide);    // FILE_OPDIVIDE   src/file.h:350
        Assert.Equal(0x07, (byte)MagicOperator.OpModulo);    // FILE_OPMODULO   src/file.h:351
        Assert.Equal(0x07, (byte)MagicOperator.OpsMask);     // FILE_OPS_MASK   src/file.h:352
        Assert.Equal(0x08, (byte)MagicOperator.Unused1);     // FILE_UNUSED_1   src/file.h:353
        Assert.Equal(0x10, (byte)MagicOperator.Unused2);     // FILE_UNUSED_2   src/file.h:354
        Assert.Equal(0x20, (byte)MagicOperator.OpSigned);    // FILE_OPSIGNED   src/file.h:355
        Assert.Equal(0x40, (byte)MagicOperator.OpInverse);   // FILE_OPINVERSE  src/file.h:356
        Assert.Equal(0x80, (byte)MagicOperator.OpIndirect);  // FILE_OPINDIRECT src/file.h:357
    }

    [Fact]
    public void RuleConditionValuesMatchUpstreamFileHeader()
    {
        Assert.Equal(0, (byte)RuleCondition.None); // COND_NONE src/file.h:360
        Assert.Equal(1, (byte)RuleCondition.If);   // COND_IF   src/file.h:361
        Assert.Equal(2, (byte)RuleCondition.Elif); // COND_ELIF src/file.h:362
        Assert.Equal(3, (byte)RuleCondition.Else); // COND_ELSE src/file.h:363
    }

    [Fact]
    public void StringModifierFlagsValuesMatchUpstreamFileHeader()
    {
        Assert.Equal(0x0001u, (uint)StringModifierFlags.StringCompactWhitespace);         // STRING_COMPACT_WHITESPACE         src/file.h:396
        Assert.Equal(0x0002u, (uint)StringModifierFlags.StringCompactOptionalWhitespace); // STRING_COMPACT_OPTIONAL_WHITESPACE src/file.h:397
        Assert.Equal(0x0004u, (uint)StringModifierFlags.StringIgnoreLowercase);           // STRING_IGNORE_LOWERCASE           src/file.h:398
        Assert.Equal(0x0008u, (uint)StringModifierFlags.StringIgnoreUppercase);           // STRING_IGNORE_UPPERCASE           src/file.h:399
        Assert.Equal(0x0010u, (uint)StringModifierFlags.RegexOffsetStart);                // REGEX_OFFSET_START                 src/file.h:400
        Assert.Equal(0x0020u, (uint)StringModifierFlags.StringTextTest);                  // STRING_TEXTTEST                    src/file.h:401
        Assert.Equal(0x0040u, (uint)StringModifierFlags.StringBinTest);                   // STRING_BINTEST                     src/file.h:402
        Assert.Equal(0x0080u, (uint)StringModifierFlags.PString1Be);                      // PSTRING_1_BE                       src/file.h:403
        Assert.Equal(0x0080u, (uint)StringModifierFlags.PString1Le);                      // PSTRING_1_LE == PSTRING_1_BE       src/file.h:404
        Assert.Equal(0x0100u, (uint)StringModifierFlags.PString2Be);                      // PSTRING_2_BE                       src/file.h:405
        Assert.Equal(0x0200u, (uint)StringModifierFlags.PString2Le);                      // PSTRING_2_LE                       src/file.h:406
        Assert.Equal(0x0400u, (uint)StringModifierFlags.PString4Be);                      // PSTRING_4_BE                       src/file.h:407
        Assert.Equal(0x0800u, (uint)StringModifierFlags.PString4Le);                      // PSTRING_4_LE                       src/file.h:408
        Assert.Equal(0x0800u, (uint)StringModifierFlags.RegexLineCount);                  // REGEX_LINE_COUNT == PSTRING_4_LE   src/file.h:409
        Assert.Equal(0x1000u, (uint)StringModifierFlags.PStringLengthIncludesItself);     // PSTRING_LENGTH_INCLUDES_ITSELF     src/file.h:412
        Assert.Equal(0x2000u, (uint)StringModifierFlags.StringTrim);                      // STRING_TRIM                        src/file.h:413
        Assert.Equal(0x4000u, (uint)StringModifierFlags.StringFullWord);                  // STRING_FULL_WORD                   src/file.h:414
        Assert.Equal(0x0001u, (uint)StringModifierFlags.IndirectRelative);                // INDIRECT_RELATIVE                  src/file.h:435
    }

    [Fact]
    public void StringModifierFlagsCompositesMatchUpstream()
    {
        // STRING_IGNORE_CASE = STRING_IGNORE_LOWERCASE | STRING_IGNORE_UPPERCASE (src/file.h:431)
        Assert.Equal(0x000Cu, (uint)StringModifierFlags.StringIgnoreCase);

        // PSTRING_LEN = PSTRING_1_BE|PSTRING_2_LE|PSTRING_2_BE|PSTRING_4_LE|PSTRING_4_BE (src/file.h:410-411)
        Assert.Equal(0x0F80u, (uint)StringModifierFlags.PStringLen);
    }

    [Fact]
    public void MagicLimitsMatchUpstreamFileHeader()
    {
        Assert.Equal(64, MagicLimits.MaxDescriptionBytes);   // MAXDESC    src/file.h:176
        Assert.Equal(80, MagicLimits.MaxMimeBytes);          // MAXMIME    src/file.h:177
        Assert.Equal(120, MagicLimits.MaxExtensionsBytes);   // MAXEXT     src/file.h:178
        Assert.Equal(128, MagicLimits.MaxStringBytes);       // MAXstring  src/file.h:179
        Assert.Equal(0xFFFFFFFFFFFFFFFFUL, MagicLimits.FileBadSize); // FILE_BADSIZE src/file.h:175
    }
}
