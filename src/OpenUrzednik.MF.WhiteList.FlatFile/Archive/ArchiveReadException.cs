namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// SharpCompress couldn't read the archive (<see cref="SharpCompressCalls"/>): the exception it threw is the
/// <see cref="Exception.InnerException"/>. It carries a damaged archive through the JSON decoder to <see cref="ArchiveDecoder"/>,
/// which returns it as a <see cref="Core.Errors.SerializationError"/>; it never leaves the package.
/// </summary>
internal sealed class ArchiveReadException : Exception
{
    public ArchiveReadException()
    {
    }

    public ArchiveReadException(string message)
        : base(message)
    {
    }

    public ArchiveReadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
