// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: dotnet/runtime has no test of the enum value; this pins the one HttpStatusCode.cs declares.
// HttpStatusCode.UnprocessableEntity: dotnet/runtime declares 422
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
