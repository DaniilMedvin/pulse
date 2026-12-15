namespace Pulse.Tests.Integration;

// Один контейнер PostgreSQL на все интеграционные классы; тесты коллекции идут последовательно
[CollectionDefinition(Name)]
public class IntegrationCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Integration";
}
