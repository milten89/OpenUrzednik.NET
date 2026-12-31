using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

// The contract of IWhiteListFlatFileArchiveFormat (ADR-0027) that both built-in formats keep: a round trip of encode and decode to
// the same day, a restore of an archive kept in the other built-in format, and unknown bytes as a SerializationError.
public abstract class WhiteListFlatFileArchiveFormatContractTest : IDisposable
{
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly List<HttpClient> _httpClients = [];

    private protected TempDirectory Work { get; } = new();

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        Work.Dispose();
    }

    protected abstract IWhiteListFlatFileArchiveFormat CreateFormat();

    /// <summary>The kind of archive the format keeps.</summary>
    protected abstract WhiteListFlatFileArchiveKind Kind { get; }

    // A client for the open methods, which send no request; 12:00 on the fixtures' day in Warsaw.
    private WhiteListFlatFileDownloadClient Client()
    {
        var stub = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotImplemented));
        var httpClient = new HttpClient(stub);
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = Work.FullPath },
            new FakeTimeProvider(new DateTimeOffset(2019, 11, 21, 11, 0, 0, TimeSpan.Zero)));
    }

    protected Task<WhiteListFlatFileDay> MinistryDayAsync() => StoreDays.MinistryAsync(Work, "day-" + Guid.NewGuid().ToString("N") + ".bin");

    protected static byte[] MinistryArchive() => ArchiveFixtures.Bytes("valid.7z");

    protected async Task<byte[]> BinaryFileAsync()
    {
        using var day = await MinistryDayAsync();
        return await File.ReadAllBytesAsync(day.CurrentPath, Token);
    }

    protected static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81_920, Token);
        return copy.ToArray();
    }

    // Decodes the bytes and opens the content as the refresher does; the day must be the ministry's test day.
    private async Task ShouldRestoreTheTestDayAsync(byte[] stored, WhiteListFlatFileArchiveKind kind)
    {
        using var storedStream = new MemoryStream(stored);
        var decoded = await CreateFormat().DecodeAsync(Day, storedStream, Token);
        decoded.IsSuccess.ShouldBeTrue(decoded.IsSuccess ? "" : decoded.Errors[0].Message);
        using var content = decoded.Value;
        content.Kind.ShouldBe(kind);
        var opened = kind == WhiteListFlatFileArchiveKind.MinistryArchive
            ? await Client().OpenArchiveAsync(Day, content.Stream, Token)
            : await Client().OpenBinaryAsync(Day, content.Stream, Token);
        opened.IsSuccess.ShouldBeTrue(opened.IsSuccess ? "" : opened.Errors[0].Message);
        using var day = opened.Value;
        day.Date.ShouldBe(Day);
        day.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        day.ExemptCount.ShouldBe(ArchiveFixtures.ExemptCount);
    }

    [Fact]
    public async Task EncodeThenDecode_TestDay_RestoresTheSameDay()
    {
        // Arrange
        using var day = await MinistryDayAsync();
        using var archive = new MemoryStream(MinistryArchive());

        // Act
        var encoded = await CreateFormat().EncodeAsync(day, archive, Token);

        // Assert
        encoded.IsSuccess.ShouldBeTrue();
        byte[] stored;
        using (var bytes = encoded.Value)
            stored = await ReadAllAsync(bytes);
        await ShouldRestoreTheTestDayAsync(stored, Kind);
    }

    [Fact]
    public async Task DecodeAsync_MinistryArchive_RestoresIt()
    {
        // Act & Assert
        await ShouldRestoreTheTestDayAsync(MinistryArchive(), WhiteListFlatFileArchiveKind.MinistryArchive);
    }

    [Fact]
    public async Task DecodeAsync_BinaryFile_RestoresIt()
    {
        // Act & Assert
        await ShouldRestoreTheTestDayAsync(await BinaryFileAsync(), WhiteListFlatFileArchiveKind.Binary);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0x00 })]
    [InlineData(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1D, 0x00, 0x04, 0x01 })]
    [InlineData(new byte[] { 0x89, 0x4F, 0x55, 0x57, 0x4C, 0x46, 0x0D, 0x0B, 0x01 })]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00, 0x08 })]
    public async Task DecodeAsync_UnknownBytes_ReturnsSerializationError(byte[] stored)
    {
        // Arrange
        using var storedStream = new MemoryStream(stored);

        // Act
        var result = await CreateFormat().DecodeAsync(Day, storedStream, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>().Message
            .ShouldBe("The stored flat-file archive is neither the ministry's .7z archive nor the library's binary day file.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_Content_ServesEveryStoredByteAndLeavesTheStoredStreamOpen(bool binary)
    {
        // Arrange
        var bytes = binary ? await BinaryFileAsync() : MinistryArchive();
        using var stored = new MemoryStream(bytes);

        // Act
        var decoded = await CreateFormat().DecodeAsync(Day, stored, Token);

        // Assert
        using (var content = decoded.Value)
            (await ReadAllAsync(content.Stream)).ShouldBe(bytes);
        stored.CanRead.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_InASynchronizationContext_NeverResumesOnIt(bool binary)
    {
        // Arrange: the first read of the stored archive completes later on the thread pool, after the decode awaits it.
        var bytes = binary ? await BinaryFileAsync() : MinistryArchive();
        var schedule = new YieldSchedule(1);
        using var stored = new YieldingStream(new MemoryStream(bytes), schedule);
        var sut = CreateFormat();
        Task<Core.OpenUrzednikResult<WhiteListFlatFileArchiveContent>>? decode = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => decode = sut.DecodeAsync(Day, stored, Token), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        using var content = (await decode!).Value;
        (await ReadAllAsync(content.Stream)).ShouldBe(bytes);
    }

    [Fact]
    public void DecodeAsync_NullStream_ThrowsSynchronously()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = CreateFormat().DecodeAsync(Day, null!, Token); }).ParamName.ShouldBe("stored");
    }

    [Fact]
    public async Task EncodeAsync_NullArguments_ThrowSynchronously()
    {
        // Arrange
        using var day = await MinistryDayAsync();
        using var archive = new MemoryStream(MinistryArchive());
        var sut = CreateFormat();

        // Act & Assert
#pragma warning disable CA2025 // The calls throw before they create a task, which is what the test checks.
        Should.Throw<ArgumentNullException>(() => { _ = sut.EncodeAsync(null!, archive, Token); }).ParamName.ShouldBe("day");
        Should.Throw<ArgumentNullException>(() => { _ = sut.EncodeAsync(day, null!, Token); }).ParamName.ShouldBe("ministryArchive");
#pragma warning restore CA2025
    }

    [Fact]
    public async Task EncodeAsync_Cancelled_Throws()
    {
        // Arrange
        using var day = await MinistryDayAsync();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            using var archive = new MemoryStream(MinistryArchive());
            using var encoded = (await CreateFormat().EncodeAsync(day, archive, new CancellationToken(canceled: true))).Value;
        });
    }
}

