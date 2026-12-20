using Pulse.Api.Users;

namespace Pulse.Tests.Unit;

public class CreateUserRequestTests
{
    private static readonly CreateUserRequest Valid = new("anna", "12345678");

    [Fact]
    public void Valid_request_has_no_errors() => Assert.Empty(Valid.Validate());

    [Theory]
    [InlineData(CreateUserRequest.LoginMinLength, true)]
    [InlineData(CreateUserRequest.LoginMinLength - 1, false)]
    [InlineData(CreateUserRequest.LoginMaxLength, true)]
    [InlineData(CreateUserRequest.LoginMaxLength + 1, false)]
    public void Login_length_bounds(int length, bool valid) =>
        AssertField(Valid with { Login = new string('a', length) }, "login", valid);

    [Theory]
    [InlineData("anna.k-2_x", true)]
    [InlineData("  Anna  ", true)]
    [InlineData("an na", false)]
    [InlineData("анна", false)]
    [InlineData("anna@mail", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Login_characters(string? login, bool valid) =>
        AssertField(Valid with { Login = login }, "login", valid);

    [Theory]
    [InlineData(CreateUserRequest.PasswordMinLength, true)]
    [InlineData(CreateUserRequest.PasswordMinLength - 1, false)]
    [InlineData(CreateUserRequest.PasswordMaxLength, true)]
    [InlineData(CreateUserRequest.PasswordMaxLength + 1, false)]
    public void Password_length_bounds(int length, bool valid) =>
        AssertField(Valid with { Password = new string('p', length) }, "password", valid);

    [Fact]
    public void Missing_password_is_invalid() => AssertField(Valid with { Password = null }, "password", valid: false);

    private static void AssertField(CreateUserRequest request, string field, bool valid) =>
        Assert.Equal(valid, !request.Validate().ContainsKey(field));
}
