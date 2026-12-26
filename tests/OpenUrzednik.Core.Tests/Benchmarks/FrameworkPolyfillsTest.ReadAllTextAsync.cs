// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllTextAsync.cs
// .NET's tests of File.ReadAllTextAsync(string, CancellationToken), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllTextAsync.cs: NullParametersAsync,
// InvalidParametersAsync, Read_FileNotFoundAsync, OpenFile_ThrowsIOExceptionAsync, and the reads of ValidWriteAsync). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    [Fact]
    public async Task ReadAllTextAsync_NullPath_ThrowsArgumentNullException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentNullException>(async () => await File.ReadAllTextAsync(null!, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task ReadAllTextAsync_EmptyPath_ThrowsArgumentException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentException>(async () => await File.ReadAllTextAsync("", TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task ReadAllTextAsync_MissingFile_ThrowsFileNotFoundException()
    {
        // Act & Assert
        await Should.ThrowAsync<FileNotFoundException>(async () => await File.ReadAllTextAsync(GetTestFilePath(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAllTextAsync_FileOpen_ThrowsIOException()
    {
        // Arrange
        var path = GetTestFilePath();
        using var open = File.Create(path);

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAllTextAsync_CancelledToken_ReturnsACancelledTask()
    {
        // Act
        var task = File.ReadAllTextAsync(GetTestFilePath(), new CancellationToken(true));

        // Assert
        task.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<TaskCanceledException>(() => task);
    }
}
