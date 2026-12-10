namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// The posted form of a report: what it reports on, its filter, its columns and its order.
/// </summary>
/// <remarks>
/// <code>
/// { "version": 2, "root": "orders", "filter": { "type": "group", "connector": "And", "items": [ ... ] },
///   "columns": [ { "field": "Reference" } ], "sort": [ { "field": "Placed", "direction": "Desc" } ] }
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

    /// <summary>The columns, in order. Missing is none (a report from before columns could be chosen).</summary>
    public List<ReportColumnNode?>? Columns { get; set; }

    /// <summary>The order of the rows, most significant first. Missing is none.</summary>
    public List<ReportSortNode?>? Sort { get; set; }
}

/// <summary>A column: the path of a property, as the filter's conditions name one.</summary>
sealed class ReportColumnNode
{
    public string? Field { get; set; }
}

/// <summary>A key to order the rows by: the path of a property, and <c>Asc</c> or <c>Desc</c>.</summary>
sealed class ReportSortNode
{
    public string? Field { get; set; }

    // Text, not the enum: an enum would also read 0 and 1, and "unknown is refused" (R5) is about values too
    public string? Direction { get; set; }
}
