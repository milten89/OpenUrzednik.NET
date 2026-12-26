using System.Diagnostics.CodeAnalysis;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

public class WhiteListFlatFileArchiveContentTest
{
    [Fact]
    public void MinistryArchive_Stream_HoldsItAsTheMinistryArchive()
    {
        // Arrange
        using var stream = new MemoryStream();

        // Act
        using var content = WhiteListFlatFileArchiveContent.MinistryArchive(stream);

        // Assert
        content.Kind.ShouldBe(WhiteListFlatFileArchiveKind.MinistryArchive);
        content.Stream.ShouldBeSameAs(stream);
    }

    [Fact]
    public void Binary_Stream_HoldsItAsTheBinaryDayFile()
    {
        // Arrange
        using var stream = new MemoryStream();

        // Act
        using var content = WhiteListFlatFileArchiveContent.Binary(stream);

        // Assert
        content.Kind.ShouldBe(WhiteListFlatFileArchiveKind.Binary);
        content.Stream.ShouldBeSameAs(stream);
    }

    [Fact]
    public void MinistryArchive_Null_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => WhiteListFlatFileArchiveContent.MinistryArchive(null!)).ParamName.ShouldBe("archive");
    }

    [Fact]
    public void Binary_Null_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => WhiteListFlatFileArchiveContent.Binary(null!)).ParamName.ShouldBe("file");
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The explicit Dispose is the step the test checks.")]
    public void Dispose_Always_DisposesTheStream()
    {
        // Arrange
        using var stream = new TrickleStream([], 1);
        var content = WhiteListFlatFileArchiveContent.Binary(stream);

        // Act
        content.Dispose();

        // Assert
        stream.Disposed.ShouldBeTrue();
    }

    [Fact]
    public void Kind_Values_StartAtOne()
    {
        // Act & Assert
        ((int)WhiteListFlatFileArchiveKind.MinistryArchive).ShouldBe(1);
        ((int)WhiteListFlatFileArchiveKind.Binary).ShouldBe(2);
    }
}
