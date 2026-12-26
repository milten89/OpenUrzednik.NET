using Shouldly;

namespace OpenUrzednik.Nbp.Tests.Options;

public sealed partial class NbpOptionsTest
{
    [Fact]
    public void DefaultApiUrl_Always_IsTheProductionHostRoot()
    {
        // Act & Assert: a read-only field, not a constant (#351), so a patch after a host move reaches apps without a rebuild
        NbpOptions.DefaultApiUrl.ShouldBe("https://api.nbp.pl/api/");
    }
}
