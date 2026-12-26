// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: the shared helpers of this class's test files; each test file names the runtime tests it ports.
using System.Text;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

// Convert.FromHexString(ReadOnlySpan<byte>, Span<byte>, out int, out int): src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/
// ConvertPolyfills.cs on net472 and net8.0, the BCL's member on net10.0. Convert.ToHexString is .NET 5+, so the tests make their
// hex digits here.
public partial class ConvertPolyfillsTest
{
    private static byte[] Utf8Hex(ReadOnlySpan<byte> bytes)
    {
        var hex = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes)
            hex.Append(b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));

        return Encoding.UTF8.GetBytes(hex.ToString());
    }

    private static byte[] RandomBytes(int length)
    {
        var bytes = new byte[length];
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();
        random.GetBytes(bytes);
        return bytes;
    }
}
