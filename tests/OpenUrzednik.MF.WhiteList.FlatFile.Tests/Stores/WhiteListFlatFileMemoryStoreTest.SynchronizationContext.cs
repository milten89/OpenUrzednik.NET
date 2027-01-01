using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Library code awaits with ConfigureAwait(false): an import or a replace started on a UI or ASP.NET (.NET Framework) context
// never resumes on it.
public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportOrReplaceAsync_InASynchronizationContext_NeverResumesOnIt(bool replace)
    {
        // Arrange: the read completes on the thread pool, after the import (or the replace of a stored day) awaits it.
        var schedule = new YieldSchedule(1);
        var store = new WhiteListFlatFileMemoryStore();
        if (replace)
            (await store.ImportAsync(await MinistryAsync(), Token)).IsSuccess.ShouldBeTrue();
        store.Read = async (day, cancellationToken) =>
        {
            await Late.Call(schedule, cancellationToken).ConfigureAwait(false);
            return await ArrayDayLookup.ReadAsync(day, cancellationToken).ConfigureAwait(false);
        };
        using var day = await MinistryAsync();
        Task<Core.OpenUrzednikResult>? call = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => call = replace ? store.ReplaceAsync(day, Token) : store.ImportAsync(day, Token), schedule);

        // Assert
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        (await call!).IsSuccess.ShouldBeTrue();
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
    }
}
