// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/tests/Sha256Tests.cs
// .NET's tests of SHA256.HashData(byte[]), ported from dotnet/runtime
// (src/libraries/System.Security.Cryptography/tests/Sha256Tests.cs: Sha256_Empty, Sha256_Fips180_1 and Sha256_Fips180_2 through
// HashAlgorithmTestDriver's byte array one-shot, and HashData_ByteArray_Null). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using System.Security.Cryptography;
using System.Text;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public partial class Sha256PolyfillsTest
{
    [Theory]
    [InlineData("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq", "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1")]
    public void HashData_KnownInput_ReturnsTheDigest(string input, string output)
    {
        // Act
        var digest = SHA256.HashData(Encoding.ASCII.GetBytes(input));

        // Assert
        string.Concat(digest.Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture))).ShouldBe(output);
    }

    [Fact]
    public void HashData_NullSource_ThrowsArgumentNullException()
    {
        // Arrange
        byte[]? source = null;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => SHA256.HashData(source!));

        // Assert
        exception.ParamName.ShouldBe("source");
    }
}
