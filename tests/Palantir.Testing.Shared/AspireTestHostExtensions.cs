using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace Palantir.Testing.Shared;

/// <summary>
/// Shared helpers for booting the Aspire AppHost in test mode and creating deterministic HTTP clients.
/// </summary>
public static class AspireTestHostExtensions
{
    public static readonly string[] TestModeArgs = ["--Palantir:TestMode=true"];

    public static async Task<DistributedApplication> StartAndWaitHealthyAsync(
        this IDistributedApplicationTestingBuilder appHostBuilder,
        IEnumerable<string> requiredResources,
        CancellationToken cancellationToken)
    {
        var app = await appHostBuilder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        await Task.WhenAll(requiredResources.Select(resourceName =>
            app.ResourceNotifications.WaitForResourceHealthyAsync(resourceName, cancellationToken)));

        return app;
    }

    public static HttpClient CreateHttpEndpointClient(
        this DistributedApplication app,
        string resourceName) =>
        app.CreateHttpClient(resourceName, "http");
}
