using System.Net.Http.Headers;

namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// Where a broken download of <see cref="RestRequestExecutor.DownloadAsync(string, Stream, long, int, CancellationToken)"/> resumes
/// (#457): the next request asks for the rest of the body with <c>Range: bytes={Position}-</c> and <c>If-Range: {Validator}</c>.
/// </summary>
internal readonly struct DownloadResume
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadResume"/> struct.
    /// </summary>
    /// <param name="position">The number of bytes of the body already written to the destination, where the next request starts.</param>
    /// <param name="length">The length of the whole body: the <c>Content-Length</c> of the <c>200</c> the bytes came from.</param>
    /// <param name="validator">The <c>If-Range</c> value: that response's strong <c>ETag</c>, or else its <c>Last-Modified</c>.</param>
    /// <param name="resumesLeft">How many more resumes the download may take after this one.</param>
    internal DownloadResume(long position, long length, RangeConditionHeaderValue validator, int resumesLeft)
    {
        Position = position;
        Length = length;
        Validator = validator;
        ResumesLeft = resumesLeft;
    }

    /// <summary>Gets the number of bytes of the body already written to the destination, where the next request starts.</summary>
    public long Position { get; }

    /// <summary>Gets the length of the whole body; a <c>206</c> must answer <c>bytes {Position}-{Length − 1}/{Length}</c>.</summary>
    public long Length { get; }

    /// <summary>Gets the <c>If-Range</c> value: a <c>200</c> to the next request means the body changed.</summary>
    public RangeConditionHeaderValue Validator { get; }

    /// <summary>Gets how many more resumes the download may take after this one.</summary>
    public int ResumesLeft { get; }
}
