using Scraper.Domain.Users;

namespace Scraper.Api.Auth;

/// <summary>The role names carried in the token's <c>role</c> claim.</summary>
public static class Roles
{
    public const string Admin = "admin";
    public const string Viewer = "viewer";

    public static string Of(UserRole role) => role switch
    {
        UserRole.Admin => Admin,
        UserRole.Viewer => Viewer,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role."),
    };
}
