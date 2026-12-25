// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/tests/Sha512Tests.cs
// .NET's tests of SHA512.HashData(ReadOnlySpan<byte>, Span<byte>), ported from dotnet/runtime
// (src/libraries/System.Security.Cryptography/tests/Sha512Tests.cs: Sha512_Empty, Sha512_Fips180_1 and Sha512_Fips180_2 as
// HashAlgorithmTestDriver.Verify_OneShot runs them, with its overlapping buffers, and HashData_BufferTooSmall). On net472 they run
// src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/Sha512Polyfills.cs, on .NET the BCL's member.
using System.Security.Cryptography;
using System.Text;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class Sha512PolyfillsTest
{
    public static TheoryData<string, string> KnownHashes => new()
    {
        { "", "cf83e1357eefb8bdf1542850d66d8007d620e4050b5715dc83f4a921d36ce9ce47d0d13c5d85f2b0ff8318d2877eec2f63b931bd47417a81a538327af927da3e" },
        { "abc", "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f" },
        { "abcdefghbcdefghicdefghijdefghijkefghijklfghijklmghijklmnhijklmnoijklmnopjklmnopqklmnopqrlmnopqrsmnopqrstnopqrstu", "8e959b75dae313da8cf4f72814fc143f8f7779c6eb9f7fa17299aeadb6889018501d289e4900f7e4331b99dec4b5433ac7d329eeb6dd26545e96e55b874be909" },
    };

    [Theory]
    [MemberData(nameof(KnownHashes))]
    public void HashData_KnownInput_WritesTheDigest(string input, string output)
    {
        // Arrange
        var source = Encoding.ASCII.GetBytes(input);
        var destination = new byte[128];

        // Act
        var written = SHA512.HashData(source, destination);

        // Assert
        written.ShouldBe(64);
        ToHex(destination.AsSpan(0, written)).ShouldBe(output);
    }

    [Theory]
    [MemberData(nameof(KnownHashes))]
    public void HashData_OverlappingBuffers_WritesTheDigest(string input, string output)
    {
        // Arrange
        var source = Encoding.ASCII.GetBytes(input);
        var inputOutput = new byte[Math.Max(source.Length, 64) + 1];

        // Act
        source.CopyTo(inputOutput, 0);
        var overlapping = SHA512.HashData(inputOutput.AsSpan(0, source.Length), inputOutput);
        var overlappingHex = ToHex(inputOutput.AsSpan(0, overlapping));
        source.CopyTo(inputOutput, 0);
        var forward = SHA512.HashData(inputOutput.AsSpan(0, source.Length), inputOutput.AsSpan(1));
        var forwardHex = ToHex(inputOutput.AsSpan(1, forward));
        source.CopyTo(inputOutput, 1);
        var backward = SHA512.HashData(inputOutput.AsSpan(1, source.Length), inputOutput);
        var backwardHex = ToHex(inputOutput.AsSpan(0, backward));

        // Assert
        overlappingHex.ShouldBe(output);
        forwardHex.ShouldBe(output);
        backwardHex.ShouldBe(output);
    }

    [Fact]
    public void HashData_DestinationTooSmall_ThrowsArgumentException()
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => SHA512.HashData(Span<byte>.Empty, default));

        // Assert
        exception.ParamName.ShouldBe("destination");
    }

    private static string ToHex(ReadOnlySpan<byte> bytes)
    {
        var hex = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes)
            hex.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));

        return hex.ToString();
    }
}
