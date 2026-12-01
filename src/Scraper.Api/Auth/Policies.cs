using Microsoft.AspNetCore.Authorization;

namespace Scraper.Api.Auth;

/// <summary>
/// The two authorization policies (ADR 0008). <see cref="Viewer"/> admits viewers and admins, so an admin can call every
/// viewer endpoint; <see cref="Admin"/> admits admins only. The fallback policy requires an authenticated user, so an
/// endpoint mapped without a policy is still closed; only <c>/health</c>, <c>/auth/token</c> and the API docs opt out.
/// </summary>
public static class Policies
{
    public const string Viewer = "viewer";
    public const string Admin = "admin";

    public static void Configure(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AddPolicy(Viewer, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Viewer, Roles.Admin));
        options.AddPolicy(Admin, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Admin));
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }
}
