using OpenUrzednik.Core.Errors;

using Shouldly;

namespace OpenUrzednik.TestCommon;

/// <summary>
/// Checks ADR-0031's rule for metadata values: strings, booleans, <see cref="int"/>, <see cref="long"/>, <see cref="double"/>,
/// <see langword="null"/>, or arrays of one of these. Dates, times and durations are ISO 8601 strings, so they pass as strings.
/// </summary>
public static class MetadataRule
{
    /// <summary>The 1.0 key kept with a <see cref="TimeSpan"/> value until 2.0 (ADR-0031).</summary>
#pragma warning disable CS0618 // the obsolete 1.0 key is still written until 2.0 (ADR-0031)
    private static readonly string[] OneZeroExceptions = [RateLimitExceededError.RetryAfterMetadataKey];
#pragma warning restore CS0618

    public static void ShouldFollowTheMetadataRule(this OpenUrzednikError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        foreach (var entry in error.Metadata.Where(entry => Array.IndexOf(OneZeroExceptions, entry.Key) < 0))
        {
            IsAllowed(entry.Value).ShouldBeTrue($"{error.GetType().Name}.Metadata[\"{entry.Key}\"] is a {entry.Value?.GetType().Name}");
        }
    }

    private static readonly HashSet<Type> AllowedTypes =
        [typeof(string), typeof(bool), typeof(int), typeof(long), typeof(double), typeof(string[]), typeof(bool[]), typeof(int[]), typeof(long[]), typeof(double[])];

    private static bool IsAllowed(object? value) => value is null || AllowedTypes.Contains(value.GetType());
}