public sealed class WhiteListFlatFileBinaryArchiveFormatTest : WhiteListFlatFileArchiveFormatContractTest
{
    protected override IWhiteListFlatFileArchiveFormat CreateFormat() => new WhiteListFlatFileBinaryArchiveFormat();

    protected override WhiteListFlatFileArchiveKind Kind => WhiteListFlatFileArchiveKind.Binary;

    [Fact]
    public async Task EncodeAsync_Day_ReturnsTheDayFileWithoutReadingTheArchive()
    {
        // Arrange
        using var day = await MinistryDayAsync();
        using var archive = new DelegateStream(canReadFunc: () => true);

        // Act
        var encoded = await CreateFormat().EncodeAsync(day, archive, Token);

        // Assert
        using var bytes = encoded.Value;
        (await ReadAllAsync(bytes)).ShouldBe(await File.ReadAllBytesAsync(day.CurrentPath, Token));
    }

    [Fact]
    public async Task EncodeAsync_Day_ReturnsAFileThatReadsAsynchronously()
    {
        // Arrange
        using var day = await MinistryDayAsync();
        using var archive = new MemoryStream(MinistryArchive());

        // Act
        using var bytes = (await CreateFormat().EncodeAsync(day, archive, Token)).Value;

        // Assert
        bytes.ShouldBeOfType<FileStream>().IsAsync.ShouldBeTrue();
    }

    [Fact]
    public async Task EncodeAsync_StreamOpen_LetsTheDayFileBeRenamed()
    {
        // Arrange: a store may rename the day's file into place while the copy is read.
        using var day = await MinistryDayAsync();
        using var archive = new MemoryStream(MinistryArchive());
        using var bytes = (await CreateFormat().EncodeAsync(day, archive, Token)).Value;
        var moved = Work.File("moved.bin");

        // Act
        File.Move(day.CurrentPath, moved);

        // Assert
        File.Exists(moved).ShouldBeTrue();
        bytes.ReadByte().ShouldBe(0x89);
    }

    [Fact]
    public async Task EncodeAsync_DisposedDay_ThrowsObjectDisposedException()
    {
        // Arrange
        var day = await MinistryDayAsync();
#pragma warning disable IDISP016, IDISP017 // The test passes a disposed day on purpose.
        day.Dispose();
#pragma warning restore IDISP016, IDISP017
        using var archive = new MemoryStream(MinistryArchive());

#pragma warning disable CA2025 // The call throws before it creates a task.
        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => { _ = CreateFormat().EncodeAsync(day, archive, Token); });
#pragma warning restore CA2025
    }
}

public sealed class WhiteListFlatFileMinistryArchiveFormatTest : WhiteListFlatFileArchiveFormatContractTest
{
    protected override IWhiteListFlatFileArchiveFormat CreateFormat() => new WhiteListFlatFileMinistryArchiveFormat();

    protected override WhiteListFlatFileArchiveKind Kind => WhiteListFlatFileArchiveKind.MinistryArchive;

    [Fact]
    public async Task EncodeAsync_Archive_ReturnsItUnchangedWithoutReadingTheDay()
    {
        // Arrange: a disposed day isn't read.
        var day = await MinistryDayAsync();
#pragma warning disable IDISP016, IDISP017 // The test passes a disposed day on purpose.
        day.Dispose();
#pragma warning restore IDISP016, IDISP017
        using var archive = new MemoryStream(MinistryArchive());

        // Act
        var encoded = await CreateFormat().EncodeAsync(day, archive, Token);

        // Assert
        encoded.Value.ShouldBeSameAs(archive);
        archive.Position.ShouldBe(0);
    }
}
