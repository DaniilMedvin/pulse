using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

namespace Pulse.Tests.Integration;

public static class OwnerClient
{
    // Клиент, вошедший владельцем ApiFactory. Cookie хранит CookieContainerHandler, как браузер
    public static HttpClient CreateOwnerClient(this WebApplicationFactory<Program> app) =>
        app.CreateDefaultClient(new SignInHandler(), new CookieContainerHandler());

    // Вход перед первым запросом, а не при создании: клиенты создаются в конструкторах тестов, а вход асинхронный
    private sealed class SignInHandler : DelegatingHandler
    {
        private bool _signedIn;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!_signedIn)
            {
                using var login = new HttpRequestMessage(HttpMethod.Post, new Uri(request.RequestUri!, "/api/auth/login"))
                {
                    Content = JsonContent.Create(new { login = ApiFactory.OwnerLogin, password = ApiFactory.OwnerPassword }),
                };
                (await base.SendAsync(login, cancellationToken)).EnsureSuccessStatusCode();
                _signedIn = true;
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }
}
