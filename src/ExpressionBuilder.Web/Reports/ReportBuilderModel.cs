namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// What the report builder posts. Put one on your page model or view model, post the form, then check it with
/// <see cref="Build"/>.
/// </summary>
/// <example>
/// <code>
/// var context = new ReportContext(User, HttpContext.RequestServices);
/// var result = report.Build(context);
///
/// if (!result.Succeeded)
///     return BadRequest(result.Errors);
///
/// var query = result.Plan!.Compose();
/// using var limit = query.LinkToken(HttpContext.RequestAborted);
///
/// var page = query.ToPage(await query.Page.ToListAsync(limit.Token));
/// </code>
/// </example>
public sealed class ReportBuilderModel
{
    /// <summary>
    /// The report, as the script writes it: its root's key, its filter, its columns and its order, as plain text
    /// that is checked against what the user may see.
    /// </summary>
    public string? Json { get; set; }

    /// <summary>
    /// The page of the report to show, from 1: what the pager's buttons post. It is not part of the report (a saved
    /// report has no page), and a page further than <see cref="ReportBuilderOptions.MaxOffset"/> allows is refused.
    /// </summary>
    public int Page { get; set; } = 1;

    /// <summary>
    /// Checks the posted report for a user: the root must be one they may use, and the filter, the columns and the
    /// order may only use what they may see. There must be at least one column, and the <see cref="Page"/> must be
    /// within the limit.
    /// </summary>
    /// <remarks>
    /// A refusal is logged, with what was refused and why, at <see cref="ReportBuilderOptions.RefusalLogLevel"/>
    /// through the request's <c>ILoggerFactory</c> (category <c>TopMarksDevelopment.ExpressionBuilder.Web.Reports</c>).
    /// The user's message does not say whether a root or a property is missing or hidden from them; the log does.
    /// </remarks>
    /// <param name="context">The user and their request</param>
    /// <returns>The report, or what was wrong with what was posted</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="ReportBuilderServiceCollectionExtensions.AddReportBuilder"/> was not called
    /// </exception>
    public ReportBuildResult Build(ReportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var reports = context.Services.GetService<ReportBuilderOptions>()
            ?? throw new InvalidOperationException(
                "The report builder is not registered. Call services.AddReportBuilder(…) at start-up."
            );
        var log = new Refusals(reports, context, Json);

        if (string.IsNullOrWhiteSpace(Json))
            return log.Refused(
                null,
                "",
                "The report is not in a form that is understood.",
                "nothing was posted"
            );

        if (Json.Length > reports.Filter.MaxPayloadLength)
            return log.Refused(
                null,
                "",
                "The report is too large.",
                "it is larger than the filter's MaxPayloadLength"
            );

        ReportDocument? document;

        try
        {
            document = JsonSerializer.Deserialize<ReportDocument>(
                Json,
                ReportDocument.JsonOptions
            );
        }
        catch (JsonException)
        {
            // Including a member that is not understood, anywhere in it
            return log.Refused(
                null,
                "",
                "The report could not be read.",
                "it is not JSON, or has a member that is not understood"
            );
        }

        if (
            document?.Filter == null
            || document.Version != ReportDocument.CurrentVersion
        )
            return log.Refused(
                null,
                "",
                "The report is not in a form that is understood.",
                "it has no filter, or is not version 2"
            );

        var access = reports.AccessFor(context);
        var root = reports.Find(document.Root, context, access);

        // The same for a root that does not exist and one the user may not use
        if (root == null)
            return log.Refused(
                document.Root,
                "root",
                "That is not something that can be reported on.",
                reports.WhyNotFound(document.Root, context, access)
            );

        log.Root = root.Key;

        // One schema, the user's, is the gate for the filter, the columns and the order alike
        var schema = reports.SchemaFor(root, access);
        var compiler = new FilterCompiler(schema, reports.Filter);
        var (filter, filterErrors) = compiler.Compile(
            document.Filter,
            "filter"
        );
        var errors = new List<FilterBuildError>(filterErrors);
        var columns = Columns(document.Columns, schema, reports, errors, log);
        var sort = Sort(document.Sort, schema, reports, errors, log);

        foreach (var refused in compiler.RefusedFields)
            log.Field(refused.Path, refused.Field, schema, refused.TypeId);

        if (filter is { Count: 0 } && root.RequiresFilter)
            errors.Add(
                log.Error(
                    "filter",
                    $"Add at least one condition: {root.Label} can't be reported on whole.",
                    "the root requires a filter"
                )
            );

        // Paging reads and discards every row before the page, so how far a page can be is limited
        if (Page < 1 || (Page - 1L) * reports.PageSize > reports.MaxOffset)
            errors.Add(
                log.Error(
                    "page",
                    "That page is too far into the report: narrow the filter, or download the report.",
                    "the page is less than 1 or further than MaxOffset"
                )
            );

        // The rest (a value that is not a number, a missing operation…) is logged by where it is, not by its message,
        // which can hold what was posted
        foreach (var error in errors)
            log.Unexplained(error.Path);

        return new ReportBuildResult(
            filter == null || errors.Count > 0
                ? null
                : new ReportPlan(
                    root,
                    filter,
                    columns,
                    sort,
                    context,
                    reports,
                    Page,
                    log.ReportId
                ),
            errors
        );
    }

