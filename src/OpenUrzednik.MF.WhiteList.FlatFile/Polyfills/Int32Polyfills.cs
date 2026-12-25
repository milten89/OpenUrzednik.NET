// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// dotnet/runtime's own downlevel copy at ba7e71b3cf9c1489c4fe0d96563e12be3312be7e (src/libraries/Common/src/Polyfills/
// Int32Polyfills.cs): the span is parsed as a string, with the style checks and parsing of netstandard2.0's int.TryParse.
// tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills/Int32PolyfillsTest.TryParse.cs runs .NET's tests of the member on it.
#if !NET
using System.Globalization;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// netstandard2.0 parses an <see cref="int"/> only from a <see cref="string"/>: this member gives it the span overload of .NET, so the
/// archive decoder's call site needs no <c>#if</c>. It runs once per archive, on an entry's name.
/// </summary>
internal static class Int32Polyfills
{
    extension(int)
    {
        internal static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out int result)
            => int.TryParse(s.ToString(), style, provider, out result);
    }
}
#endif
