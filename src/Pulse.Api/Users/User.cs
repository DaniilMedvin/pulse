namespace Pulse.Api.Users;

public class User
{
    public int Id { get; set; }
    public required string Login { get; set; }
    public required string PasswordHash { get; set; }
    public bool IsOwner { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
