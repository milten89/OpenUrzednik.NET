using OpenUrzednik.Core;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Fact]
    public async Task FindAsync_DayFound_UnmapsItWhenTheDirectoryIsDisposed()
    {
        // Arrange
        OpenUrzednikResult<WhiteListFlatFileMatch> result;
        using (var days = CreateDays())
        {
            using var day = await MinistryAsync();
            (await days.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();

            // Act: the first lookup maps the day; the end of the block disposes the directory.
            result = await days.FindAsync(MinistryDay, [default], Token);
        }

        // Assert: the lookup gave back every reference it took, so the directory's Dispose unmapped the day.
        result.Value.ShouldBe(WhiteListFlatFileMatch.None);
        MappedFiles.ShouldBeReleased(MinistryPath);
    }
}
