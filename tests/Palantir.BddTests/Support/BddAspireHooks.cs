using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Palantir.Constants;
using Palantir.Testing.Shared;
using Reqnroll;

namespace Palantir.BddTests.Support;

[Binding]
public sealed class BddAspireHooks
{
    private static DistributedApplication? _app;

    public static HttpClient OmsClient { get; private set; } = default!;
    public static HttpClient RiskClient { get; private set; } = default!;
    public static HttpClient AuditClient { get; private set; } = default!;

    [BeforeTestRun]
    public static async Task StartAspireAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.Palantir_AppHost>(AspireTestHostExtensions.TestModeArgs, cts.Token);

        _app = await builder.StartAndWaitHealthyAsync(
            [
                AspireResourceNames.OmsService,
                AspireResourceNames.RiskService,
                AspireResourceNames.AuditService
            ],
            cts.Token);

        OmsClient = _app.CreateHttpEndpointClient(AspireResourceNames.OmsService);
        RiskClient = _app.CreateHttpEndpointClient(AspireResourceNames.RiskService);
        AuditClient = _app.CreateHttpEndpointClient(AspireResourceNames.AuditService);
    }

    [AfterTestRun]
    public static async Task StopAspireAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
