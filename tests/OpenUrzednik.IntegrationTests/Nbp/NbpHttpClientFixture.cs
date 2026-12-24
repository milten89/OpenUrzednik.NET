using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.IntegrationTests.Nbp;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "The public test classes take it as an xUnit class fixture.")]
public sealed class NbpHttpClientFixture : IDisposable
{
    public HttpClient HttpClient { get; }

    public NbpHttpClientFixture()
        => HttpClient = new HttpClient();

    public void Dispose()
        => HttpClient.Dispose();
}
