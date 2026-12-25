// MediaTypeNames.Application.Json: dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e declares "application/json"
// (src/libraries/System.Net.Mail/src/System/Net/Mime/MediaTypeNames.cs). Runs src/Http/Polyfills/HttpPolyfills.cs's property without
// NET and the BCL's const with it.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class HttpPolyfillsTest
{
    [Fact]
    public void Json_Always_IsApplicationJson()
    {
        // Act
        var value = Json;

        // Assert
        value.ShouldBe("application/json");
    }
}
