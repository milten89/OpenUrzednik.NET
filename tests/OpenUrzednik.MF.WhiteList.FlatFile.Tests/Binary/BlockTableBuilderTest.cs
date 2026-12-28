using System.Buffers.Binary;
using System.IO.Hashing;

using Bogus;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The block table built from chunks of any length (#506), against a reference that hashes the bytes block by block.
public class BlockTableBuilderTest
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 200;
    private const ulong FixedSeed = 506;

    private const int Block = 4096;

    [Theory]
    [InlineData(0, new int[0])]
    [InlineData(Block - 1, new[] { Block - 1 })]
    [InlineData(Block, new[] { Block })]
    [InlineData(Block, new[] { 1, Block - 1 })]
    [InlineData(Block, new[] { Block - 1, 1 })]
    [InlineData(Block, new[] { 4000, 50, 46 })]
    [InlineData(2 * Block, new[] { 0, 2 * Block })]
    [InlineData(2 * Block, new[] { Block - 1, 1, Block })]
    [InlineData(2 * Block, new[] { 5000, 3192 })]
    [InlineData((3 * Block) + 100, new[] { 100, 3 * Block })]
    [InlineData((3 * Block) + 100, new[] { 3 * Block, 100 })]
    [InlineData((3 * Block) + 100, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, (3 * Block) + 9 })]
    public void Append_Chunks_HashesEachWholeBlockAsTheReference(int length, int[] chunks)
    {
        // Arrange
        var bytes = Bytes(length, seed: length);
        var sut = new BlockTableBuilder(0);

        // Act
        Feed(sut, bytes, chunks);

        // Assert
        var reference = Reference(bytes);
        sut.Count.ShouldBe(length / Block);
        for (var block = 0; block < sut.Count; block++)
            sut[block].ShouldBe(BinaryPrimitives.ReadUInt64LittleEndian(reference.AsSpan(block * 8)), "block " + block);
        sut.ToTable().ShouldBe(reference);
    }

    [Fact]
    public void Append_RandomBytesInRandomChunks_BuildsTheReferenceTable()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var cases = ArbMap.Default.ArbFor<(DoNotSize<ushort> Length, int Seed, DoNotSize<ushort>[] Chunks)>();

        // Act & Assert: the chunks repeat until they cover the bytes; a chunk may be empty or longer than a block.
        Prop.ForAll(cases, input =>
        {
            var bytes = Bytes(input.Length.Item, input.Seed);
            var sut = new BlockTableBuilder(input.Length.Item / Block);
            Feed(sut, bytes, input.Chunks.Select(chunk => chunk.Item % (3 * Block)).ToArray());
            sut.ToTable().ShouldBe(Reference(bytes));
        }).Check(config);
    }

    [Fact]
    public void ToTable_NothingAppended_IsEmpty()
    {
        // Act & Assert
        new BlockTableBuilder(4).ToTable().ShouldBeEmpty();
    }

    // Appends the bytes in chunks of the given lengths, repeated until they cover the bytes (one chunk of all when no length is
    // positive); the last chunk is cut at the end.
    private static void Feed(BlockTableBuilder sut, byte[] bytes, int[] chunks)
    {
        if (!chunks.Any(chunk => chunk > 0))
            chunks = [.. chunks, Math.Max(bytes.Length, 1)];

        var position = 0;
        for (var i = 0; position < bytes.Length; i++)
        {
            var length = Math.Min(chunks[i % chunks.Length], bytes.Length - position);
            sut.Append(bytes.AsSpan(position, length));
            position += length;
        }
    }

    // The reference: each whole block's XXH3-64, little-endian, in order.
    private static byte[] Reference(byte[] bytes)
    {
        var table = new byte[bytes.Length / Block * 8];
        for (var block = 0; block < bytes.Length / Block; block++)
            BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(block * 8), XxHash3.HashToUInt64(bytes.AsSpan(block * Block, Block)));
        return table;
    }

    private static byte[] Bytes(int length, int seed) => new Randomizer(seed).Bytes(length);
}
