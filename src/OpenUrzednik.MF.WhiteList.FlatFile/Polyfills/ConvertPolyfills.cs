// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Convert.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/System/HexConverter.cs
// Ported from dotnet/runtime: Convert.ToHexStringLower(ReadOnlySpan<byte>) (src/libraries/System.Private.CoreLib/src/System/Convert.cs)
// and the HexConverter helpers it uses (src/libraries/Common/src/System/HexConverter.cs: ToString's downlevel branch and
// ToCharsBuffer). tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills/ConvertPolyfillsTest.ToHexStringLower.cs runs .NET's tests of
// the member on it (net472) and on the BCL (net10.0).
#if !NET
namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>Convert.ToHexStringLower(ReadOnlySpan&lt;byte&gt;)</c> came in .NET 9: this member gives netstandard2.0 the same signature, so the
/// checksum errors' hex (error paths only) has the same call site on every target.
/// </summary>
internal static class ConvertPolyfills
{
    extension(Convert)
    {
        internal static string ToHexStringLower(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length == 0)
                return string.Empty;

            ArgumentOutOfRangeException.ThrowIfGreaterThan(bytes.Length, int.MaxValue / 2, nameof(bytes));

            // HexConverter.ToString, downlevel branch.
            var result = (bytes.Length > 16) ? new char[bytes.Length * 2].AsSpan() : stackalloc char[bytes.Length * 2];
            var pos = 0;
            foreach (var b in bytes)
            {
                ToCharsBuffer(b, result, pos, LowerCasing);
                pos += 2;
            }

            return result.ToString();
        }
    }

    // HexConverter.Casing.Lower: the bits that turn 'A'-'F' into 'a'-'f' (digits keep them already).
    private const uint LowerCasing = 0x2020U;

    // HexConverter.ToCharsBuffer.
    private static void ToCharsBuffer(byte value, Span<char> buffer, int startingIndex, uint casing)
    {
        var difference = ((value & 0xF0U) << 4) + (value & 0x0FU) - 0x8989U;
        var packedResult = ((((uint)(-(int)difference) & 0x7070U) >> 4) + difference + 0xB9B9U) | casing;

        buffer[startingIndex + 1] = (char)(packedResult & 0xFF);
        buffer[startingIndex] = (char)(packedResult >> 8);
    }
}
#endif
