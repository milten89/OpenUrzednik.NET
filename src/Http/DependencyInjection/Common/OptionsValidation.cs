using Microsoft.Extensions.Options;

namespace OpenUrzednik.Http.DependencyInjection;

/// <summary>
/// Applies a provider's own option checks to the configured options, so invalid settings fail at startup: a check that throws an
/// <see cref="ArgumentException"/> becomes a failed <see cref="ValidateOptionsResult"/> with its message. Each DI package derives one
/// class per options type, which calls the provider's checks in <see cref="Check"/>.
/// </summary>
/// <typeparam name="TOptions">The provider's options type.</typeparam>
internal abstract class OptionsValidation<TOptions> : IValidateOptions<TOptions>
    where TOptions : class
{
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
        try
        {
            Check(options);
            return ValidateOptionsResult.Success;
        }
        catch (ArgumentException ex)
        {
            return ValidateOptionsResult.Fail(ex.Message);
        }
    }

    /// <summary>Runs the provider's checks; throws an <see cref="ArgumentException"/> for an invalid setting.</summary>
    /// <param name="options">The configured options.</param>
    protected abstract void Check(TOptions options);
}
