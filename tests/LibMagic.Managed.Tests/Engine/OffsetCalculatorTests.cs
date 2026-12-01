using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class OffsetCalculatorTests
{
    [Fact]
    public void SetOffsetAbsoluteSetsOffsetAndClearsEndOffset()
    {
        var source = new InputBuffer(new byte[32]);
        var active = source;
        uint msOffset = 99;
        uint msEndOffset = 50;
        var rule = new MagicRule { Offset = 12 };

        Assert.True(OffsetCalculator.SetOffset(rule, source, ref active, 0, 0, ref msOffset, ref msEndOffset));
        Assert.Equal(12u, msOffset);
        Assert.Equal(0u, msEndOffset);
    }

    [Fact]
    public void SetOffsetRelativeAddsToEndOffset()
    {
        var source = new InputBuffer(new byte[32]);
        var active = source;
        uint msOffset = 0;
        uint msEndOffset = 10;
        var rule = new MagicRule { Offset = 4, Flags = RuleFlags.OffAdd };

        Assert.True(OffsetCalculator.SetOffset(rule, source, ref active, 0, 1, ref msOffset, ref msEndOffset));
        Assert.Equal(14u, msOffset);
        Assert.Equal(10u, msEndOffset);
    }

    [Fact]
    public void SetOffsetNegativeInMemoryComputesFromEnd()
    {
        var source = new InputBuffer(new byte[32]);
        var active = source;
        uint msOffset = 0;
        uint msEndOffset = 0;
        var rule = new MagicRule { Offset = 8, Flags = RuleFlags.OffNegative };

        Assert.True(OffsetCalculator.SetOffset(rule, source, ref active, 0, 0, ref msOffset, ref msEndOffset));
        Assert.Equal(24u, msOffset);
        Assert.Equal(24u, msEndOffset);
    }

    [Fact]
    public void SetOffsetNegativeStreamUsesEndBuffer()
    {
        byte[] all = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        using var ms = new MemoryStream(all);
        var source = new InputBuffer(all.AsMemory(0, 4), ms);
        var active = source;
        uint msOffset = 0;
        uint msEndOffset = 0;
        var rule = new MagicRule { Offset = 2, Flags = RuleFlags.OffNegative };

        Assert.True(OffsetCalculator.SetOffset(rule, source, ref active, 0, 0, ref msOffset, ref msEndOffset));
        Assert.Equal(2u, msOffset);
        Assert.Equal(new byte[] { 7, 8, 9, 10 }, active.FrontBuffer.ToArray());
    }

    [Fact]
    public void SetOffsetNegativeOutOfBoundsOrNonZeroBaseReturnsFalse()
    {
        var source = new InputBuffer(new byte[4]);
        var active = source;
        uint msOffset = 0;
        uint msEndOffset = 0;

        var tooFar = new MagicRule { Offset = 5, Flags = RuleFlags.OffNegative };
        Assert.False(OffsetCalculator.SetOffset(tooFar, source, ref active, 0, 0, ref msOffset, ref msEndOffset));

        var valid = new MagicRule { Offset = 2, Flags = RuleFlags.OffNegative };
        Assert.False(OffsetCalculator.SetOffset(valid, source, ref active, 1, 0, ref msOffset, ref msEndOffset));
    }

    [Fact]
    public void SetOffsetNegativeOffAddNegatesMagnitudeForParentAddition()
    {
        // `>&-4`: MagicRuleLineParser stores Offset = 4 with OffNegative | OffAdd;
        // upstream msetoffset (softmagic.c:1574-1577) sets `offset = -m->offset` and
        // jumps to `normal:`, so `ms->offset = -4` (`0xFFFFFFFCu`) before adding
        // `ms->c.li[cont_level - 1].off`.
        var source = new InputBuffer(new byte[32]);
        var active = source;
        uint msOffset = 0;
        uint msEndOffset = 16;
        var rule = new MagicRule { Offset = 4, Flags = RuleFlags.OffNegative | RuleFlags.OffAdd };

        Assert.True(OffsetCalculator.SetOffset(rule, source, ref active, 0, 1, ref msOffset, ref msEndOffset));
        Assert.Equal(unchecked((uint)-4), msOffset);
        Assert.Equal(0u, msEndOffset);
        Assert.Equal(12u, unchecked(msOffset + 16u));
    }

    [Theory]
    [InlineData((byte)MagicOperator.OpAnd, 0b1100, 0b1010, 0b1000u)]
    [InlineData((byte)MagicOperator.OpOr, 0b1100, 0b1010, 0b1110u)]
    [InlineData((byte)MagicOperator.OpXor, 0b1100, 0b1010, 0b0110u)]
    [InlineData((byte)MagicOperator.OpAdd, 10, 5, 15u)]
    [InlineData((byte)MagicOperator.OpMinus, 10, 3, 7u)]
    [InlineData((byte)MagicOperator.OpMultiply, 6, 7, 42u)]
    [InlineData((byte)MagicOperator.OpDivide, 20, 4, 5u)]
    [InlineData((byte)MagicOperator.OpModulo, 20, 6, 2u)]
    public void DoOpsAllOperatorsComputeExpectedResult(byte op, long lhs, long off, uint expected)
    {
        var rule = new MagicRule { IndirectOp = (MagicOperator)op };
        Assert.True(OffsetCalculator.DoOps(rule, out uint result, lhs, off));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void DoOpsInverseBitwiseNotsResult()
    {
        var rule = new MagicRule { IndirectOp = MagicOperator.OpAdd | MagicOperator.OpInverse };
        Assert.True(OffsetCalculator.DoOps(rule, out uint result, 10, 5));
        Assert.Equal(unchecked((uint)~15L), result);
    }

    [Theory]
    [InlineData(uint.MaxValue, 0)]
    [InlineData(int.MinValue, 0)]
    [InlineData(0, uint.MaxValue)]
    [InlineData(0, int.MinValue)]
    [InlineData(uint.MaxValue - 1, 1)]
    public void DoOpsOverflowReturnsFalse(long lhs, long off)
    {
        var rule = new MagicRule { IndirectOp = MagicOperator.OpAdd };
        Assert.False(OffsetCalculator.DoOps(rule, out _, lhs, off));
    }

    [Theory]
    [InlineData((byte)MagicFileType.Byte, new byte[] { 0x2A }, 0x2Au)]
    [InlineData((byte)MagicFileType.LeShort, new byte[] { 0x34, 0x12 }, 0x1234u)]
    [InlineData((byte)MagicFileType.BeShort, new byte[] { 0x12, 0x34 }, 0x1234u)]
    [InlineData((byte)MagicFileType.LeLong, new byte[] { 0x78, 0x56, 0x34, 0x12 }, 0x12345678u)]
    [InlineData((byte)MagicFileType.BeLong, new byte[] { 0x12, 0x34, 0x56, 0x78 }, 0x12345678u)]
    [InlineData((byte)MagicFileType.MeLong, new byte[] { 0x34, 0x12, 0x78, 0x56 }, 0x12345678u)]
    [InlineData((byte)MagicFileType.BeId3, new byte[] { 0x00, 0x00, 0x02, 0x01 }, 257u)]
    [InlineData((byte)MagicFileType.LeQuad, new byte[] { 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, 16u)]
    [InlineData((byte)MagicFileType.BeQuad, new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x20 }, 32u)]
    public void ResolveIndirectOffsetPointerTypesResolveCorrectly(byte inType, byte[] data, uint expected)
    {
        var rule = new MagicRule
        {
            Flags = RuleFlags.Indir,
            IndirectType = (MagicFileType)inType,
            IndirectOp = MagicOperator.OpAdd,
            IndirectOffset = 0
        };

        uint offset = 0;
        Assert.True(OffsetCalculator.ResolveIndirectOffset(rule, data, 0, 0, ref offset));
        Assert.Equal(expected, offset);
    }

    [Fact]
    public void ResolveIndirectOffsetNestedIndirectResolvesDoubleIndirection()
    {
        // At offset 0: LeShort = 4; at offset 0 + 2: LeShort = 10 -> 4 + 10 = 14
        byte[] data = [0x04, 0x00, 0x0A, 0x00, 0xFF, 0xFF];
        var rule = new MagicRule
        {
            Flags = RuleFlags.Indir,
            IndirectType = MagicFileType.LeShort,
            IndirectOp = MagicOperator.OpAdd | MagicOperator.OpIndirect,
            IndirectOffset = 2
        };

        uint offset = 0;
        Assert.True(OffsetCalculator.ResolveIndirectOffset(rule, data, 0, 0, ref offset));
        Assert.Equal(14u, offset);
    }

    [Fact]
    public void ResolveIndirectOffsetIndirOffAddAddsEndOffsetAtContLevel()
    {
        byte[] data = [0x04, 0x00, 0x00, 0x00];
        var rule = new MagicRule
        {
            Flags = RuleFlags.Indir | RuleFlags.IndirOffAdd,
            IndirectType = MagicFileType.LeLong,
            IndirectOp = MagicOperator.OpAdd,
            IndirectOffset = 2
        };

        uint offset = 0;
        Assert.False(OffsetCalculator.ResolveIndirectOffset(rule, data, 0, 100, ref offset));

        offset = 0;
        Assert.True(OffsetCalculator.ResolveIndirectOffset(rule, data, 1, 100, ref offset));
        Assert.Equal(106u, offset);
    }

    [Fact]
    public void ResolveIndirectOffsetTruncatedBufferReturnsFalse()
    {
        byte[] data = [0x01, 0x02];
        var rule = new MagicRule
        {
            Flags = RuleFlags.Indir,
            IndirectType = MagicFileType.LeLong,
            IndirectOp = MagicOperator.OpAdd
        };

        uint offset = 0;
        Assert.False(OffsetCalculator.ResolveIndirectOffset(rule, data, 0, 0, ref offset));
    }

    [Theory]
    [InlineData((byte)MagicFileType.Byte, 10u, 11)]
    [InlineData((byte)MagicFileType.BeShort, 10u, 12)]
    [InlineData((byte)MagicFileType.LeMsDosDate, 10u, 12)]
    [InlineData((byte)MagicFileType.BeMsDosTime, 10u, 12)]
    [InlineData((byte)MagicFileType.LeLong, 10u, 14)]
    [InlineData((byte)MagicFileType.BeDate, 10u, 14)]
    [InlineData((byte)MagicFileType.LeLDate, 10u, 14)]
    [InlineData((byte)MagicFileType.BeQuad, 10u, 18)]
    [InlineData((byte)MagicFileType.LeQDate, 10u, 18)]
    [InlineData((byte)MagicFileType.BeQLDate, 10u, 18)]
    [InlineData((byte)MagicFileType.QWDDate, 10u, 0)]
    [InlineData((byte)MagicFileType.LeQWDDate, 10u, 0)]
    [InlineData((byte)MagicFileType.BeQWDDate, 10u, 0)]
    [InlineData((byte)MagicFileType.Guid, 10u, 26)]
    public void ComputeNextOffsetFixedSizesReturnsExpected(byte type, uint msOffset, int expected)
    {
        var rule = new MagicRule { Type = (MagicFileType)type };
        Assert.True(OffsetCalculator.ComputeNextOffset(rule, msOffset, 0, 0, 0, 0, out int nextOffset));
        Assert.Equal(expected, nextOffset);
    }
}
