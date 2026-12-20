using System.ComponentModel.DataAnnotations;

namespace Pulse.Api.Users;

public class AuthOptions
{
    public const string SectionName = "Auth";

    [Range(1, 1000)]
    public int LoginAttemptsPerMinute { get; set; } = 5;
}
