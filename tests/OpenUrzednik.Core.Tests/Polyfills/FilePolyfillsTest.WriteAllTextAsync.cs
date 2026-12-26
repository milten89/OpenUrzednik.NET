// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllTextAsync.cs
// .NET's tests of File.WriteAllTextAsync(string, string?, CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllTextAsync.cs: NullParametersAsync,
// NonExistentPathAsync, NullContent_CreatesFileAsync, EmptyStringContent_CreatesFileAsync, InvalidParametersAsync, ValidWriteAsync,
// AppendOrOverwriteAsync, OpenFile_ThrowsIOExceptionAsync and WriteToReadOnlyFileAsync).
using System.Text;

using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public sealed partial class FilePolyfillsTest
{
    [Fact]
    public async Task WriteAllTextAsync_NullPath_ThrowsArgumentNullException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentNullException>(async () => await File.WriteAllTextAsync(null!, "Text", TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task WriteAllTextAsync_EmptyPath_ThrowsArgumentException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentException>(async () => await File.WriteAllTextAsync(string.Empty, "Text", TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("path");
    }

    [Fact]
    public async Task WriteAllTextAsync_MissingDirectory_ThrowsDirectoryNotFound()
    {
        // Act & Assert
        await Should.ThrowAsync<DirectoryNotFoundException>(async () => await File.WriteAllTextAsync(Path.Join(GetTestFilePath(), "file"), "Text", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WriteAllTextAsync_NullOrEmptyContent_CreatesAnEmptyFile(string? content)
    {
        // Arrange
        var path = GetTestFilePath();

        // Act
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);

        // Assert
        ReadText(path).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(10000)]
    public async Task WriteAllTextAsync_ExistingEmptyFile_WritesTheText(int size)
    {
        // Arrange
        var path = GetTestFilePath();
        var toWrite = new string(Enumerable.Range(0, size).Select(i => (char)(i + 1)).ToArray());
        CreateEmptyFile(path);

        // Act
        await File.WriteAllTextAsync(path, toWrite, TestContext.Current.CancellationToken);

        // Assert
        ReadText(path).ShouldBe(toWrite);
    }

    [Theory]
    [InlineData(200, 100)]
    [InlineData(50_000, 40_000)]
    public async Task WriteAllTextAsync_ExistingFile_OverwritesIt(int linesSizeLength, int overwriteLinesLength)
    {
        // Arrange
        var path = GetTestFilePath();
        var overwriteLines = new string('b', overwriteLinesLength);
        WriteText(path, new string('c', linesSizeLength));

        // Act
        await File.WriteAllTextAsync(path, overwriteLines, TestContext.Current.CancellationToken);

        // Assert
        ReadText(path).ShouldBe(overwriteLines);
    }

    [Fact]
    public async Task WriteAllTextAsync_FileOpen_ThrowsIOException()
    {
        // Arrange
        var path = GetTestFilePath();
        using var open = File.Create(path);

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await File.WriteAllTextAsync(path, new string('c', 200), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WriteAllTextAsync_ReadOnlyFile_ThrowsUnauthorizedAccess()
    {
        // Arrange
        var path = GetTestFilePath();
        CreateEmptyFile(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        try
        {
            // Act & Assert
            await Should.ThrowAsync<UnauthorizedAccessException>(async () => await File.WriteAllTextAsync(path, "text", TestContext.Current.CancellationToken));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task WriteAllTextAsync_Text_WritesUtf8WithoutBom()
    {
        // Arrange
        var path = GetTestFilePath();

        // Act
        await File.WriteAllTextAsync(path, "zażółć", TestContext.Current.CancellationToken);

        // Assert
        ReadBytes(path).ShouldBe(new UTF8Encoding(false).GetBytes("zażółć"));
    }

    [Fact]
    public async Task WriteAllTextAsync_CancelledToken_ReturnsACancelledTask()
    {
        // Act
        var task = File.WriteAllTextAsync(GetTestFilePath(), "text", new CancellationToken(true));

        // Assert
        task.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<TaskCanceledException>(() => task);
    }
}
