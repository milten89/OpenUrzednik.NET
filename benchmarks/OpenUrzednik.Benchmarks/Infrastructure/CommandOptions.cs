using System.Globalization;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// The options of one command: <c>--name value</c>, <c>--flag</c> and positional values, in any order. Unknown options are an
/// error, so a typo doesn't silently run the default.
/// </summary>
internal sealed class CommandOptions
{
    private readonly Dictionary<string, string?> _options = new(StringComparer.Ordinal);
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    private CommandOptions(List<string> positional) => Positional = positional;

    internal List<string> Positional { get; }

    /// <summary>Parses <paramref name="args"/>; <paramref name="flags"/> are the options that take no value.</summary>
    internal static CommandOptions Parse(IReadOnlyList<string> args, params string[] flags)
    {
        var positional = new List<string>();
        var result = new CommandOptions(positional);
        var index = 0;
        while (index < args.Count)
        {
            var arg = args[index++];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positional.Add(arg);
                continue;
            }

            if (Array.IndexOf(flags, arg) >= 0)
            {
                result._options[arg] = null;
                continue;
            }

            if (index >= args.Count)
                throw new UsageException($"The option {arg} needs a value.");
            result._options[arg] = args[index++];
        }

        return result;
    }

    internal bool Has(string name)
    {
        _used.Add(name);
        return _options.ContainsKey(name);
    }

    internal string? Get(string name)
    {
        _used.Add(name);
        return _options.TryGetValue(name, out var value) ? value : null;
    }

    internal string Get(string name, string fallback) => Get(name) ?? fallback;

    internal int GetInt(string name, int fallback)
    {
        var text = Get(name);
        if (text is null)
            return fallback;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            throw new UsageException($"The option {name} needs a whole number, not '{text}'.");
        return value;
    }

    internal double GetDouble(string name, double fallback)
    {
        var text = Get(name);
        if (text is null)
            return fallback;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value <= 0)
            throw new UsageException($"The option {name} needs a positive number, not '{text}'.");
        return value;
    }

    /// <summary>Fails on an option no <c>Get</c> or <c>Has</c> asked for.</summary>
    internal void ThrowIfUnknown()
    {
        foreach (var name in _options.Keys)
        {
            if (!_used.Contains(name))
                throw new UsageException($"Unknown option {name}.");
        }
    }
}

/// <summary>A wrong command line: the message goes to the console with the usage, exit code 2.</summary>
internal sealed class UsageException : Exception
{
    public UsageException()
    {
    }

    public UsageException(string message)
        : base(message)
    {
    }

    public UsageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
