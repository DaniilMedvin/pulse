using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Pulse.Api.Users;

namespace Pulse.Tests.Integration;

// База общая: у каждого теста свои логины со случайным хвостом
[Collection(IntegrationCollection.Name)]
public class UserEndpointsTests(ApiFactory factory)
{
    private const string Password = "user-password";

    private readonly HttpClient _owner = factory.CreateOwnerClient();

    [Fact]
    public async Task Owner_creates_user_who_can_sign_in()
    {
        var login = NewLogin();

        var response = await _owner.PostAsJsonAsync("/api/users", new CreateUserRequest($" {login.ToUpperInvariant()} ", Password));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
        var created = (await response.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal((login, false), (created.Login, created.IsOwner));

        var user = factory.CreateSignedInClient(login, Password);
        Assert.Equal(new MeResponse(login, IsOwner: false), await user.GetFromJsonAsync<MeResponse>("/api/auth/me"));
    }

    [Fact]
    public async Task List_contains_owner_and_created_user()
    {
        var login = await CreateUserAsync();

        var users = (await _owner.GetFromJsonAsync<List<UserResponse>>("/api/users"))!;

        Assert.Contains(users, u => u.Login == ApiFactory.OwnerLogin && u.IsOwner);
        Assert.Contains(users, u => u.Login == login && !u.IsOwner);
    }

    [Fact]
    public async Task Taken_login_returns_validation_problem()
    {
        var login = await CreateUserAsync();

        var response = await _owner.PostAsJsonAsync("/api/users", new CreateUserRequest(login.ToUpperInvariant(), Password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("login", problem.Errors.Keys);
    }

    // Гонка: оба запроса проходят проверку до INSERT, второй упирается в уникальный индекс — должен быть 400, не 500
    [Fact]
    public async Task Simultaneous_same_login_creates_one_user()
    {
        var login = NewLogin();
        var clients = Enumerable.Range(0, 10).Select(_ => factory.CreateOwnerClient()).ToList();
        foreach (var client in clients)
            await client.GetAsync("/api/auth/me");

        var responses = await Task.WhenAll(clients.Select(c => c.PostAsJsonAsync("/api/users", new CreateUserRequest(login, Password))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
    }

    [Fact]
    public async Task Invalid_request_returns_validation_problem()
    {
        var response = await _owner.PostAsJsonAsync("/api/users", new CreateUserRequest("a", "short"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Equal(["login", "password"], problem.Errors.Keys.Order());
    }

    [Theory]
    [InlineData("GET", "/api/users")]
    [InlineData("POST", "/api/users")]
    [InlineData("DELETE", "/api/users/1")]
    public async Task Regular_user_gets_403(string method, string path)
    {
        var user = factory.CreateSignedInClient(await CreateUserAsync(), Password);

        var response = await user.SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new CreateUserRequest(NewLogin(), Password)),
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Deleted_user_is_signed_out_at_once()
    {
        var login = await CreateUserAsync();
        var user = factory.CreateSignedInClient(login, Password);
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/auth/me")).StatusCode);

        var users = (await _owner.GetFromJsonAsync<List<UserResponse>>("/api/users"))!;
        var response = await _owner.DeleteAsync($"/api/users/{users.Single(u => u.Login == login).Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Owner_cannot_be_deleted()
    {
        var users = (await _owner.GetFromJsonAsync<List<UserResponse>>("/api/users"))!;

        var response = await _owner.DeleteAsync($"/api/users/{users.Single(u => u.IsOwner).Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _owner.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Deleting_missing_user_returns_404()
    {
        var response = await _owner.DeleteAsync("/api/users/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string NewLogin() => $"u-{Guid.NewGuid():N}"[..12];

    private async Task<string> CreateUserAsync()
    {
        var login = NewLogin();
        (await _owner.PostAsJsonAsync("/api/users", new CreateUserRequest(login, Password))).EnsureSuccessStatusCode();
        return login;
    }
}