    static List<FieldSchema> Columns(
        List<ReportColumnNode?>? posted,
        FilterSchema schema,
        ReportBuilderOptions reports,
        List<FilterBuildError> errors,
        Refusals log
    )
    {
        var columns = new List<FieldSchema>();

        // A report shows something: a default set of columns would change what a saved report shows whenever its
        // class changed
        if (posted == null || posted.Count == 0)
        {
            errors.Add(
                log.Error(
                    "columns",
                    "Choose at least one column.",
                    "there are no columns"
                )
            );

            return columns;
        }

        // Before anything is looked up: the count is what bounds the work
        if (posted.Count > reports.MaxColumns)
        {
            errors.Add(
                log.Error(
                    "columns",
                    $"A report can show up to {reports.MaxColumns} columns.",
                    "there are more columns than MaxColumns"
                )
            );

            return columns;
        }

        for (var i = 0; i < posted.Count; i++)
        {
            var path = $"columns[{i}]";
            var field = Value(
                schema,
                posted[i]?.Field,
                path,
                "is not a property that can be shown",
                errors,
                log
            );

            if (field == null)
                continue;

            if (columns.Any(c => c.Path == field.Path))
                errors.Add(
                    log.Error(
                        path,
                        $"\"{field.Path}\" is already a column.",
                        "the column is there twice"
                    )
                );
            else
                columns.Add(field);
        }

        return columns;
    }

    static List<ReportSort> Sort(
        List<ReportSortNode?>? posted,
        FilterSchema schema,
        ReportBuilderOptions reports,
        List<FilterBuildError> errors,
        Refusals log
    )
    {
        var sort = new List<ReportSort>();

        if (posted == null)
            return sort;

        if (posted.Count > reports.MaxSorts)
        {
            errors.Add(
                log.Error(
                    "sort",
                    $"A report can be sorted by up to {reports.MaxSorts} properties.",
                    "there are more sorts than MaxSorts"
                )
            );

            return sort;
        }

        for (var i = 0; i < posted.Count; i++)
        {
            var path = $"sort[{i}]";
            var field = Value(
                schema,
                posted[i]?.Field,
                path,
                "is not a property that can be sorted by",
                errors,
                log
            );
            ListSortDirection? direction = posted[i]?.Direction switch
            {
                "Asc" => ListSortDirection.Ascending,
                "Desc" => ListSortDirection.Descending,
                _ => null,
            };

            if (direction == null)
                errors.Add(
                    log.Error(
                        path,
                        "Choose to sort up or down.",
                        "the direction is not Asc or Desc"
                    )
                );

            if (field == null || direction == null)
                continue;

            if (sort.Any(s => s.Field.Path == field.Path))
                errors.Add(
                    log.Error(
                        path,
                        $"\"{field.Path}\" is already sorted by.",
                        "the property is sorted by twice"
                    )
                );
            else
                sort.Add(new ReportSort(field, direction.Value));
        }

        return sort;
    }

    /// <summary>
    /// A value the schema built for the user offers at a path: a property of the root or of a class reached through
    /// relationships, never a relationship or a collection itself. Anything else, hidden or missing, gets the same
    /// message, so what is hidden can't be told from what does not exist; the log says which.
    /// </summary>
    static FieldSchema? Value(
        FilterSchema schema,
        string? posted,
        string path,
        string refusal,
        List<FilterBuildError> errors,
        Refusals log
    )
    {
        var field = string.IsNullOrEmpty(posted)
            ? null
            : schema.FindField(schema.Root, posted);

        if (field is { Kind: not (FieldKind.Object or FieldKind.Collection) })
            return field;

        errors.Add(new(path, $"\"{posted}\" {refusal}."));
        log.Field(path, posted, schema, schema.Root);

        return null;
    }
}

/// <summary>
/// Logs why a report was refused, which the user's message does not say: one entry for each thing refused, with
/// where it is in the report and the reason, and never a value of the filter.
/// </summary>
sealed class Refusals(
    ReportBuilderOptions reports,
    ReportContext context,
    string? json
)
{
    readonly ILogger _logger = ReportLog.For(context);
    readonly HashSet<string> _explained = [];

    /// <summary>Identifies the report in the log, and in the entries of its runs.</summary>
    public string ReportId { get; } = ReportLog.Id(json);

    /// <summary>The key of the root, once it is found.</summary>
    public string? Root { get; set; }

    public ReportBuildResult Refused(
        string? root,
        string path,
        string message,
        string reason
    )
    {
        Root = root;

        return new(null, [Error(path, message, reason)]);
    }

    public FilterBuildError Error(string path, string message, string reason)
    {
        Log(path, null, reason);

        return new(path, message);
    }

    /// <summary>
    /// A property the user's schema did not offer where it was asked for (a condition, a collection group, a column
    /// or a sort): whether it is hidden from them, not something that can be used there, or not there at all.
    /// </summary>
    public void Field(
        string path,
        string? posted,
        FilterSchema schema,
        string typeId
    )
    {
        string reason;

        if (string.IsNullOrEmpty(posted))
            reason = "no property was named";
        else if (schema.FindField(typeId, posted) != null)
            reason =
                "it is a relationship or a collection, which can't be used there";
        else if (
            schema.Classes.TryGetValue(typeId, out var type)
            && FilterSchema.For(type, reports.Filter) is var everyone
            && everyone.FindField(everyone.Root, posted) != null
        )
            reason = "it is hidden from this user (Restrict)";
        else
            reason =
                "there is no such property, it is excluded for everyone, or the path is too long";

        Log(path, posted, reason);
    }

    /// <summary>Logs an error that nothing above explained, by where it is.</summary>
    public void Unexplained(string path)
    {
        if (!_explained.Contains(path))
            Log(
                path,
                null,
                "the filter's check refused it (the user's message says why)"
            );
    }

    void Log(string path, string? name, string reason)
    {
        _explained.Add(path);
        ReportLog.Refusal(
            _logger,
            reports.RefusalLogLevel,
            ReportId,
            context,
            Root,
            path.Length == 0 ? "report" : path,
            name,
            reason
        );
    }
}
