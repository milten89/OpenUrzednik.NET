namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Runs the store contract (WhiteListFlatFileStoreContractTest) on the memory store.
public sealed partial class WhiteListFlatFileMemoryStoreTest : WhiteListFlatFileStoreContractTest
{
    protected override IWhiteListFlatFileStore CreateStore() => new WhiteListFlatFileMemoryStore();
}
