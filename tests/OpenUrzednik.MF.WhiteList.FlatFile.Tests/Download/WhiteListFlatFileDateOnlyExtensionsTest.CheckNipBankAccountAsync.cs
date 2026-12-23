#if NET
using NSubstitute;

using OpenUrzednik.Core;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task CheckNipBankAccountAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var verifier = Substitute.For<IWhiteListFlatFileVerifier>();
        var expected = OpenUrzednikResult.Success(new WhiteListFlatFileCheckResult(VatStatus.Active, false, new DateTime(2019, 11, 21)));
        verifier.CheckNipBankAccountAsync("1810004094", "17102055612150976534289857", new DateTime(2019, 11, 21), TestContext.Current.CancellationToken)
            .Returns(expected);

        // Act
        var result = await verifier.CheckNipBankAccountAsync("1810004094", "17102055612150976534289857", new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBe(expected.Value);
        var date = (DateTime)verifier.ReceivedCalls().ShouldHaveSingleItem().GetArguments()[2]!;
        date.Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public void CheckNipBankAccountAsync_NullVerifier_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((IWhiteListFlatFileVerifier)null!).CheckNipBankAccountAsync("1810004094", "17102055612150976534289857", new DateOnly(2019, 11, 21)); })
            .ParamName.ShouldBe("verifier");
    }
}
#endif
