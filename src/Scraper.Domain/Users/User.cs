namespace Scraper.Domain.Users;

/// <summary>
/// An API user. The users are seeded from environment variables by the migrator (ADR 0008); only a salted password hash
/// is stored, never the password.
/// </summary>
public sealed class User
{
    public const int MaxUsernameLength = 64;

    private User()
    {
    }

    public Guid Id { get; private set; }

    public string Username { get; private set; } = null!;

    public string PasswordHash { get; private set; } = null!;

    public UserRole Role { get; private set; }

    public static User Create(string username, string passwordHash, UserRole role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(username.Length, MaxUsernameLength);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        return new User { Id = Guid.CreateVersion7(), Username = username, PasswordHash = passwordHash, Role = role };
    }
}
