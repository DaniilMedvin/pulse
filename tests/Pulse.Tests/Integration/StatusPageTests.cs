using System.Net;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class StatusPageTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Root_serves_status_page()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<title>Pulse Status</title>", html);
        Assert.Contains("src=\"app.js\"", html);
        Assert.Contains("id=\"monitor-dialog\"", html);
    }

    // Без входа: страница входа сама — статика, и ей нужны свои скрипт и стили до получения cookie
    [Fact]
    public async Task Login_page_is_served_without_sign_in()
    {
        var response = await _client.GetAsync("/login.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("id=\"login-form\"", html);
        Assert.Contains("src=\"login.js\"", html);
    }

    [Theory]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/login.js", "text/javascript")]
    [InlineData("/styles.css", "text/css")]
    public async Task Page_assets_are_served(string path, string mediaType)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Api_is_not_shadowed_by_static_files()
    {
        var response = await factory.CreateOwnerClient().GetAsync("/api/status");

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }
}
