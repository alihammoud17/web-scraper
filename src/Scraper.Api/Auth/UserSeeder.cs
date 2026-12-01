using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Auth;

/// <summary>The two seeded users' passwords, from <c>Seed__AdminPassword</c> and <c>Seed__ViewerPassword</c>.</summary>
public sealed record SeedPasswords(string Admin, string Viewer)
{
    public static SeedPasswords FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new SeedPasswords(Required(configuration, "Seed:AdminPassword"), Required(configuration, "Seed:ViewerPassword"));
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"{key.Replace(":", "__", StringComparison.Ordinal)} is not set.");
}

/// <summary>
/// Writes the users <c>admin</c> and <c>viewer</c> with PBKDF2 hashes of their passwords (ASP.NET Core's
/// <see cref="PasswordHasher{TUser}"/>: salted, iterated HMAC-SHA512). Run by the migrator (<c>--migrate-only</c>)
/// right after the migrations. Each user is an upsert on the username, so re-running is harmless and a password changed
/// in <c>.env</c> takes effect on the next <c>docker compose up</c>.
/// </summary>
public sealed class UserSeeder(ScraperDbContext db, IPasswordHasher<User> hasher)
{
    public const string AdminUsername = "admin";
    public const string ViewerUsername = "viewer";

    public async Task SeedAsync(SeedPasswords passwords, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(passwords);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwords.Admin);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwords.Viewer);

        User[] users =
        [
            Hashed(AdminUsername, passwords.Admin, UserRole.Admin),
            Hashed(ViewerUsername, passwords.Viewer, UserRole.Viewer),
        ];
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var user in users)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO users (id, username, password_hash, role)
                VALUES ({user.Id}, {user.Username}, {user.PasswordHash}, {user.Role.ToString()})
                ON CONFLICT (username) DO UPDATE SET password_hash = excluded.password_hash, role = excluded.role
                """, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    // PasswordHasher ignores the user argument; the hash depends only on the password and a fresh random salt.
    private User Hashed(string username, string password, UserRole role) =>
        User.Create(username, hasher.HashPassword(null!, password), role);
}
