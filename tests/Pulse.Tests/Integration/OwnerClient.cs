using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

namespace Pulse.Tests.Integration;

public static class OwnerClient
{
    public static HttpClient CreateOwnerClient(this WebApplicationFactory<Program> app) =>
        app.CreateSignedInClient(ApiFactory.OwnerLogin, ApiFactory.OwnerPassword);

    // Клиент, вошедший под логином. Cookie хранит CookieContainerHandler, как браузер
    public static HttpClient CreateSignedInClient(this WebApplicationFactory<Program> app, string login, string password) =>
        app.CreateDefaultClient(new SignInHandler(login, password), new CookieContainerHandler());

    // Вход перед первым запросом, а не при создании: клиенты создаются в конструкторах тестов, а вход асинхронный
    private sealed class SignInHandler(string login, string password) : DelegatingHandler
    {
        private bool _signedIn;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!_signedIn)
            {
                using var signIn = new HttpRequestMessage(HttpMethod.Post, new Uri(request.RequestUri!, "/api/auth/login"))
                {
                    Content = JsonContent.Create(new { login, password }),
                };
                (await base.SendAsync(signIn, cancellationToken)).EnsureSuccessStatusCode();
                _signedIn = true;
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }
}
