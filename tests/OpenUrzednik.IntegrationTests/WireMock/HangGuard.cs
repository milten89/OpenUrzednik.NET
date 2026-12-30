namespace OpenUrzednik.IntegrationTests.WireMock;

/// <summary>
/// The real-clock limit on a WireMock test's waits for what a held response or a fake clock controls (#613): a wait that doesn't end
/// within <see cref="Limit"/> fails with <see cref="TimeoutException"/>, instead of hanging until <see cref="HttpClient.Timeout"/>'s
/// 100 s default or CI's hang dump.
/// </summary>
/// <remarks>
/// Only a broken client, or a request that never arrives, reaches the limit: a passing test's waits end as soon as the request arrives,
/// the client gives up or the fake clock passes, so the length is no bound on its speed. 60 s leaves room for a slow first request: under
/// CI-like load (#613) a test took up to 23 s, its WireMock server's start included.
/// </remarks>
internal static class HangGuard
{
    /// <summary>How long a guarded wait lasts before the test fails.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>Awaits <paramref name="task"/>, or fails with <see cref="TimeoutException"/> after <see cref="Limit"/>.</summary>
    /// <param name="task">The wait to guard.</param>
    /// <returns>A task that ends with <paramref name="task"/>.</returns>
    // The real clock: a hang guard that fails the test instead of letting it hang. No test token: its cancellation would end the wait
    // with an OperationCanceledException, which a cancel test expects from the client.
    public static Task WaitAsync(Task task) => task.WaitAsync(Limit, TimeProvider.System, CancellationToken.None);

    /// <summary>Awaits <paramref name="task"/>, or fails with <see cref="TimeoutException"/> after <see cref="Limit"/>.</summary>
    /// <typeparam name="T">The task's result.</typeparam>
    /// <param name="task">The wait to guard.</param>
    /// <returns>The task's result, or its exception.</returns>
    // The real clock, without the test token: as in WaitAsync(Task).
    public static Task<T> WaitAsync<T>(Task<T> task) => task.WaitAsync(Limit, TimeProvider.System, CancellationToken.None);
}
