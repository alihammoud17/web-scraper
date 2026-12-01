using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Scraper.Api.Auth;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

public sealed class UserSeederTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly PasswordHasher<User> Hasher = new();

    [PostgresFact]
    public async Task Stores_salted_hashes_that_verify_never_the_password()
    {
        await SeedAsync(new SeedPasswords("admin-secret", "viewer-secret"));

        var admin = await FindAsync("admin");
        var viewer = await FindAsync("viewer");
        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.Equal(UserRole.Viewer, viewer.Role);
        Assert.DoesNotContain("admin-secret", admin.PasswordHash, StringComparison.Ordinal);
        Assert.NotEqual(PasswordVerificationResult.Failed, Hasher.VerifyHashedPassword(admin, admin.PasswordHash, "admin-secret"));
        Assert.NotEqual(PasswordVerificationResult.Failed, Hasher.VerifyHashedPassword(viewer, viewer.PasswordHash, "viewer-secret"));
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.VerifyHashedPassword(admin, admin.PasswordHash, "viewer-secret"));
    }

    [PostgresFact]
    public async Task Reseeding_replaces_the_password_and_keeps_one_row_per_user()
    {
        await SeedAsync(new SeedPasswords("old-admin", "old-viewer"));
        await SeedAsync(new SeedPasswords("new-admin", "new-viewer"));
        await SeedAsync(new SeedPasswords("new-admin", "new-viewer"));

        await using var context = database.CreateContext();
        Assert.Equal(2, await context.Users.CountAsync());
        var admin = await FindAsync("admin");
        Assert.NotEqual(PasswordVerificationResult.Failed, Hasher.VerifyHashedPassword(admin, admin.PasswordHash, "new-admin"));
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.VerifyHashedPassword(admin, admin.PasswordHash, "old-admin"));
    }

    [Fact]
    public void A_missing_seed_password_names_its_variable()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:AdminPassword"] = "set", ["Seed:ViewerPassword"] = " " })
            .Build();

        var error = Assert.Throws<InvalidOperationException>(() => SeedPasswords.FromConfiguration(configuration));
        Assert.Equal("Seed__ViewerPassword is not set.", error.Message);
    }

    private async Task SeedAsync(SeedPasswords passwords)
    {
        await using var context = database.CreateContext();
        await new UserSeeder(context, Hasher).SeedAsync(passwords, CancellationToken.None);
    }

    private async Task<User> FindAsync(string username)
    {
        await using var context = database.CreateContext();
        return await context.Users.AsNoTracking().SingleAsync(u => u.Username == username);
    }
}
