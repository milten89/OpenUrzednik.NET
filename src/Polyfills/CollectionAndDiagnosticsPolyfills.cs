// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Collections/ObjectModel/ReadOnlyDictionary.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Diagnostics/Stopwatch.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/Polyfills/StopwatchPolyfills.cs
// Ported from dotnet/runtime: ReadOnlyDictionary<TKey, TValue>.Empty
// (src/libraries/System.Private.CoreLib/src/System/Collections/ObjectModel/ReadOnlyDictionary.cs: one instance per closed type, held
// here by a nested generic class because an extension block can't declare a static field) and Stopwatch.GetElapsedTime(long)
// (src/libraries/System.Private.CoreLib/src/System/Diagnostics/Stopwatch.cs, as dotnet/runtime's own downlevel copy in
// src/libraries/Common/src/Polyfills/StopwatchPolyfills.cs). netstandard2.0 only (src/Directory.Build.props): members .NET has, with
// the .NET names, so call sites need no #if. tests/OpenUrzednik.Http.Tests/Polyfills runs .NET's tests of them.

namespace System.Collections.ObjectModel
{
    internal static class ReadOnlyDictionaryPolyfill
    {
        extension<TKey, TValue>(ReadOnlyDictionary<TKey, TValue>)
            where TKey : notnull
        {
            public static ReadOnlyDictionary<TKey, TValue> Empty => EmptyDictionary<TKey, TValue>.Instance;
        }

        // A sealed holder of static state rather than a static class: it has no behaviour of its own to test (PolyfillSourcesTest
        // asks a test file of every static polyfill class; ReadOnlyDictionaryPolyfillTest.Empty covers it), and CA1052 accepts a
        // sealed holder.
        [Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A holder of one static instance per closed type, never instantiated by design.")]
        private sealed class EmptyDictionary<TKey, TValue>
            where TKey : notnull
        {
            internal static readonly ReadOnlyDictionary<TKey, TValue> Instance = new(new Dictionary<TKey, TValue>());

            private EmptyDictionary()
            {
            }
        }
    }
}

namespace System.Diagnostics
{
    internal static class StopwatchPolyfill
    {
        private static readonly double TickFrequency = (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency;

        extension(Stopwatch)
        {
            public static TimeSpan GetElapsedTime(long startingTimestamp)
                => new((long)((Stopwatch.GetTimestamp() - startingTimestamp) * TickFrequency));
        }
    }
}
