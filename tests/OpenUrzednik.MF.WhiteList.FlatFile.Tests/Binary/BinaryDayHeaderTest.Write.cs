using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayHeaderTest
{
    [Fact]
    public void Write_Counts_WritesTheDocumentedLayout()
    {
        // Act
        var header = Written(active: 3, exempt: 2, masks: 1, rounds: 5000);

        // Assert
        long Int64(int offset) => BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(offset));
        int Int32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(offset));
        header.Take(8).ShouldBe(new byte[] { 0x89, 0x4F, 0x55, 0x57, 0x4C, 0x46, 0x0D, 0x0A });
        Int32(8).ShouldBe(1);
        Int32(12).ShouldBe(4096);
        Int32(16).ShouldBe(20261212);
        Int32(20).ShouldBe(5000);
        Int64(24).ShouldBe(3);
        Int64(32).ShouldBe(2);
        Int32(40).ShouldBe(1);
        Int32(44).ShouldBe(26);
        Int64(48).ShouldBe(4096);
        Int64(56).ShouldBe(4096 + (3 * 64));
        Int64(64).ShouldBe(4096 + (5 * 64));
        Int64(72).ShouldBe(4096 + (5 * 64) + 262_144);
        Int64(80).ShouldBe(4096 + (5 * 64) + (2 * 262_144));
        Int64(88).ShouldBe(4096 + (5 * 64) + (2 * 262_144) + 26);
        header.Skip(96).ShouldAllBe(b => b == 0);
    }

    [Fact]
    public void Write_LargestCounts_KeepsEveryOffsetInSixtyFourBits()
    {
        // Act
        var header = Written(active: FlatFileLimits.MaxListCount, exempt: FlatFileLimits.MaxListCount, masks: FlatFileLimits.MaxMaskCount);

        // Assert
        BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(88)).ShouldBe(4096 + (2L * (1L << 26) * 64) + (2 * 262_144) + (10_000 * 26));
        Read(header).ShouldBeNull();
    }
}
