using OpenUrzednik.Core.Errors;

using Shouldly;

namespace OpenUrzednik.TestCommon;

/// <summary>
/// Checks ADR-0031's rule for metadata values: strings, booleans, <see cref="int"/>, <see cref="long"/>, <see cref="double"/>,
/// <see langword="null"/>, or arrays of one of these. Dates, times and durations are ISO 8601 strings, so they pass as strings.
/// </summary>
public static class MetadataRule
{
    public static void ShouldFollowTheMetadataRule(this OpenUrzednikError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        foreach (var entry in error.Metadata)
        {
            IsAllowed(entry.Value).ShouldBeTrue($"{error.GetType().Name}.Metadata[\"{entry.Key}\"] is a {entry.Value?.GetType().Name}");
        }
    }

    private static readonly HashSet<Type> AllowedTypes =
        [typeof(string), typeof(bool), typeof(int), typeof(long), typeof(double), typeof(string[]), typeof(bool[]), typeof(int[]), typeof(long[]), typeof(double[])];

    private static bool IsAllowed(object? value) => value is null || AllowedTypes.Contains(value.GetType());
}
