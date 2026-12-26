using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.Nbp.Common;

namespace OpenUrzednik.Nbp;

/// <summary>
/// Settings for the NBP clients. Every property is optional; with none set, the clients call
/// <see cref="DefaultApiUrl"/> with the <see cref="HttpClient"/>'s own timeout.
/// The clients read the options once, in their constructor; later changes to the instance have no effect.
/// </summary>
/// <remarks>Minor versions may add options; each new one is optional and keeps today's behaviour when unset (ADR-0029).</remarks>
public sealed class NbpOptions
{
    /// <summary>
    /// The public NBP API, used when neither <see cref="ApiUrl"/> nor <see cref="HttpClient.BaseAddress"/> is set.
    /// </summary>
    /// <remarks>
    /// A read-only field, not a constant, so a patch that follows a move of NBP's host reaches apps that name it without a rebuild.
    /// </remarks>
    // Stryker disable once String : false survivor, Stryker can't activate a static field initializer; an empty URL fails NbpOptionsTest.DefaultApiUrl_Always_IsTheProductionHostRoot and the ctor tests' default URL (checked by hand)
    public static readonly string DefaultApiUrl = "https://api.nbp.pl/api/";

    /// <summary>
    /// Base URL of the NBP API, e.g. a proxy or gateway in front of it. Must be an absolute <c>https</c> URL without a query or fragment.
    /// When <see langword="null"/>, the <see cref="HttpClient.BaseAddress"/> is used, then <see cref="DefaultApiUrl"/>.
    /// </summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Released public API (ADR-0029): changing the type breaks callers. A string binds from configuration as is, and RestOptions parses and validates it.")]
    public string? ApiUrl { get; set; }

    /// <summary>
    /// Deadline for one request, including reading the response body. Must be positive (at most <see cref="int.MaxValue"/> milliseconds)
    /// or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>.
    /// It runs on the client's <see cref="TimeProvider"/>.
    /// When <see langword="null"/>, the <see cref="HttpClient.Timeout"/> applies (100 seconds unless changed), on the real clock.
    /// The <see cref="HttpClient"/> itself is never changed, and its <see cref="HttpClient.Timeout"/> still limits the wait for the response headers:
    /// this option can shorten that limit but not extend it, and <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> only removes this deadline.
    /// When a deadline elapses, the result is a <see cref="OpenUrzednik.Core.Errors.RequestTimeoutError"/>.
    /// </summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>
    /// Checks the values the clients would reject in their constructor, e.g. to fail at startup instead of on the first client.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="ApiUrl"/> isn't an absolute <c>https</c> URL without a query or fragment,
    /// or <see cref="Timeout"/> isn't positive (at most <see cref="int.MaxValue"/> milliseconds) or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/>.</exception>
    public void Validate()
    {
        // A local and `is not null`, not a pattern variable, so that mutation testing checks the call: see RestOptions (ADR-0028).
        var apiUrl = ApiUrl;
        if (apiUrl is not null)
            NbpConnection.ParseApiUrl(apiUrl, nameof(ApiUrl));

        RestOptions.ValidateTimeout(Timeout, NbpConnection.DisplayName, nameof(Timeout));
    }
}
