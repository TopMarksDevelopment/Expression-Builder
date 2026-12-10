namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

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
/// var rows = await result.Plan!.Source().Cast&lt;object&gt;().Take(50).ToListAsync();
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
    /// Checks the posted report for a user: the root must be one they may use, and the filter, the columns and the
    /// order may only use what they may see.
    /// </summary>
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

        if (string.IsNullOrWhiteSpace(Json))
            return Refused(
                "",
                "The report is not in a form that is understood."
            );

        if (Json.Length > reports.Filter.MaxPayloadLength)
            return Refused("", "The report is too large.");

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
            return Refused("", "The report could not be read.");
        }

        if (
            document?.Filter == null
            || document.Version != ReportDocument.CurrentVersion
        )
            return Refused(
                "",
                "The report is not in a form that is understood."
            );

        var access = reports.AccessFor(context);
        var root = reports.Find(document.Root, context, access);

        // The same for a root that does not exist and one the user may not use
        if (root == null)
            return Refused(
                "root",
                "That is not something that can be reported on."
            );

        // One schema, the user's, is the gate for the filter, the columns and the order alike
        var schema = reports.SchemaFor(root, access);
        var (filter, filterErrors) = new FilterCompiler(
            schema,
            reports.Filter
        ).Compile(document.Filter, "filter");
        var errors = new List<FilterBuildError>(filterErrors);
        var columns = Columns(document.Columns, schema, reports, errors);
        var sort = Sort(document.Sort, schema, reports, errors);

        return new ReportBuildResult(
            filter == null || errors.Count > 0
                ? null
                : new ReportPlan(root, filter, columns, sort, context),
            errors
        );
    }

    static List<FieldSchema> Columns(
        List<ReportColumnNode?>? posted,
        FilterSchema schema,
        ReportBuilderOptions reports,
        List<FilterBuildError> errors
    )
    {
        var columns = new List<FieldSchema>();

        if (posted == null)
            return columns;

        // Before anything is looked up: the count is what bounds the work
        if (posted.Count > reports.MaxColumns)
        {
            errors.Add(
                new(
                    "columns",
                    $"A report can show up to {reports.MaxColumns} columns."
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
                errors
            );

            if (field == null)
                continue;

            if (columns.Any(c => c.Path == field.Path))
                errors.Add(new(path, $"\"{field.Path}\" is already a column."));
            else
                columns.Add(field);
        }

        return columns;
    }

    static List<ReportSort> Sort(
        List<ReportSortNode?>? posted,
        FilterSchema schema,
        ReportBuilderOptions reports,
        List<FilterBuildError> errors
    )
    {
        var sort = new List<ReportSort>();

        if (posted == null)
            return sort;

        if (posted.Count > reports.MaxSorts)
        {
            errors.Add(
                new(
                    "sort",
                    $"A report can be sorted by up to {reports.MaxSorts} properties."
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
                errors
            );
            ListSortDirection? direction = posted[i]?.Direction switch
            {
                "Asc" => ListSortDirection.Ascending,
                "Desc" => ListSortDirection.Descending,
                _ => null,
            };

            if (direction == null)
                errors.Add(new(path, "Choose to sort up or down."));

            if (field == null || direction == null)
                continue;

            if (sort.Any(s => s.Field.Path == field.Path))
                errors.Add(
                    new(path, $"\"{field.Path}\" is already sorted by.")
                );
            else
                sort.Add(new ReportSort(field, direction.Value));
        }

        return sort;
    }

    /// <summary>
    /// A value the schema built for the user offers at a path: a property of the root or of a class reached through
    /// relationships, never a relationship or a collection itself. Anything else, hidden or missing, gets the same
    /// message, so what is hidden can't be told from what does not exist.
    /// </summary>
    static FieldSchema? Value(
        FilterSchema schema,
        string? posted,
        string path,
        string refusal,
        List<FilterBuildError> errors
    )
    {
        var field = string.IsNullOrEmpty(posted)
            ? null
            : schema.FindField(schema.Root, posted);

        if (field is { Kind: not (FieldKind.Object or FieldKind.Collection) })
            return field;

        errors.Add(new(path, $"\"{posted}\" {refusal}."));

        return null;
    }

    static ReportBuildResult Refused(string path, string message) =>
        new(null, [new FilterBuildError(path, message)]);
}
