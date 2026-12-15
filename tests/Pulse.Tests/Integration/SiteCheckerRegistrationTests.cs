using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Checks;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class SiteCheckerRegistrationTests(ApiFactory factory)
{
    [Fact]
    public async Task Registered_checker_sends_user_agent_and_has_no_builtin_timeout()
    {
        HttpRequestMessage? sent = null;
        var stub = new StubHandler((request, _) =>
        {
            sent = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var app = factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
            services.AddHttpClient<SiteChecker>().ConfigurePrimaryHttpMessageHandler(() => stub)));

        var result = await app.Services.GetRequiredService<SiteChecker>()
            .CheckAsync("https://example.com", 200, CancellationToken.None);

        Assert.True(result.IsUp);
        Assert.Equal("Pulse/1.0", sent!.Headers.UserAgent.ToString());
        var http = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(SiteChecker));
        Assert.Equal(Timeout.InfiniteTimeSpan, http.Timeout);
    }
}
