using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void DefaultDownloadUrl_Always_IsTheMinistryDirectory()
    {
        // Act & Assert: a read-only field, not a constant, so a patch after a host move reaches apps without a rebuild
        WhiteListFlatFileOptions.DefaultDownloadUrl.ShouldBe("https://wykazpodatnikowvat.mf.gov.pl/plikplaski/");
    }
}
