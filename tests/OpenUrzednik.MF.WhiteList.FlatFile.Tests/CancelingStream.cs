namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// A read-only memory stream that cancels a token as its <c>cancelAtRead</c>th asynchronous read starts (counted from 1): that read and
/// every later one then fail with <see cref="OperationCanceledException"/>, as a read of a canceled token does.
/// </summary>
internal sealed class CancelingStream(byte[] bytes, CancellationTokenSource source, int cancelAtRead) : MemoryStream(bytes, writable: false)
{
    private int _reads;

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        CancelWhenDue();
        return base.ReadAsync(buffer, offset, count, cancellationToken);
    }

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        CancelWhenDue();
        return base.ReadAsync(buffer, cancellationToken);
    }
#endif

    private void CancelWhenDue()
    {
        if (++_reads == cancelAtRead)
            source.Cancel();
    }
}
