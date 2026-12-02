using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Auth;

/// <summary><c>POST /auth/token</c>: exchanges a seeded user's username and password for a JWT (ADR 0008).</summary>
public static class AuthEndpoints
{
    private const string InvalidCredentials = "Invalid username or password.";

    // Checked when the username is unknown, so a wrong username costs the same PBKDF2 work as a wrong password and the
    // response time doesn't reveal which usernames exist.
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString()));

    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/token", IssueTokenAsync)
            .AllowAnonymous()
            .WithName("IssueToken")
            .WithTags("Auth")
            .WithSummary("Exchange a username and password for a bearer token (60 minutes).")
            .Produces<TokenResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return app;
    }

    private static async Task<IResult> IssueTokenAsync(
        TokenRequest request, ScraperDbContext db, IPasswordHasher<User> hasher, TokenService tokens, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Username))
        {
            errors["username"] = ["Required."];
        }
        if (string.IsNullOrEmpty(request.Password))
        {
            errors["password"] = ["Required."];
        }
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username == request.Username, cancellationToken);
        var verification = hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? DummyHash.Value, request.Password);
        if (user is null || verification == PasswordVerificationResult.Failed)
        {
            return Results.Problem(InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized");
        }
        return Results.Ok(tokens.Issue(user));
    }
}
