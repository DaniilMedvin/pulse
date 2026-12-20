using Pulse.Api.Users;

namespace Pulse.Tests.Unit;

public class PasswordsTests
{
    [Fact]
    public void Hash_verifies_only_its_password()
    {
        var hash = Passwords.Hash("correct horse");

        Assert.True(Passwords.Verify(hash, "correct horse"));
        Assert.False(Passwords.Verify(hash, "correct hors"));
    }

    [Fact]
    public void Same_password_gives_different_hashes()
    {
        Assert.NotEqual(Passwords.Hash("secret"), Passwords.Hash("secret"));
    }

    [Fact]
    public void Fresh_hash_is_well_formed()
    {
        Assert.True(Passwords.IsWellFormed(Passwords.Hash("secret")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("secret")]
    [InlineData("not base64 at all!")]
    public void Garbage_is_not_well_formed(string? hash)
    {
        Assert.False(Passwords.IsWellFormed(hash));
    }

    [Fact]
    public void Truncated_hash_is_not_well_formed()
    {
        var hash = Passwords.Hash("secret");
        var bytes = Convert.FromBase64String(hash);

        Assert.False(Passwords.IsWellFormed(Convert.ToBase64String(bytes[..^1])));
    }

    [Fact]
    public void Wrong_marker_is_not_well_formed()
    {
        var bytes = Convert.FromBase64String(Passwords.Hash("secret"));
        bytes[0] = 0x00;

        Assert.False(Passwords.IsWellFormed(Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void Verify_rejects_malformed_hash_without_throwing()
    {
        Assert.False(Passwords.Verify("secret", "secret"));
    }
}
