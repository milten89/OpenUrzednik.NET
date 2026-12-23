#if NET
using NSubstitute;

using OpenUrzednik.Core;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDateOnlyExtensionsTest
{
    [Fact]
    public async Task CheckNipAsync_Date_CallsTheDateTimeMethodWithMidnight()
    {
        // Arrange
        var verifier = Substitute.For<IWhiteListFlatFileVerifier>();
        var expected = OpenUrzednikResult.Success(new WhiteListFlatFileCheckResult(null, false, new DateTime(2019, 11, 21)));
        verifier.CheckNipAsync("1810004094", new DateTime(2019, 11, 21), TestContext.Current.CancellationToken).Returns(expected);

        // Act
        var result = await verifier.CheckNipAsync("1810004094", new DateOnly(2019, 11, 21), TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBe(expected.Value);
        ((DateTime)verifier.ReceivedCalls().ShouldHaveSingleItem().GetArguments()[1]!).Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public void CheckNipAsync_NullVerifier_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = ((IWhiteListFlatFileVerifier)null!).CheckNipAsync("1810004094", new DateOnly(2019, 11, 21)); })
            .ParamName.ShouldBe("verifier");
    }
}
#endif
