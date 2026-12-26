// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: dotnet/runtime has no test of the constant; this pins the value MediaTypeNames.cs declares.
// MediaTypeNames.Application.Json: dotnet/runtime declares "application/json"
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
