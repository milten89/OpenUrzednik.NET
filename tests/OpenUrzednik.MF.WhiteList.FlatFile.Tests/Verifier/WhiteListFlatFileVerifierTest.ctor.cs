using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

public sealed partial class WhiteListFlatFileVerifierTest
{
    [Fact]
    public void Ctor_NullStore_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileVerifier(null!)).ParamName.ShouldBe("store");
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileVerifier(null!, new WhiteListFlatFileOptions())).ParamName.ShouldBe("store");
    }

    [Fact]
    public void Ctor_InvalidOptions_ThrowsArgumentException()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileVerifier(SubstituteStore(), new WhiteListFlatFileOptions { HotCacheMaxDays = 0 }));
    }

    [Fact]
    public void Ctor_InvalidProfileOptions_ThrowsArgumentException()
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => new WhiteListFlatFileVerifier(SubstituteStore(), new WhiteListFlatFileOptions { Profile = (WhiteListFlatFileProfile)3 }))
            .ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.Profile));
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileVerifier(SubstituteStore(), new WhiteListFlatFileOptions { MaskCandidateParallelism = 0 }))
            .ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaskCandidateParallelism));
    }
}
