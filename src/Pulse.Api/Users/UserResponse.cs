namespace Pulse.Api.Users;

public record UserResponse(int Id, string Login, bool IsOwner, DateTimeOffset CreatedAt)
{
    public static UserResponse From(User u) => new(u.Id, u.Login, u.IsOwner, u.CreatedAt);
}
