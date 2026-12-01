namespace Scraper.Domain.Users;

/// <summary>The brief's two roles (ADR 0008): an admin manages crawls and the dead-letter queue; a viewer only reads.</summary>
public enum UserRole
{
    Admin,
    Viewer,
}
