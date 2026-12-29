using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    // A decoded day in the directory, with its lists.
    private static async Task<(WhiteListFlatFileDay Day, byte[][] Active, byte[][] Exempt)> DayAsync(TempDirectory directory, Faker faker,
        int active = 5, int exempt = 3)
    {
        var activeHashes = SortedHashes(faker, active);
        var exemptHashes = SortedHashes(faker, exempt);
        var path = directory.File("day.bin");
        BinaryDayInfo info = await DecodeAsync(MinistryJson(activeHashes, exemptHashes, header: Header(rounds: "\"4321\"")), path);
        return (new WhiteListFlatFileDay(path, info), activeHashes, exemptHashes);
    }
}
