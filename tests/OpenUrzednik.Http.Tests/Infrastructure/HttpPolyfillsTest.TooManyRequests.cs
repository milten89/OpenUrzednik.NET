// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: dotnet/runtime has no test of the enum value; this pins the one HttpStatusCode.cs declares.
// HttpStatusCode.TooManyRequests: dotnet/runtime declares 429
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
