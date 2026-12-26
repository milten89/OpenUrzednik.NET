// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllBytesAsync.cs
// .NET's tests of File.ReadAllBytesAsync(string, CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllBytesAsync.cs: NullParametersAsync,
// InvalidParametersAsync, Read_FileNotFoundAsync, ValidWriteAsync, OpenFile_ThrowsIOExceptionAsync and EmptyFile_ReturnsEmptyArray). On
// net472 they run benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's
// member.
using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    [Fact]
    public async Task ReadAllBytesAsync_NullPath_ThrowsArgumentNullException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentNullException>(async () => await File.ReadAllBytesAsync(null!, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task ReadAllBytesAsync_EmptyPath_ThrowsArgumentException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentException>(async () => await File.ReadAllBytesAsync(string.Empty, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task ReadAllBytesAsync_MissingFile_ThrowsFileNotFoundException()
    {
        // Act & Assert
        await Should.ThrowAsync<FileNotFoundException>(async () => await File.ReadAllBytesAsync(GetTestFilePath(), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task ReadAllBytesAsync_WrittenFile_ReturnsItsBytes(int size)
    {
        // Arrange
        var path = GetTestFilePath();
        var buffer = new byte[size];
        for (var i = 0; i < size; i++)
            buffer[i] = (byte)(i % 256);

        WriteBytes(path, buffer);

        // Act
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        // Assert
        bytes.ShouldBe(buffer);
    }

    [Fact]
    public async Task ReadAllBytesAsync_FileOpenForWriting_ThrowsIOException()
    {
        // Arrange
        var path = GetTestFilePath();
        using var open = File.Create(path);

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAllBytesAsync_CancelledToken_ReturnsACancelledTask()
    {
        // Arrange
        var path = GetTestFilePath();
        WriteBytes(path, [1]);

        // Act
        var task = File.ReadAllBytesAsync(path, new CancellationToken(true));

        // Assert
        task.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<TaskCanceledException>(() => task);
    }
}
