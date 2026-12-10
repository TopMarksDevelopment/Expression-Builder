namespace ExpressionBuilder.Web.Sample.Data;

using System.Security.Claims;

/// <summary>
/// Who is using the sample. A real app signs users in; the sample has two people in one tenant, and a button on the
/// Reports page to switch between them, kept in a cookie.
/// </summary>
public static class SampleUser
{
    public const string Cookie = "sample-user";
    public const string TenantClaim = "tenant";
    public const string Finance = "Finance";

    /// <summary>The people, by the cookie's value: who they are and their roles.</summary>
    public static readonly IReadOnlyDictionary<
        string,
        (string Name, string[] Roles)
    > People = new Dictionary<string, (string, string[])>
    {
        ["sam"] = ("Sam (Sales)", ["Sales"]),
        ["fran"] = ("Fran (Finance)", ["Sales", Finance]),
    };

    public static ClaimsPrincipal For(string? who)
    {
        var key = who != null && People.ContainsKey(who) ? who : "sam";
        var (name, roles) = People[key];

        return new ClaimsPrincipal(
            new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, key),
                    new Claim(ClaimTypes.Name, name),
                    new Claim(TenantClaim, "1"),
                    .. roles.Select(r => new Claim(ClaimTypes.Role, r)),
                ],
                "Sample"
            )
        );
    }

    public static int Tenant(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(TenantClaim), out var tenant)
            ? tenant
            : 0;
}
