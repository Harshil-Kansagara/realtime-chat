using System.ComponentModel.DataAnnotations;

namespace RealtimeChat.Api.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    [Required, MinLength(32, ErrorMessage = "Jwt:Key must be at least 32 characters.")]
    public string Key { get; init; } = "";

    [Required]
    public string Issuer { get; init; } = "realtime-chat";

    [Required]
    public string Audience { get; init; } = "realtime-chat";

    [Range(1, 168)]
    public int LifetimeHours { get; init; } = 12;
}
