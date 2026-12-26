// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.ObjectModel/tests/ReadOnlyDictionary/ReadOnlyDictionaryTests.cs
// .NET's test of ReadOnlyDictionary<TKey, TValue>.Empty, ported from dotnet/runtime
// (src/libraries/System.ObjectModel/tests/ReadOnlyDictionary/ReadOnlyDictionaryTests.cs: Empty_Idempotent). On net472 it runs
// src/Polyfills/CollectionAndDiagnosticsPolyfills.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using System.Collections.ObjectModel;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ReadOnlyDictionaryPolyfillTest
{
    [Fact]
    public void Empty_EveryRead_ReturnsTheSameEmptyInstance()
    {
        // Act
        var first = ReadOnlyDictionary<string, int>.Empty;
        var second = ReadOnlyDictionary<string, int>.Empty;

        // Assert
        first.ShouldNotBeNull();
        first.Count.ShouldBe(0);
        second.ShouldBeSameAs(first);
    }
}
