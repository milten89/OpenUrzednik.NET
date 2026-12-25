// HttpStatusCode.UnprocessableEntity: dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e declares 422
// (src/libraries/System.Net.Primitives/src/System/Net/HttpStatusCode.cs). On net472 this pins tests/OpenUrzednik.TestCommon/Polyfills/
// TestPolyfills.cs, on .NET the BCL's value.
using System.Net;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class TestPolyfillsTest
{
    [Fact]
    public void UnprocessableEntity_Always_Is422()
    {
        // Act
        var value = (int)HttpStatusCode.UnprocessableEntity;

        // Assert
        value.ShouldBe(422);
    }
}
