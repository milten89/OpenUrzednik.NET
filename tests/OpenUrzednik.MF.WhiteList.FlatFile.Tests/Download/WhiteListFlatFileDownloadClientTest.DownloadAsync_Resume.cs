using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

// The client passes WhiteListFlatFileOptions.MaxDownloadResumes to the shared download, which resumes a broken archive with Range
// (#457; the resume itself is tested in OpenUrzednik.Http.Tests, RestRequestExecutorTest.DownloadAsync_Resume).
public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public async Task DownloadAsync_Resume_ConnectionBreaksWithResumesOff_SendsOneRequestAndReturnsConnectionFailed()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var requests = new List<string?>();
        var sut = CreateResumeSut(maxDownloadResumes: 0, requests, BrokenArchive(archive), RestOfArchive(archive));

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<ConnectionFailedError>(result);
        requests.ShouldBe([null]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_ConnectionBreaksWithOneResume_ResumesAndReturnsTheVerifiedDay()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var requests = new List<string?>();
        var sut = CreateResumeSut(maxDownloadResumes: 1, requests, BrokenArchive(archive), RestOfArchive(archive));

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        using var day = result.Value;
        requests.ShouldBe([null, "bytes=" + (archive.Length / 2).ToString(CultureInfo.InvariantCulture) + "-"]);
    }

    // A client with the given resume limit whose requests get the responses in order; each request's Range header goes to `ranges`.
    private WhiteListFlatFileDownloadClient CreateResumeSut(int maxDownloadResumes, List<string?> ranges, params HttpResponseMessage[] responses)
    {
        var httpClient = new HttpClient(new SequenceHandler(ranges, responses));
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient,
            new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, MaxDownloadResumes = maxDownloadResumes }, new FakeTimeProvider(Now));
    }

    // A 200 of the whole archive that a resume can continue (Content-Length, Accept-Ranges: bytes, Last-Modified a day before its
    // Date), whose connection breaks after the first half.
    private static HttpResponseMessage BrokenArchive(byte[] archive)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new BreakingContent(archive.Take(archive.Length / 2).ToArray(), archive.Length) };
        response.Headers.AcceptRanges.Add("bytes");
        response.Headers.Date = Now;
        response.Content.Headers.LastModified = Now.AddDays(-1);
        return response;
    }

    // The 206 with the second half of the archive.
    private static HttpResponseMessage RestOfArchive(byte[] archive)
    {
        var from = archive.Length / 2;
        var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(archive.Skip(from).ToArray()) };
        response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, archive.Length - 1, archive.Length);
        return response;
    }

    // Answers the requests with the responses in order and records each request's Range header; it owns the responses.
    private sealed class SequenceHandler(List<string?> ranges, HttpResponseMessage[] responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ranges.Add(request.Headers.Range?.ToString());
            return Task.FromResult(responses[ranges.Count - 1]);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var response in responses)
                    response.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // A body of `declaredLength` bytes (Content-Length) that delivers `first`, then fails as a reset connection does.
    private sealed class BreakingContent(byte[] first, long declaredLength) : HttpContent
    {
        protected override Task<Stream> CreateContentReadStreamAsync()
        {
#pragma warning disable CA2000 // HttpContent owns the stream it gets from here and disposes it with the content
            return Task.FromResult<Stream>(new BreakingStream(first));
#pragma warning restore CA2000
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();

        protected override bool TryComputeLength(out long length)
        {
            length = declaredLength;
            return true;
        }
    }

    [SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "A test stream: the memory-based methods of Stream forward to this array-based override.")]
    private sealed class BreakingStream(byte[] first) : Stream
    {
        private bool _delivered;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_delivered)
                return Task.FromException<int>(new IOException("Connection reset"));

            _delivered = true;
            Array.Copy(first, 0, buffer, offset, first.Length);
            return Task.FromResult(first.Length);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
