namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// The posted form of a report: what it reports on and its filter.
/// </summary>
/// <remarks>
/// <code>
/// { "version": 2, "root": "orders", "filter": { "type": "group", "connector": "And", "items": [ ... ] } }
/// </code>
/// <c>filter</c> is the <c>root</c> of a <see cref="FilterDocument"/> (version 1), read by the same compiler;
/// <c>root</c> is now the key of a <see cref="ReportRoot"/>, which is why this is version 2. Unlike version 1, a
/// member that is not understood, at any level, refuses the whole document: a saved report must not run as
/// something other than what it says, and it lets members be added later without a new version.
/// </remarks>
sealed class ReportDocument
{
    public const int CurrentVersion = 2;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 64,
    };

    public int Version { get; set; }

    /// <summary>The key of the root.</summary>
    public string? Root { get; set; }

    /// <summary>The filter's root group.</summary>
    public FilterNode? Filter { get; set; }
}
