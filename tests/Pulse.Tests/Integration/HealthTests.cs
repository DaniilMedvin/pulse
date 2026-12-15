using System.Net;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class HealthTests(ApiFactory factory)
{
    [Fact]
    public async Task Health_returns_200_Healthy()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
