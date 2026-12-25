using OpenUrzednik.Http.DependencyInjection;

namespace OpenUrzednik.Nbp.DependencyInjection;

/// <summary>
/// Applies the clients' own checks (<see cref="NbpOptions.Validate"/>) to the configured options, so invalid settings fail at startup.
/// </summary>
internal sealed class NbpOptionsValidation : OptionsValidation<NbpOptions>
{
    protected override void Check(NbpOptions options) => options.Validate();
}
