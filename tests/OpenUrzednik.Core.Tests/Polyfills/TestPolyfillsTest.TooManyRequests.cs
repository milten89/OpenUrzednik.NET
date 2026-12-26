// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: dotnet/runtime has no test of the enum value; this pins the one HttpStatusCode.cs declares.
// HttpStatusCode.TooManyRequests: dotnet/runtime declares 429
// (src/libraries/System.Net.Primitives/src/System/Net/HttpStatusCode.cs). On net472 this pins tests/OpenUrzednik.TestCommon/Polyfills/
// TestPolyfills.cs, on .NET the BCL's value.
using System.Net;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class TestPolyfillsTest
{
    [Fact]
    public void TooManyRequests_Always_Is429()
    {
        // Act
        var value = (int)HttpStatusCode.TooManyRequests;

        // Assert
        value.ShouldBe(429);
    }
}
