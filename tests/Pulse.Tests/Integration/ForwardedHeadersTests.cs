using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class ForwardedHeadersTests(ApiFactory factory)
{
    private const string ProxyNetwork = "172.30.0.0/24";
    private const string LastInNetwork = "172.30.0.255";
    private const string FirstOutOfNetwork = "172.30.1.0";

    private WebApplicationFactory<Program> App(string? network = ProxyNetwork, int attempts = 1000) =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("ForwardedHeaders:KnownNetwork", network ?? "");
            b.UseSetting("Auth:LoginAttemptsPerMinute", attempts.ToString());
        });

    // HttpClient тестового сервера не задаёт адрес соединения — запрос собираем сами, как его увидел бы Kestrel от nginx
    private static Task<HttpContext> LoginAsync(WebApplicationFactory<Program> app, string remoteIp,
        string? forwardedFor = null, string? forwardedProto = null, string password = ApiFactory.OwnerPassword) =>
        app.Server.SendAsync(c =>
        {
            c.Request.Method = HttpMethods.Post;
            c.Request.Path = "/api/auth/login";
            c.Request.ContentType = "application/json";
            var body = JsonSerializer.SerializeToUtf8Bytes(new { login = ApiFactory.OwnerLogin, password });
            c.Request.Body = new MemoryStream(body);
            c.Request.ContentLength = body.Length;
            c.Features.Set<IHttpRequestBodyDetectionFeature>(new HasBody());
            c.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
            if (forwardedFor is not null)
                c.Request.Headers["X-Forwarded-For"] = forwardedFor;
            if (forwardedProto is not null)
                c.Request.Headers["X-Forwarded-Proto"] = forwardedProto;
        });

    // Собранный вручную запрос тестовый сервер считает запросом без тела, и Minimal API не читает JSON
    private sealed class HasBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    private static bool CookieIsSecure(HttpContext c) =>
        c.Response.Headers.SetCookie.Any(h => h!.StartsWith("pulse_auth=") && h.Contains("secure", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public async Task Https_from_proxy_network_makes_cookie_secure()
    {
        var context = await LoginAsync(App(), LastInNetwork, "203.0.113.5", "https");

        Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
        Assert.True(CookieIsSecure(context));
    }

    [Fact]
    public async Task Https_header_from_outside_proxy_network_is_ignored()
    {
        var context = await LoginAsync(App(), FirstOutOfNetwork, "203.0.113.5", "https");

        Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
        Assert.False(CookieIsSecure(context));
    }

    [Fact]
    public async Task Without_known_network_headers_are_ignored()
    {
        var context = await LoginAsync(App(network: null), LastInNetwork, "203.0.113.5", "https");

        Assert.False(CookieIsSecure(context));
    }

    [Fact]
    public async Task Behind_proxy_login_limit_is_per_client_not_per_proxy()
    {
        var app = App(attempts: 1);

        Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(app, LastInNetwork, "203.0.113.1", password: "wrong")).Response.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, (await LoginAsync(app, LastInNetwork, "203.0.113.1")).Response.StatusCode);
        Assert.Equal(StatusCodes.Status204NoContent, (await LoginAsync(app, LastInNetwork, "203.0.113.2")).Response.StatusCode);
    }

    [Fact]
    public async Task Client_outside_proxy_network_cannot_dodge_limit_with_forwarded_for()
    {
        var app = App(attempts: 1);

        Assert.Equal(StatusCodes.Status401Unauthorized, (await LoginAsync(app, FirstOutOfNetwork, "203.0.113.1", password: "wrong")).Response.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, (await LoginAsync(app, FirstOutOfNetwork, "203.0.113.2")).Response.StatusCode);
    }
}
