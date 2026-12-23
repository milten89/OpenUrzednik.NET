using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class HashChainTest
{
    [Fact]
    public void ComputeAll_ThreeMessages_ComputesEachInOrder()
    {
        // Arrange
        string[] messages = ["20191121" + "1810004094", "20191121" + "1130013160", "20191121" + "5838154651"];
        var joined = Ascii(string.Concat(messages));
        var hashes = new WhiteListFlatFileHash[3];

        // Act
        HashChain.ComputeAll(joined, 18, 7, hashes);

        // Assert
        hashes.Select(Bytes).ToArray().ShouldBe(messages.Select(message => StoreDays.ReferenceChain(message, 7)).ToArray());
    }

    [Fact]
    public void ComputeAll_NoMessages_WritesNothing()
    {
        // Act & Assert
        Should.NotThrow(() => HashChain.ComputeAll([], 18, 7, []));
    }
}
