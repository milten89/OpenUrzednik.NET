// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllBytesAsync.cs
// .NET's tests of File.WriteAllBytesAsync(string, byte[], CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllBytesAsync.cs: NullParametersAsync,
// InvalidParametersAsync, EmptyContentCreatesFileAsync, ValidWriteAsync, AlreadyCanceledAsync, OverwriteAsync,
// OpenFile_ThrowsIOExceptionAsync and WriteToReadOnlyFileAsync, the array overload the polyfill has). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using System.Text;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    [Fact]
    public async Task WriteAllBytesAsync_NullArgument_ThrowsArgumentNullException()
    {
        // Act
        var pathException = await Should.ThrowAsync<ArgumentNullException>(async () => await File.WriteAllBytesAsync(null!, [], TestContext.Current.CancellationToken));
        var bytesException = await Should.ThrowAsync<ArgumentNullException>(async () => await File.WriteAllBytesAsync(GetTestFilePath(), null!, TestContext.Current.CancellationToken));

        // Assert
        pathException.ParamName.ShouldBe("path");
        bytesException.ParamName.ShouldBe("bytes");
    }

    [Fact]
    public async Task WriteAllBytesAsync_EmptyPath_ThrowsArgumentException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentException>(async () => await File.WriteAllBytesAsync(string.Empty, [], TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task WriteAllBytesAsync_EmptyContent_CreatesTheFile()
    {
        // Arrange
        var path = GetTestFilePath();

        // Act
        await File.WriteAllBytesAsync(path, [], TestContext.Current.CancellationToken);

        // Assert
        File.Exists(path).ShouldBeTrue();
        ReadText(path).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task WriteAllBytesAsync_ExistingEmptyFile_WritesTheBytes(int size)
    {
        // Arrange
        var path = GetTestFilePath();
        var buffer = new byte[size];
        for (var i = 0; i < size; i++)
            buffer[i] = (byte)(i % 256);

        CreateEmptyFile(path);

        // Act
        await File.WriteAllBytesAsync(path, buffer, TestContext.Current.CancellationToken);

        // Assert
        ReadBytes(path).ShouldBe(buffer);
    }

    [Fact]
    public async Task WriteAllBytesAsync_CancelledToken_ReturnsACancelledTask()
    {
        // Arrange
        var path = GetTestFilePath();
        var token = new CancellationToken(true);

        // Act
        var task = File.WriteAllBytesAsync(path, [], token);

        // Assert
        task.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<TaskCanceledException>(async () => await File.WriteAllBytesAsync(path, [], token));
    }

    [Fact]
    public async Task WriteAllBytesAsync_ExistingFile_OverwritesIt()
    {
        // Arrange
        var path = GetTestFilePath();
        var bytes = new byte[200];
        var overwriteBytes = new byte[100];
        for (var i = 0; i < overwriteBytes.Length; i++)
            overwriteBytes[i] = (byte)i;

        WriteBytes(path, bytes);

        // Act
        await File.WriteAllBytesAsync(path, overwriteBytes, TestContext.Current.CancellationToken);

        // Assert
        ReadBytes(path).ShouldBe(overwriteBytes);
    }

    [Fact]
    public async Task WriteAllBytesAsync_FileOpen_ThrowsIOException()
    {
        // Arrange
        var path = GetTestFilePath();
        using var open = File.Create(path);

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await File.WriteAllBytesAsync(path, new byte[200], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WriteAllBytesAsync_ReadOnlyFile_ThrowsUnauthorizedAccess()
    {
        // Arrange
        var path = GetTestFilePath();
        WriteBytes(path, Encoding.UTF8.GetBytes("text1"));
        File.SetAttributes(path, FileAttributes.ReadOnly);

        try
        {
            // Act & Assert
            await Should.ThrowAsync<UnauthorizedAccessException>(async () => await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes("text"), TestContext.Current.CancellationToken));
            ReadBytes(path).ShouldBe(Encoding.UTF8.GetBytes("text1"));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
}
