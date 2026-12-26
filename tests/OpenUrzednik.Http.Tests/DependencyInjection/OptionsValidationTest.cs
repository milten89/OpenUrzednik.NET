using OpenUrzednik.Http.DependencyInjection;

namespace OpenUrzednik.Http.Tests.DependencyInjection;

// Shared helpers; tests are in one file per method.
public sealed partial class OptionsValidationTest
{
    private sealed class TestOptions;

    // Runs the given check, as a DI package's derived class runs the provider's own checks.
    private sealed class DelegateValidation(Action<TestOptions> check) : OptionsValidation<TestOptions>
    {
        protected override void Check(TestOptions options) => check(options);
    }
}
