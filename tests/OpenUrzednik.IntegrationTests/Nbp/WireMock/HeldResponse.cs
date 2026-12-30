using System.Net;

using WireMock;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace OpenUrzednik.IntegrationTests.Nbp.WireMock;

/// <summary>
/// A response the WireMock server holds back until it is disposed, for the timeout and cancel tests of every provider (#475, #613).
/// A test that cancels or advances the client's clock waits until the server has the request (<see cref="ReceivedAsync"/>) first, so
/// the client gives up while waiting for the response; every test awaits the call through <see cref="WithoutTheResponse{T}"/>. A
/// client that gives up ends the call while the server still holds the response, and one that waits for the response never gets it
/// during the test.
/// </summary>
/// <remarks>
/// No bound on the real clock decides whether a test passes (a timeout of the client's that runs on it, as in the DI tests' resilience
/// handler, only makes the test slower on a slow runner), so a slow runner can't fail it. A response delayed on the real clock
/// (WireMock's <c>WithDelay</c>, which has no TimeProvider) with a bound on the call's elapsed time did: on .NET Framework in CI a
/// cancelled call took 9.7 s and 11.9 s against an 8 s bound and a 10 s delay (#613).
/// </remarks>
internal sealed class HeldResponse : IDisposable
{
    /// <summary>
    /// How long <see cref="ReceivedAsync"/> and <see cref="WithoutTheResponse{T}"/> wait before the test fails instead of hanging.
    /// Only a client that waits for the held response, or never sends the request, reaches it: a passing test's waits end as soon as
    /// the request arrives or the client gives up, so the length is no bound on its speed.
    /// </summary>
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource<bool> _received = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Holds the response to a GET of <paramref name="path"/>, whatever its query, until this instance is disposed.</summary>
    /// <param name="server">The server that receives the request.</param>
    /// <param name="path">The path of the request.</param>
    public HeldResponse(WireMockServer server, string path)
        => server.Given(Request.Create().WithPath(path).UsingGet()).RespondWith(Response.Create().WithCallback(RespondAsync));

    /// <summary>Completes once the server has received the request and holds its response.</summary>
    /// <returns>A task that ends when the request has arrived, or fails with <see cref="TimeoutException"/> after <see cref="HangGuard"/>.</returns>
    // The real clock: WireMock's server runs on it, so only a guard against a hang waits on it.
    public Task ReceivedAsync() => _received.Task.WaitAsync(HangGuard, TimeProvider.System, CancellationToken.None);

    /// <summary>
    /// Awaits <paramref name="call"/>, which a client that gives up ends without the response: one that waits for it fails with
    /// <see cref="TimeoutException"/> after <see cref="HangGuard"/>, since the server answers only once the <see cref="HeldResponse"/> is disposed.
    /// </summary>
    /// <typeparam name="T">The call's result.</typeparam>
    /// <param name="call">The client call that sent the request.</param>
    /// <returns>The call's result, or its exception.</returns>
    // The real clock: WireMock's server runs on it, so only a guard against a hang waits on it. No test token: its cancellation would
    // end the wait with an OperationCanceledException, which a cancel test expects from the client.
    public static Task<T> WithoutTheResponse<T>(Task<T> call) => call.WaitAsync(HangGuard, TimeProvider.System, CancellationToken.None);

    /// <summary>Lets the server answer the held request (200, no body; nothing reads it), so its handler can end before the test disposes the server.</summary>
    public void Dispose() => _released.TrySetResult(true);

    private async Task<IResponseMessage> RespondAsync(IRequestMessage request)
    {
        _received.TrySetResult(true);
        await _released.Task.ConfigureAwait(false);
        return new ResponseMessage { StatusCode = (int)HttpStatusCode.OK };
    }
}
