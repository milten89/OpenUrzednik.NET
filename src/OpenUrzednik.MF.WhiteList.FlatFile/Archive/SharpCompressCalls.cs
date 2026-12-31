using SharpCompress.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// The boundary to SharpCompress: each call into it (opening the archive and listing its entries, the reader's moves, opening and
/// reading an entry) goes through <see cref="Call{TState, TResult}"/>, which turns what SharpCompress throws on a damaged archive into
/// an <see cref="ArchiveReadException"/>. The package's own code runs outside it, so its bugs still throw as they are (ADR-0031).
/// </summary>
/// <remarks>
/// <para>
/// Besides its own exceptions (an entry's CRC mismatch among them, <c>InvalidFormatException</c> from 0.51.0), SharpCompress 0.50.12
/// threw the types caught here from its header parser and LZMA decoder; the fuzz tests found them
/// (<c>ArchiveDecoderTest.DecodeAsync_Damaged…</c>, <c>DecodeAsync_RandomlyDamaged…</c>). <see cref="IndexOutOfRangeException"/>
/// came from <c>LzmaStream.Read</c> (<c>OutWindow.GetByte</c>) on damaged LZMA data, while SharpCompress read an entry the decoder had
/// left to its end; the decoder now stops reading at its first error, so the small fixtures no longer reach it, but a read of a larger
/// damaged block can. A type not listed propagates.
/// </para>
/// <para>
/// Of these types, 0.51.0 reaches only <see cref="NotSupportedException"/> (its decoder registry, on an unknown coder) in the fuzz tests:
/// the inputs on which 0.50.12 threw <see cref="NullReferenceException"/>, <see cref="OverflowException"/> and
/// <see cref="ArgumentNullException"/> end in its own <c>InvalidFormatException</c>, and in a one-off search (#626) every single-byte
/// change of the unpacked file list and every flipped bit of the test archive ended as a result with SharpCompress's own exception,
/// that one or none, on .NET and on .NET Framework. The other types stay caught: the search covered only the small fixtures, and a
/// catch clause costs nothing on the normal path.
/// </para>
/// <para>The call takes its state as an argument, so a static lambda allocates nothing per read.</para>
/// </remarks>
internal static class SharpCompressCalls
{
    private const string Message = "SharpCompress couldn't read the archive.";

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "S1696:NullReferenceException should not be caught", Justification = "SharpCompress 0.50.12 threw it from its header parser on a damaged archive (the fuzz tests found it; 0.51.0 throws its own exception on those inputs, see the remarks); only calls into SharpCompress run inside this catch, so the package's own null bugs still throw.")]
    internal static TResult Call<TState, TResult>(TState state, Func<TState, TResult> call)
    {
        try
        {
            return call(state);
        }
        catch (SharpCompressException exception)
        {
            throw new ArchiveReadException(Message, exception);
        }
        catch (IndexOutOfRangeException exception)
        {
            throw new ArchiveReadException(Message, exception);
        }
        catch (NotSupportedException exception)
        {
            throw new ArchiveReadException(Message, exception);
        }
        catch (NullReferenceException exception)
        {
            throw new ArchiveReadException(Message, exception);
        }
        catch (OverflowException exception)
        {
            throw new ArchiveReadException(Message, exception);
        }
        catch (ArgumentNullException exception)
        {
            throw new ArchiveReadException(Message, exception);
        }
    }
}
