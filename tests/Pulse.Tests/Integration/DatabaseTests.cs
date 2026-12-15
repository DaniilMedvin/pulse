using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Data;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class DatabaseTests(ApiFactory factory)
{
    [Fact]
    public async Task Startup_applies_all_migrations()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
