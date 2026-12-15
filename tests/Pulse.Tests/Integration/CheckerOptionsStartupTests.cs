using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class CheckerOptionsStartupTests(ApiFactory factory)
{
    [Fact]
    public void Invalid_checker_options_fail_startup()
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("Checker:TimeoutSeconds", "0"));

        var ex = Assert.Throws<OptionsValidationException>(() => broken.CreateClient());
        Assert.Contains("TimeoutSeconds", ex.Message);
    }
}
