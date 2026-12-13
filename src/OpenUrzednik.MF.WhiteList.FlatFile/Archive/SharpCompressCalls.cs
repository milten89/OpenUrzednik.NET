using SharpCompress.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// The boundary to SharpCompress: each call into it (opening the archive and listing its entries, the reader's moves, opening and
/// reading an entry) goes through <see cref="Call{TState, TResult}"/>, which turns what SharpCompress 0.50.12 throws on a damaged
/// archive into an <see cref="ArchiveReadException"/>. The package's own code runs outside it, so its bugs still throw as they are
/// (ADR-0002).
/// </summary>
/// <remarks>
/// Besides its own exceptions, SharpCompress throws the types caught here from its header parser and LZMA decoder; the fuzz tests found
/// and pin them (<c>ArchiveDecoderTest.DecodeAsync_Damaged…</c>, <c>DecodeAsync_RandomlyDamaged…</c>). <see cref="IndexOutOfRangeException"/>
/// came from <c>LzmaStream.Read</c> (<c>OutWindow.GetByte</c>) on damaged LZMA data, while SharpCompress read an entry the decoder had
/// left to its end; the decoder now stops reading at its first error, so the small fixtures no longer reach it, but a read of a larger
/// damaged block can. A type not listed propagates.
/// The call takes its state as an argument, so a static lambda allocates nothing per read.
/// </remarks>
internal static class SharpCompressCalls
{
    private const string Message = "SharpCompress couldn't read the archive.";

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
