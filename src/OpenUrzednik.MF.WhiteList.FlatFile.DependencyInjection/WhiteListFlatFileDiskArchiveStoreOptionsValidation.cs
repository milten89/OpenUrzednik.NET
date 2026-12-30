using OpenUrzednik.Http.DependencyInjection;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

/// <summary>
/// Applies the disk archive store's own checks (<see cref="WhiteListFlatFileDiskArchiveStoreOptions.Validate"/>) to the configured
/// options of each setup's cold cache and ministry archive store, so invalid settings fail at startup.
/// </summary>
internal sealed class WhiteListFlatFileDiskArchiveStoreOptionsValidation : OptionsValidation<WhiteListFlatFileDiskArchiveStoreOptions>
{
    protected override void Check(WhiteListFlatFileDiskArchiveStoreOptions options) => options.Validate();
}
