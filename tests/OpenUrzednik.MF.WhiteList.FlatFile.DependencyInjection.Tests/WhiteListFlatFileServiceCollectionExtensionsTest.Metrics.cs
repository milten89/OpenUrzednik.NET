using System.Diagnostics.Metrics;

using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

// ADR-0025: the components the package builds record on an OpenUrzednik.MF.WhiteList.FlatFile meter on every target, .NET Framework
// included: the container's IMeterFactory meter when it has one (always on .NET, through AddHttpClient), else the shared one. Other
// tests record on meters of that name at the same time, so each test listens to its own factory's meter.
public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFile_ContainerWithAMeterFactory_EveryComponentRecordsOnItsMeter()
    {
        // Arrange: a factory of the app's own, registered before AddHttpClient could add the default one.
        using var factory = new TestMeterFactory();
        using var provider = BuildProvider(configureServices: services => services.AddSingleton<IMeterFactory>(factory));
        using var listener = ListenToFlatFileOperations(factory, out var operations);

        // Act
        await RefreshAsync(provider);
        await provider.GetRequiredService<IWhiteListFlatFileVerifier>().CheckNipBankAccountAsync(Nip, Account, Day, Token);

        // Assert
        List<string> recorded;
        lock (operations)
            recorded = [.. operations];
        recorded.ShouldBe(
            ["mf_white_list_flat_file.download.download", "mf_white_list_flat_file.refresh.import", "mf_white_list_flat_file.refresh.refresh",
                "mf_white_list_flat_file.check.nip_bank_account"],
            ignoreOrder: true);
    }

    [Fact]
    public async Task AddKeyedOpenUrzednikMFWhiteListFlatFile_ContainerWithAMeterFactory_RecordsOnItsMeter()
    {
        // Arrange
        using var factory = new TestMeterFactory();
        var services = new ServiceCollection();
        services.AddSingleton<IMeterFactory>(factory);
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant");
        using var provider = services.BuildServiceProvider();
        using var listener = ListenToFlatFileOperations(factory, out var operations);

        // Act: a check of a day the store doesn't have, which needs no refresh.
        await provider.GetRequiredKeyedService<IWhiteListFlatFileVerifier>("tenant").CheckNipAsync(Nip, Day, Token);

        // Assert
        lock (operations)
            operations.ShouldBe(["mf_white_list_flat_file.check.nip"]);
    }

    // The operations recorded on the OpenUrzednik.MF.WhiteList.FlatFile meter of one factory.
    private static MeterListener ListenToFlatFileOperations(IMeterFactory factory, out List<string> operations)
    {
        var recorded = operations = [];
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == WhiteListFlatFileTelemetry.SourceName && ReferenceEquals(instrument.Meter.Scope, factory))
                    l.EnableMeasurementEvents(instrument);
            },
        };
        listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "openurzednik.operation" && tag.Value is string operation)
                {
                    lock (recorded)
                        recorded.Add(operation);
                }
            }
        });
        listener.Start();
        return listener;
    }
}
