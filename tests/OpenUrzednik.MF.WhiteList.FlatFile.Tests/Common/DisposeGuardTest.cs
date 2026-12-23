using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

public sealed partial class DisposeGuardTest
{
    private sealed class CountingDisposable : IDisposable
    {
        internal int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private static (DisposeGuard<CountingDisposable> Guard, CountingDisposable Value) Guarded()
    {
        var value = new CountingDisposable();
        return (new DisposeGuard<CountingDisposable>(value), value);
    }
}
