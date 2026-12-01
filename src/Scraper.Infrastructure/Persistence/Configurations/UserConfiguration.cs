using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Persistence.Converters;

namespace Scraper.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Username).HasMaxLength(User.MaxUsernameLength);
        // ASP.NET Core's PBKDF2 format (version byte, salt, subkey) in base64: about 84 characters today.
        builder.Property(u => u.PasswordHash).HasMaxLength(256);
        builder.Property(u => u.Role).IsEnumText();

        // Seeding is an upsert: ON CONFLICT (username) DO UPDATE SET password_hash, role.
        builder.HasIndex(u => u.Username).IsUnique();
    }
}
