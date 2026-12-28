using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void DecodeMethod_Default_IsNullSoTheProfileDecides()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().DecodeMethod.ShouldBeNull();
    }

    [Fact]
    public void DecodeMethod_Enum_KeepsItsNumbers()
    {
        // Act & Assert: the numbers are public API (an additive enum, ADR-0029).
        ((int)WhiteListFlatFileDecodeMethod.SingleStream).ShouldBe(0);
        ((int)WhiteListFlatFileDecodeMethod.Pipelined).ShouldBe(1);
    }
}
