// MediaTypeNames.Application.Json: dotnet/runtime at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e declares "application/json"
// (src/libraries/System.Net.Mail/src/System/Net/Mime/MediaTypeNames.cs). On net472 this pins tests/OpenUrzednik.TestCommon/Polyfills/
// TestPolyfills.cs, on .NET the BCL's value.
using System.Net.Mime;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class TestPolyfillsTest
{
    [Fact]
    public void Json_Always_IsApplicationJson()
    {
        // Act
        var value = MediaTypeNames.Application.Json;

        // Assert
        value.ShouldBe("application/json");
    }
}
