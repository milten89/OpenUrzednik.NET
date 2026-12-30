using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The file of the lookups that read with file reads: every range is checked against the file's length, and the file is open as long as
// the lookup holds it.
public sealed class PositionedFileTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Open_File_ReadsItsBytes()
    {
        // Arrange
        var path = File([1, 2, 3, 4, 5]);
        var buffer = new byte[5];

        // Act
        using var file = PositionedFile.Open(path, 1)!;
        file.ReadExactly(0, buffer, 5);

        // Assert
        file.Length.ShouldBe(5);
        file.LastWriteTimeUtc.ShouldBe(System.IO.File.GetLastWriteTimeUtc(path));
        buffer.ShouldBe([1, 2, 3, 4, 5]);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void Open_FileNotShorterThanTheMinimum_OpensIt(int length)
    {
        // Arrange
        var path = File(new byte[length]);

        // Act
        using var file = PositionedFile.Open(path, 5);

        // Assert
        file.ShouldNotBeNull().Length.ShouldBe(length);
    }

    [Fact]
    public void Open_FileShorterThanTheMinimum_ReturnsNullAndClosesIt()
    {
        // Arrange
        var path = File([1, 2, 3, 4]);

        // Act
        using var file = PositionedFile.Open(path, 5);

        // Assert
        file.ShouldBeNull();
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public void Open_File_HoldsItUntilDisposed()
    {
        // Arrange
        var path = File([1, 2, 3]);

        // Act
        using (PositionedFile.Open(path, 1)!)
        {
            // Assert
            MappedFiles.ShouldBeHeld(path);
        }

        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public void Open_MissingFile_ThrowsFileNotFoundException()
    {
        // Act & Assert
        Should.Throw<FileNotFoundException>(() => PositionedFile.Open(_directory.File("missing.bin"), 1));
    }

    [Fact]
    public void Open_File_LetsTheFileBeRenamedAndReadByOthers()
    {
        // Arrange
        var path = File([1, 2, 3]);
        using var file = PositionedFile.Open(path, 1)!;
        var buffer = new byte[3];

        // Act
        var others = System.IO.File.ReadAllBytes(path);
        System.IO.File.Move(path, _directory.File("renamed.bin"));
        file.ReadExactly(0, buffer, 3);

        // Assert
        others.ShouldBe([1, 2, 3]);
        buffer.ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void ReadExactly_RangeInsideTheFile_ReadsItAtTheBuffersStart()
    {
        // Arrange
        using var file = PositionedFile.Open(File([1, 2, 3, 4, 5]), 1)!;
        var buffer = new byte[] { 9, 9, 9, 9, 9 };

        // Act
        file.ReadExactly(1, buffer, 3);

        // Assert: bytes 1 to 3 of the file, nothing past the count.
        buffer.ShouldBe([2, 3, 4, 9, 9]);
    }

    [Fact]
    public void ReadExactly_EmptyRangeAtTheEnd_ReadsNothing()
    {
        // Arrange
        using var file = PositionedFile.Open(File([1, 2, 3]), 1)!;
        var buffer = new byte[] { 9 };

        // Act
        file.ReadExactly(3, buffer, 0);

        // Assert
        buffer.ShouldBe([9]);
    }

    [Theory]
    [InlineData(-1, 1, 5)]
    [InlineData(0, -1, 5)]
    [InlineData(0, 6, 8)]
    [InlineData(1, 5, 8)]
    [InlineData(5, 1, 8)]
    [InlineData(6, 0, 8)]
    [InlineData(long.MaxValue, 1, 8)]
    [InlineData(long.MinValue, 0, 8)]
    [InlineData(0, 5, 4)]
    public void ReadExactly_RangeOutsideTheFileOrTheBuffer_ThrowsArgumentOutOfRangeException(long offset, int count, int bufferLength)
    {
        // Arrange
        using var file = PositionedFile.Open(File([1, 2, 3, 4, 5]), 1)!;
        var buffer = new byte[bufferLength];

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => file.ReadExactly(offset, buffer, count));
    }

    [Fact]
    public void ReadExactly_RangeIntoTheMiddleOfTheBuffer_ReadsItAtTheStart()
    {
        // Arrange
        using var file = PositionedFile.Open(File([1, 2, 3, 4, 5]), 1)!;
        var buffer = new byte[] { 9, 9, 9, 9, 9, 9 };

        // Act
        file.ReadExactly(1, buffer, 2, 3);

        // Assert
        buffer.ShouldBe([9, 9, 2, 3, 4, 9]);
    }

    [Fact]
    public void ReadExactly_RangeEndingWhereTheBufferEnds_ReadsIt()
    {
        // Arrange
        using var file = PositionedFile.Open(File([1, 2, 3, 4, 5]), 1)!;
        var buffer = new byte[4];

        // Act
        file.ReadExactly(2, buffer, 1, 3);

        // Assert
        buffer.ShouldBe([0, 3, 4, 5]);
    }

    [Theory]
    [InlineData(0, -1, 1, 6, "start")]
    [InlineData(0, 0, -1, 6, "start")]
    [InlineData(0, 4, 3, 6, "start")]
    [InlineData(0, 7, 0, 6, "start")]
    [InlineData(-1, 0, 1, 6, "offset")]
    [InlineData(5, 0, 1, 6, "offset")]
    public void ReadExactly_RangeOutsideTheBufferOrTheFile_ThrowsArgumentOutOfRangeExceptionNamingTheArgument(long offset, int start, int count,
        int bufferLength, string argument)
    {
        // Arrange
        using var file = PositionedFile.Open(File([1, 2, 3, 4, 5]), 1)!;
        var buffer = new byte[bufferLength];

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => file.ReadExactly(offset, buffer, start, count)).ParamName.ShouldBe(argument);
    }

    [Fact]
    public void ReadExactly_FileShorterThanItWasOpened_ThrowsEndOfStreamException()
    {
        // Arrange: the file is opened sharing writes, so it can shrink on every system (#503); with the production open, Windows refuses
        // the writer. The range starts inside the buffer and the file and ends past the new end, so the first read is short and the next
        // one continues after it, at an offset, buffer position and count that depend on the bytes already read.
        var path = File([1, 2, 3, 4, 5, 6, 7, 8]);
        using var file = PositionedFile.Open(path, 1, static newPath =>
            new FileStream(newPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess))!;
        using (var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            other.SetLength(5);
        var buffer = new byte[8];

        // Act & Assert
        Should.Throw<EndOfStreamException>(() => file.ReadExactly(2, buffer, 1, 6));
        buffer.ShouldBe([0, 3, 4, 5, 0, 0, 0, 0]);
        file.ReadExactly(0, buffer, 5);
        buffer.AsSpan(0, 5).ToArray().ShouldBe([1, 2, 3, 4, 5]);
    }

    [Fact]
    public void ReadExactly_ManyThreads_EachReadsItsOwnRange()
    {
        // Arrange: a byte per offset, so a read at another position is seen.
        var bytes = Enumerable.Range(0, 4096).Select(i => (byte)(i % 251)).ToArray();
        using var file = PositionedFile.Open(File(bytes), 1)!;

        // Act
        var wrong = 0;
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = TestContext.Current.CancellationToken }, worker =>
        {
            var buffer = new byte[64];
            for (var round = 0; round < 200; round++)
            {
                var offset = ((worker * 7) + (round * 13)) % (bytes.Length - buffer.Length);
                file.ReadExactly(offset, buffer, buffer.Length);
                if (!buffer.AsSpan().SequenceEqual(bytes.AsSpan(offset, buffer.Length)))
                    Interlocked.Increment(ref wrong);
            }
        });

        // Assert
        wrong.ShouldBe(0);
    }

    [Fact]
    public void Dispose_Twice_ClosesOnce()
    {
        // Arrange
        var path = File([1]);

        // Act: once here, once by the using.
        using (var file = PositionedFile.Open(path, 1)!)
            file.Dispose();

        // Assert
        MappedFiles.ShouldBeReleased(path);
    }

    private string File(byte[] bytes)
    {
        var path = _directory.File(Guid.NewGuid().ToString("N") + ".bin");
        System.IO.File.WriteAllBytes(path, bytes);
        return path;
    }
}
