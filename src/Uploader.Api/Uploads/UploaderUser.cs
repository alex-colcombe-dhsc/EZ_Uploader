using System.Security.Claims;

namespace Uploader.Api.Uploads;

/// <summary>The signed-in user, read from their Entra access token.</summary>
public sealed record UploaderUser(string ObjectId, string Name, IReadOnlySet<string> Roles)
{
    // Long-form claim types appear when inbound claim mapping is on.
    private const string ObjectIdLong = "http://schemas.microsoft.com/identity/claims/objectidentifier";
    private const string ScopeLong = "http://schemas.microsoft.com/identity/claims/scope";

    public static UploaderUser From(ClaimsPrincipal principal)
    {
        var objectId = principal.FindFirstValue("oid") ?? principal.FindFirstValue(ObjectIdLong) ?? "unknown";
        var name = principal.FindFirstValue("name")
                   ?? principal.FindFirstValue("preferred_username")
                   ?? principal.Identity?.Name
                   ?? "Unknown user";
        var roles = principal.FindAll(c => c.Type is "roles" or ClaimTypes.Role)
            .Select(c => c.Value)
            .ToHashSet(StringComparer.Ordinal);

        return new UploaderUser(objectId, name, roles);
    }

    public bool HasRole(string role) => Roles.Contains(role);

    /// <summary>True if the token carries the delegated scope (rejects app-only tokens).</summary>
    public static bool HasScope(ClaimsPrincipal principal, string scope) =>
        principal.FindAll(c => c.Type is "scp" or ScopeLong)
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);
}
