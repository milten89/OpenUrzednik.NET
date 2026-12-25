// HttpStatusCode.TooManyRequests: dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e declares 429
// (src/libraries/System.Net.Primitives/src/System/Net/HttpStatusCode.cs). Runs src/Http/Polyfills/HttpPolyfills.cs's property without
// NET and the BCL's enum member with it.
using System.Net;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpPolyfillsTest
{
    [Fact]
    public void TooManyRequests_Always_Is429()
    {
        // Act
        var value = TooManyRequests;

        // Assert
        ((int)value).ShouldBe(429);
        value.ShouldBe((HttpStatusCode)429);
    }
}
