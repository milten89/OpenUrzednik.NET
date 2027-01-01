using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using SharpCompress.Common;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ArchiveDecoderTest
{
    private const string EntriesMessage = "The flat file's archive doesn't hold exactly the day's JSON and its .sha512sum.";
    private const string NoStartHeaderMessage = "The flat file's archive has no valid 7z start header.";
    private const string UnreadableMessage = "The flat file's archive can't be read.";

    // What SharpCompress throws on a damaged archive, besides its own exceptions (the decoder's catch clauses).
    private static readonly Type[] PinnedExceptions =
    [
        typeof(IndexOutOfRangeException),
        typeof(NotSupportedException),
        typeof(NullReferenceException),
        typeof(OverflowException),
        typeof(ArgumentNullException),
    ];

    [Fact]
    public async Task DecodeAsync_MinistryLayout_DecodesTheTestDay()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("valid.7z"), directory);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_ChecksumBeforeTheJson_DecodesTheTestDay()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("checksum-first.7z"), directory);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_DefaultSettings_DecodesTheTestDay()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day, TestContext.Current.CancellationToken);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_StreamAtItsEnd_ReadsFromTheStartAndLeavesItOpen()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        archive.Position = archive.Length;

        // Act
        var result = await ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day, new DecoderSettings(),
            TestContext.Current.CancellationToken);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
        archive.CanRead.ShouldBeTrue();
    }

    [Fact]
    public async Task DecodeAsync_JsonAtTheLimit_DecodesTheTestDay()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("valid.7z"), directory, new DecoderSettings { MaxLength = ArchiveFixtures.JsonLength });

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_JsonOverTheLimit_ReturnsSerializationError()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("valid.7z"), directory, new DecoderSettings { MaxLength = ArchiveFixtures.JsonLength - 1 });

        // Assert
        ShouldFailToRead(result, directory, "The flat file's JSON is longer than the limit.");
    }

    [Fact]
    public async Task DecodeAsync_ChecksumOfTheLimitLength_DecodesTheTestDay()
    {
        // Arrange: the checksum line padded to 1,024 bytes.
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("checksum-1024.7z"), directory);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_ChecksumOverTheLimit_ReturnsChecksumInvalid()
    {
        // Arrange: 1,025 bytes.
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("checksum-1025.7z"), directory);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumInvalidError>(result, directory).Message
            .ShouldBe("The flat file's .sha512sum entry is longer than the limit.");
    }

    [Theory]
    [InlineData("checksum-wrong.7z")]
    [InlineData("checksum-first-wrong.7z")]
    public async Task DecodeAsync_WrongChecksum_ReturnsChecksumMismatchAndDeletesTheDay(string fixture)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory);

        // Assert
        var error = ShouldFailWith<WhiteListFlatFileChecksumMismatchError>(result, directory);
        error.Message.ShouldBe("The flat file's JSON doesn't match the checksum in its .sha512sum entry.");
        error.Algorithm.ShouldBe("SHA-512");
        error.Expected.ShouldBe(ArchiveFixtures.WrongSha512);
        error.Actual.ShouldBe(ArchiveFixtures.JsonSha512);
    }

    [Fact]
    public async Task DecodeAsync_NoChecksumEntry_ReturnsChecksumMissing()
    {
        // Arrange: 7-Zip doesn't pack the file list of one entry (packing wouldn't make it smaller), so this archive is of another
        // layout; the options that accept it reach the entries' check.
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("checksum-missing.7z"), directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumMissingError>(result, directory).Message.ShouldBe("The flat file's archive has no .sha512sum entry.");
        refusals.ShouldBe([SevenZipPackedHeader.PlainMessage, SevenZipPackedHeader.PlainMessage]);
    }

    [Theory]
    [InlineData("checksum-malformed.7z")]   // "not a checksum"
    [InlineData("checksum-empty.7z")]
    public async Task DecodeAsync_ChecksumEntryWithoutAChecksum_ReturnsChecksumInvalidAndDeletesTheDay(string fixture)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumInvalidError>(result, directory).Message
            .ShouldBe("The flat file's .sha512sum entry holds no SHA-512 checksum.");
    }

    [Fact]
    public async Task DecodeAsync_ChecksumWithoutAChecksumBeforeTheJson_ReturnsChecksumInvalidWithoutDecoding()
    {
        // Arrange: the day file would be opened only when the JSON is decoded.
        using var directory = new TempDirectory();
        var opened = false;
        var settings = new DecoderSettings
        {
            WrapFile = file =>
            {
                opened = true;
                return file;
            },
        };

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("checksum-first-malformed.7z"), directory, settings);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumInvalidError>(result, directory);
        opened.ShouldBeFalse();
    }

    [Fact]
    public async Task DecodeAsync_OutputFileExists_ThrowsAndKeepsIt()
    {
        // Arrange: a file the decoder didn't write.
        using var directory = new TempDirectory();
        await File.WriteAllTextAsync(directory.File("day.bin"), "someone else's", TestContext.Current.CancellationToken);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        await Should.ThrowAsync<IOException>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            TestContext.Current.CancellationToken));

        // Assert
        (await File.ReadAllTextAsync(directory.File("day.bin"), TestContext.Current.CancellationToken)).ShouldBe("someone else's");
    }

    [Theory]
    [InlineData("unsorted.7z")]
    [InlineData("duplicate.7z")]
    public async Task DecodeAsync_ListOutOfOrder_ReturnsNotSorted(string fixture)
    {
        // Arrange: the second active hash is lower than the first, or equal to it.
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory);

        // Assert
        var error = ShouldFailWith<WhiteListFlatFileNotSortedError>(result, directory);
        error.List.ShouldBe(WhiteListFlatFileList.Active);
        error.Index.ShouldBe(1);
    }

    [Fact]
    public async Task DecodeAsync_MalformedJson_ReturnsSerializationError()
    {
        // Arrange: the JSON cut after 1,000 bytes, with its checksum.
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("malformed-json.7z"), directory);

        // Assert
        ShouldFailToRead(result, directory, "The flat file's JSON can't be read.");
    }

    [Fact]
    public async Task DecodeAsync_AnotherDaysArchive_ReturnsDateMismatch()
    {
        // Arrange: entries named 20191122.json and 20191122.json.sha512sum.
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("another-day.7z"), directory);

        // Assert
        var error = ShouldFailWith<WhiteListFlatFileDateMismatchError>(result, directory);
        error.Message.ShouldBe("The flat file's archive holds another day than the one requested.");
        error.ExpectedDate.ShouldBe(new DateTime(2019, 11, 21));
        error.ActualDate.ShouldBe(new DateTime(2019, 11, 22));
    }

    [Theory]
    [InlineData("extra-entry.7z")]          // a third entry
    [InlineData("two-json.7z")]             // 20191121.json and 20191121.json.json
    [InlineData("wrong-names.7z")]          // 20191121.text and its .sha512sum
    [InlineData("only-other.7z")]           // readme.txt alone, in a file list 7-Zip doesn't pack: accepted as another layout
    [InlineData("invalid-date-name.7z")]    // 20191321.json
    [InlineData("long-name.7z")]            // 020191121.json
    public async Task DecodeAsync_OtherEntries_ReturnsSerializationError(string fixture)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory, otherLayout: static _ => { });

        // Assert
        ShouldFailToRead(result, directory, EntriesMessage).Exception.ShouldBeNull();
    }

    [Fact]
    public async Task DecodeAsync_ArchiveOverTheLimit_ReturnsSerializationError()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var archive = new ZeroStream(FlatFileLimits.MaxArchiveLength + 1);

        // Act
        var result = await DecodeAsync(archive, directory);

        // Assert
        ShouldFailToRead(result, directory, "The flat file's archive is longer than the limit.");
    }

    [Fact]
    public async Task DecodeAsync_ArchiveAtTheLimit_ChecksItsStartHeader()
    {
        // Arrange: 1 GiB of zeros.
        using var directory = new TempDirectory();
        using var archive = new ZeroStream(FlatFileLimits.MaxArchiveLength);

        // Act
        var result = await DecodeAsync(archive, directory);

        // Assert
        ShouldFailToRead(result, directory, NoStartHeaderMessage);
    }

    [Fact]
    public async Task DecodeAsync_ShorterThanAStartHeader_ReturnsSerializationError()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("valid.7z").AsSpan(0, SevenZipStartHeader.Length - 1).ToArray(), directory);

        // Assert
        ShouldFailToRead(result, directory, "The flat file's archive is shorter than a 7z start header.");
    }

    [Fact]
    public async Task DecodeAsync_NotA7zArchive_ReturnsSerializationError()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(System.Text.Encoding.UTF8.GetBytes("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20191121\"}}"), directory);

        // Assert
        ShouldFailToRead(result, directory, NoStartHeaderMessage);
    }

    [Fact]
    public async Task DecodeAsync_PackedFileListOverTheLimit_ReturnsSerializationError()
    {
        // Arrange: valid.7z's packed header declaring 1 MiB + 1 unpacked, with valid CRCs.
        var valid = ArchiveFixtures.Bytes("valid.7z");
        var header = ArchiveFixtures.NextHeader(valid);
        byte[] changed = [.. header.AsSpan(0, 24), .. SevenZipPackedHeaderTest.Encode(SevenZipPackedHeader.MaxUnpackSize + 1), .. header.AsSpan(26)];
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.WithNextHeader(valid, changed), directory);

        // Assert
        ShouldFailToRead(result, directory, SevenZipPackedHeader.TooLargeMessage);
    }

    [Fact]
    public async Task DecodeAsync_PackedFileListOfAnotherLayout_ReturnsSerializationError()
    {
        // Arrange: two folders.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        archive[ArchiveFixtures.NextHeaderStart(archive) + 10] = 0x02;
        ArchiveFixtures.FixCrcs(archive);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(archive, directory);

        // Assert
        ShouldFailToRead(result, directory, SevenZipPackedHeader.InvalidMessage);
    }

    [Fact]
    public async Task DecodeAsync_Truncated_ReturnsSerializationError()
    {
        // Arrange: every length from the start header to one byte short; the next header, at the end, is cut off each time.
        var archive = ArchiveFixtures.Bytes("valid.7z");

        for (var length = SevenZipStartHeader.Length; length < archive.Length; length++)
        {
            using var directory = new TempDirectory();

            // Act: the start header's check, before any pipeline starts, so the single stream is enough.
            var result = await DecodeAsync(archive.AsSpan(0, length).ToArray(), directory, pipelines: []);

            // Assert
            ShouldFailToRead(result, directory, NoStartHeaderMessage);
        }
    }

    [Fact]
    public async Task DecodeAsync_DamagedData_ReturnsSharpCompressException()
    {
        // Arrange: a bit of the LZMA data flipped (found by the fuzz test); the decoder's own data check fails.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        archive[568] ^= 0x01;
        using var directory = new TempDirectory();

        // Act: with the production block size the producer's first read covers the whole test JSON, as the decoder's own read does.
        var result = await DecodeAsync(archive, directory, pipelines: [DefaultPipeline]);

        // Assert
        ShouldFailToRead(result, directory, UnreadableMessage).Exception.ShouldBeAssignableTo<SharpCompressException>();
    }

    [Theory]
    [InlineData(1714, "'20191121.json'")]           // the JSON's CRC, the first in the file list's kSubStreamsInfo
    [InlineData(1718, "'20191121.json.sha512sum'")] // the .sha512sum's CRC, after it
    public async Task DecodeAsync_EntryCrcMismatch_ReturnsSharpCompressException(int position, string entry)
    {
        // Arrange: a bit of an entry's CRC in plain-header.7z's unpacked file list flipped, with valid header CRCs: the entry's data
        // decodes unchanged, and SharpCompress (0.51.0, ReaderOptions.CheckCrc on by default) checks the CRC when the entry has been
        // read to its end. The .sha512sum comes after the JSON, so the day decoded from the JSON isn't kept. 7-Zip doesn't pack the
        // file list of this archive, so it is of another layout (#576): the options that accept it reach SharpCompress.
        var archive = ArchiveFixtures.Bytes("plain-header.7z");
        archive[position] ^= 0x01;
        ArchiveFixtures.FixCrcs(archive);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(archive, directory, otherLayout: static _ => { });

        // Assert
        var exception = ShouldFailToRead(result, directory, UnreadableMessage).Exception.ShouldBeOfType<InvalidFormatException>();
        exception.Message.ShouldStartWith("CRC mismatch for entry " + entry);
    }

    [Fact]
    public async Task DecodeAsync_DamagedDataInSmallBlocks_ReturnsASerializationErrorOnEveryPath()
    {
        // Arrange: the same damage. A producer that reads 64 bytes at a time hands the decoder the bytes before the damage, so the
        // error may be the JSON's (the LZMA data is garbage from the flipped bit on) instead of SharpCompress's: a damaged archive is
        // a SerializationError and leaves no file either way.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        archive[568] ^= 0x01;
        using var directory = new TempDirectory();
        using var stream = new MemoryStream(archive);

        // Act
        var result = await DecodeOneAsync(stream, directory, SmallPipeline);

        // Assert
        result.IsFailure.ShouldBeTrue();
        directory.Files().ShouldBeEmpty();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
    }

    // The damage the fuzz test found, the exception SharpCompress throws on it (0.51.0 reports three as its own InvalidFormatException,
    // #626) and the layout rule it breaks (#576).
    private static readonly (string Fixture, string Changes, Type Exception, string Refusal)[] DamagedHeaderCases =
    [
        ("valid.7z", "1812^2", typeof(NotSupportedException), SevenZipPackedHeader.MethodMessage),                  // packed header's coder id: DecoderRegistry
        ("plain-header.7z", "1686=8 1719=118", typeof(InvalidFormatException), SevenZipPackedHeader.PlainMessage),  // file list (0.50.12: NullReferenceException)
        ("plain-header.7z", "1819=191", typeof(InvalidFormatException), SevenZipPackedHeader.PlainMessage),  // file times (0.50.12: OverflowException)
        ("plain-header.7z", "1698^32", typeof(InvalidFormatException), SevenZipPackedHeader.PlainMessage),  // coder properties (0.50.12: ArgumentNullException)
    ];

    public static TheoryData<string, string, Type, string> DamagedHeaders => new(DamagedHeaderCases);

    public static TheoryData<string, string, string> DamagedHeaderRefusals
        => new(DamagedHeaderCases.Select(static damage => (damage.Fixture, damage.Changes, damage.Refusal)));

    [Theory]
    [MemberData(nameof(DamagedHeaderRefusals))]
    public async Task DecodeAsync_DamagedHeader_IsRefusedBeforeSharpCompressReadsIt(string fixture, string changes, string refusal)
    {
        // Arrange: the pinned damage below; a layout the ministry's archive doesn't have, so SharpCompress never parses it (#576).
        var archive = Damaged(fixture, changes);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(archive, directory);

        // Assert
        ShouldFailToRead(result, directory, refusal).Exception.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(DamagedHeaders))]
    public async Task DecodeAsync_DamagedHeader_ReturnsPinnedException(string fixture, string changes, Type exception, string refusal)
    {
        // Arrange: accepted as another layout, so SharpCompress parses it and throws what the fuzz test found.
        var archive = Damaged(fixture, changes);
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(archive, directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailToRead(result, directory, UnreadableMessage).Exception.ShouldBeOfType(exception);
        refusals.ShouldBe([refusal, refusal]);
    }

    // Bytes of the next header set (=) or flipped (^), as the fuzz test found them on SharpCompress 0.50.12, with valid CRCs, so SharpCompress parses them.
    private static byte[] Damaged(string fixture, string changes)
    {
        var archive = ArchiveFixtures.Bytes(fixture);
        foreach (var change in changes.Split(' '))
        {
            var parts = change.Split('=', '^');
            var position = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
            var value = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            archive[position] = (byte)(change.Contains('=', StringComparison.Ordinal) ? value : archive[position] ^ value);
        }

        ArchiveFixtures.FixCrcs(archive);
        return archive;
    }

    [SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The task completes before the instance is disposed: the test awaits it, or it has already completed.")]
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The lambda's task completes before the using ends: the test awaits it first.")]
    public async Task DecodeAsync_RandomlyDamaged_ReturnsAnErrorOrThePinnedExceptions()
    {
        // Arrange: seeded fuzzing, as the exploration that found the pinned types: bits flipped anywhere after the start header, and
        // bytes of the file list changed and packed again (#576), with valid CRCs, so its layout check sees them. The second pair of
        // every four runs (half the runs, of both kinds) accepts other layouts (AcceptOtherArchiveLayouts), so the changed file lists
        // reach SharpCompress's parser too. Every run ends, in time, as a result: the day, or an error whose exception is
        // SharpCompress's own or a pinned type.
        var faker = new Faker().WithConstantSeed();
        var valid = ArchiveFixtures.Bytes("valid.7z");
        var plain = ArchiveFixtures.Bytes("plain-header.7z");
        var fileList = ArchiveFixtures.NextHeader(plain);

        for (var run = 0; run < 200; run++)
        {
            byte[] archive;
            if (run % 2 == 0)
            {
                archive = (byte[])valid.Clone();
                archive[faker.Random.Int(SevenZipStartHeader.Length, archive.Length - 1)] ^= (byte)(1 << faker.Random.Int(0, 7));
            }
            else
            {
                var changed = (byte[])fileList.Clone();
                changed[faker.Random.Int(0, changed.Length - 1)] = faker.Random.Byte();
                archive = ArchiveFixtures.WithPackedFileList(plain, changed);
            }

            // The single stream and the pipelined paths decode each damaged archive: the first error may differ (a pipelined decoder sees
            // the bytes before the damage), but each run ends as a result of the kinds above, in time.
            foreach (var pipeline in AllPaths)
            {
                using var directory = new TempDirectory();
                var stream = new MemoryStream(archive);
                using var scope = stream;

                // Act
                Action<string>? otherLayout = run % 4 >= 2 ? static _ => { } : null;
                var decode = Task.Run(() => DecodeOneAsync(stream, directory, pipeline, otherLayout: otherLayout), TestContext.Current.CancellationToken);
                (await Task.WhenAny(decode, Task.Delay(TimeSpan.FromSeconds(30), TimeProvider.System, TestContext.Current.CancellationToken))).ShouldBe(decode, Invariant($"run {run}"));
                var result = await decode;

                // Assert
                ShouldBeTheDayOrAKnownError(result, directory, Invariant($"run {run}, {(pipeline is null ? "single stream" : "pipelined")}"));
            }
        }
    }

    private static void ShouldBeTheDayOrAKnownError(OpenUrzednikResult<BinaryDayInfo> result, TempDirectory directory, string context)
    {
        if (result.IsSuccess)
        {
            result.Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
            return;
        }

        directory.Files().ShouldBeEmpty(context);
        var error = result.Errors.ShouldHaveSingleItem();
        if (error is SerializationError { Exception: { } exception } && exception is not SharpCompressException
            && exception is not System.Text.Json.JsonException)
        {
            PinnedExceptions.ShouldContain(exception.GetType(), context);
        }
        else
        {
            error.ShouldBeAssignableTo<OpenUrzednik.Core.Errors.OpenUrzednikError>();
            (error is SerializationError or IntegrityCheckFailedError).ShouldBeTrue(Invariant($"{context}: {error.GetType()}"));
        }
    }

    [Fact]
    public async Task DecodeAsync_CancelledWhileDecompressing_ThrowsWithoutReadingTheRest()
    {
        // Arrange: large-unsorted.7z packs 1 MB of JSON into several LZMA2 chunks (541 KB). The token is cancelled when SharpCompress
        // starts on the packed data (the file list at the end takes a few hundred bytes), so the JSON's first read throws.
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var archive = new CountingStream(ArchiveFixtures.Bytes("large-unsorted.7z"), source, cancelAt: 1_000);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            source.Token));

        // Assert: the rest of the entry isn't decompressed when it is disposed.
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        directory.Files().ShouldBeEmpty();
        archive.BytesRead.ShouldBeLessThan(archive.Length / 2);
    }

    [Fact]
    public async Task DecodeAsync_ErrorEarlyInALargeJson_ReturnsWithoutReadingTheRest()
    {
        // Arrange: the first two of 8,000 hashes are out of order.
        using var directory = new TempDirectory();
        using var archive = new CountingStream(ArchiveFixtures.Bytes("large-unsorted.7z"));
        var length = archive.Length;

        // Act
        var result = await ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day, TestContext.Current.CancellationToken);

        // Assert: the rest of the entry isn't decompressed when it is disposed.
        ShouldFailWith<WhiteListFlatFileNotSortedError>(result, directory).Index.ShouldBe(1);
        archive.BytesRead.ShouldBeLessThan(length / 2);
    }

    [Fact]
    public async Task DecodeAsync_CancelledAfterTheJson_ThrowsAndDeletesTheDay()
    {
        // Arrange: valid.7z has the JSON first; the token is cancelled when the decoded day file is closed, before the .sha512sum.
        using var directory = new TempDirectory();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var settings = new DecoderSettings { WrapFile = file => new CancelOnDisposeStream(file, source) };

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            settings, source.Token));

        // Assert
        exception.ShouldBeAssignableTo<OperationCanceledException>();
        directory.Files().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(typeof(NullReferenceException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(IndexOutOfRangeException))]
    public async Task DecodeAsync_OwnCodeThrowsAPinnedType_Propagates(Type type)
    {
        // Arrange: the package's own code (here the day file) throwing a type SharpCompress throws on damage is a bug, not damage.
        using var directory = new TempDirectory();
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        var settings = new DecoderSettings { WrapFile = _ => throw (Exception)Activator.CreateInstance(type)! };

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => ArchiveDecoder.DecodeAsync(archive, directory.File("day.bin"), ArchiveFixtures.Day,
            settings, TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType(type);
        directory.Files().ShouldBeEmpty();
    }
}
