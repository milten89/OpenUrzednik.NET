using OpenUrzednik.Http.DependencyInjection;

namespace OpenUrzednik.MF.WhiteList.DependencyInjection;

/// <summary>
/// Applies the clients' own checks (<see cref="WhiteListOptions.Validate"/>) to the configured options, so invalid settings fail at startup.
/// </summary>
internal sealed class WhiteListOptionsValidation : OptionsValidation<WhiteListOptions>
{
    protected override void Check(WhiteListOptions options) => options.Validate();
}
