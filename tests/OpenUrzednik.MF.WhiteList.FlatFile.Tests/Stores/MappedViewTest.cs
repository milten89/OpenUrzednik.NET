using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The package's only pointer code: every range is checked against the file's length before a span is made.
public sealed class MappedViewTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Open_File_MapsItsBytes()
    {
        // Arrange
        var path = File([1, 2, 3, 4, 5]);

        // Act
        using var view = MappedView.Open(path, 1)!;

        // Assert
        view.Length.ShouldBe(5);
        view.Read(0, 5).ToArray().ShouldBe([1, 2, 3, 4, 5]);
        view.Read(1, 3).ToArray().ShouldBe([2, 3, 4]);
        view.Read(5, 0).ToArray().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void Open_FileNotShorterThanTheMinimum_MapsIt(int length)
    {
        // Arrange
        var path = File(new byte[length]);

        // Act
        using var view = MappedView.Open(path, 5);

        // Assert
        view.ShouldNotBeNull().Length.ShouldBe(length);
    }

    [Fact]
    public void Open_FileShorterThanTheMinimum_ReturnsNullAndClosesIt()
    {
        // Arrange
        var path = File([1, 2, 3, 4]);

        // Act
        using var view = MappedView.Open(path, 5);

        // Assert
        view.ShouldBeNull();
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public void Open_File_HoldsItUntilDisposed()
    {
        // Arrange
        var path = File([1, 2, 3]);

        // Act
        using (MappedView.Open(path, 1)!)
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
        Should.Throw<FileNotFoundException>(() => MappedView.Open(_directory.File("missing.bin"), 1));
    }

    [Fact]
    public void Open_Mapped_LetsTheFileBeRenamed()
    {
        // Arrange
        var path = File([1, 2, 3]);
        using var view = MappedView.Open(path, 1)!;

        // Act
        System.IO.File.Move(path, _directory.File("renamed.bin"));

        // Assert
        view.Read(0, 3).ToArray().ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Open_Mapped_LetsOthersReadTheFile()
    {
        // Arrange
        var path = File([1, 2, 3]);
        using var view = MappedView.Open(path, 1)!;

        // Act
        var bytes = System.IO.File.ReadAllBytes(path);

        // Assert
        bytes.ShouldBe([1, 2, 3]);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(0, 6)]
    [InlineData(1, 5)]
    [InlineData(5, 1)]
    [InlineData(6, 0)]
    [InlineData(long.MaxValue, 1)]
    [InlineData(long.MinValue, 0)]
    public void Read_RangeOutsideTheFile_ThrowsArgumentOutOfRangeException(long offset, int length)
    {
        // Arrange
        using var view = MappedView.Open(File([1, 2, 3, 4, 5]), 1)!;

        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => view.Read(offset, length).ToArray());
    }

    [Fact]
    public void OpenRead_Mapped_ReadsTheWholeFileAndNoMore()
    {
        // Arrange: longer than a page would round it to on neither system, so the stream's length is the file's.
        using var view = MappedView.Open(File([1, 2, 3, 4, 5]), 1)!;
        var bytes = new byte[8];

        // Act
        using var stream = view.OpenRead();
        var read = stream.Read(bytes, 0, bytes.Length);

        // Assert
        (stream.CanRead, stream.CanWrite, stream.Length).ShouldBe((true, false, 5L));
        read.ShouldBe(5);
        bytes.ShouldBe(new byte[] { 1, 2, 3, 4, 5, 0, 0, 0 });
    }

    [Fact]
    public void Dispose_Twice_UnmapsOnce()
    {
        // Arrange
        var path = File([1]);

        // Act: once here, once by the using.
        using (var view = MappedView.Open(path, 1)!)
            view.Dispose();

        // Assert: unmapped and closed.
        MappedFiles.ShouldBeReleased(path);
    }

    private string File(byte[] bytes)
    {
        var path = _directory.File(Guid.NewGuid().ToString("N") + ".bin");
        System.IO.File.WriteAllBytes(path, bytes);
        return path;
    }
}
