using OpenUrzednik.Http.DependencyInjection;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

/// <summary>
/// Applies the flat file's own checks (<see cref="WhiteListFlatFileOptions.Validate"/>) to the configured options, so invalid settings
/// fail at startup.
/// </summary>
internal sealed class WhiteListFlatFileOptionsValidation : OptionsValidation<WhiteListFlatFileOptions>
{
    protected override void Check(WhiteListFlatFileOptions options) => options.Validate();
}
