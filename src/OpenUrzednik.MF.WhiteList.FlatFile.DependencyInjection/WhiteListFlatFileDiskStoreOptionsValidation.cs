using OpenUrzednik.Http.DependencyInjection;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

/// <summary>
/// Applies the disk store's own checks (<see cref="WhiteListFlatFileDiskStoreOptions.Validate"/>) to the configured options of each
/// setup, so invalid settings fail at startup.
/// </summary>
internal sealed class WhiteListFlatFileDiskStoreOptionsValidation : OptionsValidation<WhiteListFlatFileDiskStoreOptions>
{
    protected override void Check(WhiteListFlatFileDiskStoreOptions options) => options.Validate();
}
