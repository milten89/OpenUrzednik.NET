// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/Move.cs
// .NET's tests of File.Move(string, string, bool), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/File/Move.cs: NullPath, EmptyPath, NonExistentPath, BasicMove,
// MoveNonEmptyFile, BasicMoveWithOverwriteFileExists, BasicMoveWithOverwriteFileDoesNotExist, BasicMoveWithoutOverwriteFileDoesNotExist
// and MoveOntoExistingFileNoOverwrite). On net472 they run src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/FilePolyfills.cs, on .NET
// the BCL's member.
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class FilePolyfillsTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_NullPath_ThrowsArgumentNullException(bool overwrite)
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => File.Move(null!, ".", overwrite));
        Should.Throw<ArgumentNullException>(() => File.Move(".", null!, overwrite));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_EmptyPath_ThrowsArgumentException(bool overwrite)
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => File.Move(string.Empty, ".", overwrite));
        Should.Throw<ArgumentException>(() => File.Move(".", string.Empty, overwrite));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_NonExistentPath_ThrowsNotFound(bool overwrite)
    {
        // Arrange
        using var directory = new TempDirectory();
        var testFile = directory.File("file");
        File.Create(testFile).Dispose();

        // Act & Assert
        Should.Throw<FileNotFoundException>(() => File.Move(directory.File("missing"), testFile, overwrite));
        Should.Throw<DirectoryNotFoundException>(() => File.Move(testFile, Path.Join(directory.FullPath, "missing", "file"), overwrite));
        Should.Throw<FileNotFoundException>(() => File.Move(Path.Join(directory.FullPath, "missing", "file"), testFile, overwrite));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_DestinationDoesNotExist_MovesTheFile(bool overwrite)
    {
        // Arrange
        using var directory = new TempDirectory();
        var srcPath = directory.File("source");
        var destPath = directory.File("destination");
        byte[] srcContents = [1, 2, 3, 4, 5];
        File.WriteAllBytes(srcPath, srcContents);

        // Act
        File.Move(srcPath, destPath, overwrite);

        // Assert
        File.Exists(srcPath).ShouldBeFalse();
        File.ReadAllBytes(destPath).ShouldBe(srcContents);
    }

    [Fact]
    public void Move_NonEmptyFile_KeepsTheText()
    {
        // Arrange
        using var directory = new TempDirectory();
        var srcPath = directory.File("source");
        var destPath = directory.File("destination");
        File.WriteAllText(srcPath, "testing\nwrite\n");

        // Act
        File.Move(srcPath, destPath, overwrite: false);

        // Assert
        File.Exists(srcPath).ShouldBeFalse();
        File.ReadAllText(destPath).ShouldBe("testing\nwrite\n");
    }

    [Fact]
    public void Move_OverwriteExistingFile_ReplacesIt()
    {
        // Arrange
        using var directory = new TempDirectory();
        var srcPath = directory.File("source");
        var destPath = directory.File("destination");
        byte[] srcContents = [1, 2, 3, 4, 5];
        File.WriteAllBytes(srcPath, srcContents);
        File.WriteAllBytes(destPath, [6, 7, 8, 9, 10]);

        // Act
        File.Move(srcPath, destPath, overwrite: true);

        // Assert
        File.Exists(srcPath).ShouldBeFalse();
        File.ReadAllBytes(destPath).ShouldBe(srcContents);
    }

    [Fact]
    public void Move_ExistingFileNoOverwrite_ThrowsIOExceptionAndKeepsBoth()
    {
        // Arrange
        using var directory = new TempDirectory();
        var srcPath = directory.File("source");
        var destPath = directory.File("destination");
        byte[] destContents = [6, 7, 8, 9, 10];
        File.WriteAllBytes(srcPath, [1, 2, 3, 4, 5]);
        File.WriteAllBytes(destPath, destContents);

        // Act & Assert
        Should.Throw<IOException>(() => File.Move(srcPath, destPath, overwrite: false));
        File.Exists(srcPath).ShouldBeTrue();
        File.ReadAllBytes(destPath).ShouldBe(destContents);
    }
}
