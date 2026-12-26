// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ObjectDisposedExceptionTests.cs
// .NET's tests of ObjectDisposedException.ThrowIf(bool, object) and ThrowIf(bool, Type), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ObjectDisposedExceptionTests.cs). On net472 they run
// src/Polyfills/ThrowHelpers.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's members.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ObjectDisposedExceptionPolyfillTest
{
    [Fact]
    public void ThrowIf_FalseCondition_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(() => ObjectDisposedException.ThrowIf(false, new object()));
        Should.NotThrow(() => ObjectDisposedException.ThrowIf(false, typeof(object)));
    }

    [Fact]
    public void ThrowIf_TrueConditionWithInstance_NamesItsType()
    {
        // Arrange
        var instance = new object();

        // Act
        var exception = Should.Throw<ObjectDisposedException>(() => ObjectDisposedException.ThrowIf(true, instance));

        // Assert
        exception.ObjectName.ShouldBe("System.Object");
    }

    [Fact]
    public void ThrowIf_TrueConditionWithType_NamesTheType()
    {
        // Arrange
        var type = typeof(object);

        // Act
        var exception = Should.Throw<ObjectDisposedException>(() => ObjectDisposedException.ThrowIf(true, type));

        // Assert
        exception.ObjectName.ShouldBe("System.Object");
    }
}
