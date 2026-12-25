// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/tests/HashAlgorithmTest.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/tests/System/IO/PositionValueStream.cs
// .NET's tests of HashAlgorithm.ComputeHashAsync(Stream, CancellationToken), ported from dotnet/runtime
// (src/libraries/System.Security.Cryptography/tests/HashAlgorithmTest.cs:
// VerifyComputeHashAsync, ComputeHashAsync_SupportsCancellation, ComputeHashAsync_Disposed and ComputeHashAsync_RequiresStream, with
// its SummingTestHashAlgorithm and SelfCancelingStream). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using System.Security.Cryptography;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(10000)]
    public async Task ComputeHashAsync_Stream_HashesEveryByte(int size)
    {
        // Arrange
        var fullCycles = size / 256;
        var partial = size % 256;
        // SUM(0..255) is 32640
        const long cycleSum = 32640L;
        var expectedSum = (cycleSum * fullCycles) + (partial * (partial - 1) / 2);
        using var stream = new PositionValueStream(size);
        using var hash = new SummingTestHashAlgorithm();

        // Act
        var result = await hash.ComputeHashAsync(stream, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(BitConverter.GetBytes(expectedSum));
    }

    [Fact]
    public async Task ComputeHashAsync_Sha256_MatchesComputeHash()
    {
        // Arrange
        var bytes = new byte[10000];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)i;

        using var sha = SHA256.Create();
        var expected = sha.ComputeHash(bytes);
        using var stream = new MemoryStream(bytes);

        // Act
        var result = await sha.ComputeHashAsync(stream, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(expected);
    }

    [Fact]
    public async Task ComputeHashAsync_TokenCancelledWhileReading_ThrowsOperationCanceled()
    {
        // Arrange
        using var cancellationSource = new CancellationTokenSource();
        using var stream = new SelfCancelingStream(10000, cancellationSource);
        using var hash = new SummingTestHashAlgorithm();

        // Act
        var exception = await Should.ThrowAsync<OperationCanceledException>(async () => await hash.ComputeHashAsync(stream, cancellationSource.Token));

        // Assert
        exception.ShouldNotBeNull();
        cancellationSource.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The disposed instance is the case under test.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The instance must be disposed before the call under test.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The call throws before a task exists, as .NET's test checks.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The call throws before a task exists, as .NET's test checks.")]
    public void ComputeHashAsync_Disposed_ThrowsBeforeReading()
    {
        // Arrange
        using var cancellationSource = new CancellationTokenSource();
        using var stream = new SelfCancelingStream(10000, cancellationSource);
        var hash = new SummingTestHashAlgorithm();
        hash.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => hash.ComputeHashAsync(stream, TestContext.Current.CancellationToken));
        cancellationSource.IsCancellationRequested.ShouldBeFalse("Stream.Read was invoked");
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The call throws before a task exists, as .NET's test checks.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The call throws before a task exists, as .NET's test checks.")]
    public void ComputeHashAsync_NullStream_ThrowsArgumentNullException()
    {
        // Arrange
        using var hash = new SummingTestHashAlgorithm();

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => hash.ComputeHashAsync(null!, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("inputStream");
    }

    private sealed class SummingTestHashAlgorithm : HashAlgorithm
    {
        private long _sum;

        public SummingTestHashAlgorithm() => HashSizeValue = sizeof(long) * 8;

        public override void Initialize() => _sum = 0;

        protected override void HashCore(byte[] array, int ibStart, int cbSize)
        {
            for (var i = ibStart; i < ibStart + cbSize; i++)
                _sum += array[i];
        }

        protected override byte[] HashFinal() => BitConverter.GetBytes(_sum);
    }

    private sealed class SelfCancelingStream(int totalCount, CancellationTokenSource cancellationSource) : PositionValueStream(totalCount)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            cancellationSource.Cancel(throwOnFirstException: true);
            return base.Read(buffer, offset, count);
        }
    }
}
