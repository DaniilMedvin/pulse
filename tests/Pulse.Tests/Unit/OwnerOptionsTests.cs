using System.ComponentModel.DataAnnotations;
using Pulse.Api.Users;

namespace Pulse.Tests.Unit;

public class OwnerOptionsTests
{
    private static readonly string Hash = Passwords.Hash("secret");

    [Theory]
    [InlineData("", "", true, false)]
    [InlineData("   ", "   ", true, false)]
    [InlineData("owner", "hash", true, true)]
    [InlineData("owner", "", false, true)]
    [InlineData("owner", "secret", false, true)]
    [InlineData("", "hash", false, false)]
    [InlineData("   ", "hash", false, false)]
    public void Login_and_hash_go_together(string login, string passwordHash, bool valid, bool enabled)
    {
        var options = new OwnerOptions { Login = login, PasswordHash = passwordHash == "hash" ? Hash : passwordHash };

        Assert.Equal(valid, Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true));
        Assert.Equal(enabled, options.Enabled);
    }
}
