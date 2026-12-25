// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: dotnet/runtime has no test of the constant; this pins the value MediaTypeNames.cs declares.
// MediaTypeNames.Application.Json: dotnet/runtime declares "application/json"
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
