// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/tests/Sha512Tests.cs
// .NET's tests of SHA512.HashData(byte[]), ported from dotnet/runtime
// (src/libraries/System.Security.Cryptography/tests/Sha512Tests.cs: Sha512_Empty, Sha512_Fips180_1 and Sha512_Fips180_2 through
// HashAlgorithmTestDriver's byte array one-shot, and HashData_ByteArray_Null). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using System.Security.Cryptography;
using System.Text;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public partial class Sha512PolyfillsTest
{
    [Theory]
    [InlineData("", "cf83e1357eefb8bdf1542850d66d8007d620e4050b5715dc83f4a921d36ce9ce47d0d13c5d85f2b0ff8318d2877eec2f63b931bd47417a81a538327af927da3e")]
    [InlineData("abc", "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
    [InlineData("abcdefghbcdefghicdefghijdefghijkefghijklfghijklmghijklmnhijklmnoijklmnopjklmnopqklmnopqrlmnopqrsmnopqrstnopqrstu", "8e959b75dae313da8cf4f72814fc143f8f7779c6eb9f7fa17299aeadb6889018501d289e4900f7e4331b99dec4b5433ac7d329eeb6dd26545e96e55b874be909")]
    public void HashData_KnownInput_ReturnsTheDigest(string input, string output)
    {
        // Act
        var digest = SHA512.HashData(Encoding.ASCII.GetBytes(input));

        // Assert
        string.Concat(digest.Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture))).ShouldBe(output);
    }

    [Fact]
    public void HashData_NullSource_ThrowsArgumentNullException()
    {
        // Arrange
        byte[]? source = null;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => SHA512.HashData(source!));

        // Assert
        exception.ParamName.ShouldBe("source");
    }
}
