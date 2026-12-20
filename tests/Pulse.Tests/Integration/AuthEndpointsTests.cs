using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Pulse.Api.Users;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class AuthEndpointsTests(ApiFactory factory)
{
    private readonly HttpClient _anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Theory]
    [InlineData("GET", "/api/monitors")]
    [InlineData("GET", "/api/monitors/1")]
    [InlineData("POST", "/api/monitors")]
    [InlineData("PUT", "/api/monitors/1")]
    [InlineData("DELETE", "/api/monitors/1")]
    [InlineData("GET", "/api/status")]
    [InlineData("GET", "/api/auth/me")]
    [InlineData("GET", "/api/users")]
    [InlineData("DELETE", "/api/users/1")]
    [InlineData("GET", "/api/me/telegram")]
    [InlineData("PUT", "/api/me/telegram")]
    [InlineData("DELETE", "/api/me/telegram")]
    public async Task Api_without_cookie_returns_401_not_redirect(string method, string path)
    {
        var response = await _anonymous.SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new { }),
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Login_sets_protected_cookie_and_signs_in()
    {
        var response = await LoginAsync(_anonymous, ApiFactory.OwnerLogin, ApiFactory.OwnerPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("pulse_auth=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("expires=", cookie);

        Assert.Equal(new MeResponse(ApiFactory.OwnerLogin, IsOwner: true),
            await _anonymous.GetFromJsonAsync<MeResponse>("/api/auth/me"));
    }

    [Fact]
    public async Task Login_ignores_case_and_spaces()
    {
        var response = await LoginAsync(_anonymous, $"  {ApiFactory.OwnerLogin.ToUpperInvariant()} ", ApiFactory.OwnerPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_login_look_the_same()
    {
        var wrongPassword = await LoginAsync(_anonymous, ApiFactory.OwnerLogin, "wrong");
        var unknownLogin = await LoginAsync(_anonymous, "nobody", ApiFactory.OwnerPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownLogin.StatusCode);
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), await unknownLogin.Content.ReadAsStringAsync());
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Empty_body_fields_return_401()
    {
        var response = await _anonymous.PostAsJsonAsync("/api/auth/login", new { });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_signs_out()
    {
        await LoginAsync(_anonymous, ApiFactory.OwnerLogin, ApiFactory.OwnerPassword);

        var response = await _anonymous.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anonymous.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Login_attempts_over_limit_return_429_even_with_right_password()
    {
        using var app = factory.WithWebHostBuilder(b => b.UseSetting("Auth:LoginAttemptsPerMinute", "2"));
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, ApiFactory.OwnerLogin, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, ApiFactory.OwnerLogin, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, ApiFactory.OwnerLogin, ApiFactory.OwnerPassword)).StatusCode);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string login, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(login, password));
}
