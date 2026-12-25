// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllTextAsync.cs
// .NET's tests of File.WriteAllTextAsync(string, string?, CancellationToken), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/ReadWriteAllTextAsync.cs: NullParametersAsync,
// NonExistentPathAsync, NullContent_CreatesFileAsync, EmptyStringContent_CreatesFileAsync, InvalidParametersAsync, ValidWriteAsync,
// AppendOrOverwriteAsync, OpenFile_ThrowsIOExceptionAsync, WriteToReadOnlyFileAsync, and for the overload with an encoding
// OutputIsTheSameAsForStreamWriterAsync, NullEncodingAsync and the encoding rows of AlreadyCanceledAsync). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using System.Text;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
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

    public static TheoryData<string, Encoding> TextWithEncodings => new()
    {
        { "Hello", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true) },
        { "Hello", new UnicodeEncoding(bigEndian: false, byteOrderMark: true) },
        { "zażółć", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) },
        { "", Encoding.UTF8 },
    };

    [Theory]
    [MemberData(nameof(TextWithEncodings))]
    public async Task WriteAllTextAsync_Encoding_WritesWhatStreamWriterWrites(string content, Encoding encoding)
    {
        // Arrange
        var path = GetTestFilePath();
        var expectedPath = GetTestFilePath();
        using (var writer = new StreamWriter(expectedPath, false, encoding))
            await writer.WriteAsync(content);

        // Act
        await File.WriteAllTextAsync(path, content, encoding, TestContext.Current.CancellationToken);

        // Assert
        ReadBytes(path).ShouldBe(ReadBytes(expectedPath));
    }

    [Fact]
    public async Task WriteAllTextAsync_NullEncoding_ThrowsArgumentNullException()
    {
        // Act
        var exception = await Should.ThrowAsync<ArgumentNullException>(async () => await File.WriteAllTextAsync(GetTestFilePath(), "Text", null!, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("encoding");
    }

    [Fact]
    public async Task WriteAllTextAsync_EncodingCancelledToken_ReturnsACancelledTask()
    {
        // Act
        var task = File.WriteAllTextAsync(GetTestFilePath(), "", Encoding.UTF8, new CancellationToken(true));

        // Assert
        task.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<TaskCanceledException>(() => task);
    }
}
