using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Library code awaits with ConfigureAwait(false): an import started on a UI or ASP.NET (.NET Framework) context never resumes on it.
public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Fact]
    public async Task ImportAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the read completes on the thread pool, after the import awaits it.
        var store = new WhiteListFlatFileMemoryStore
        {
            Read = (day, cancellationToken) => Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, cancellationToken).ConfigureAwait(false);
                return await ArrayDayLookup.ReadAsync(day, cancellationToken).ConfigureAwait(false);
            }),
        };
        using var day = await MinistryAsync();
        Task<Core.OpenUrzednikResult>? import = null;

        // Act
        var posts = await CountingSynchronizationContext.CountPostsAsync(() => import = store.ImportAsync(day, Token));

        // Assert
        posts.ShouldBe(0);
        (await import!).IsSuccess.ShouldBeTrue();
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
    }
}
