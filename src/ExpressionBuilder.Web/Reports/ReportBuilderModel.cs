namespace TopMarksDevelopment.ExpressionBuilder.Web;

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
    /// The report, as the script writes it: its root's key and its filter, as plain text that is checked
    /// against what the user may see.
    /// </summary>
    public string? Json { get; set; }

    /// <summary>
    /// Checks the posted report for a user: the root must be one they may use, and the filter may only use what
    /// they may see.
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

        var (filter, errors) = new FilterCompiler(
            reports.SchemaFor(root, access),
            reports.Filter
        ).Compile(document.Filter, "filter");

        return new ReportBuildResult(
            filter == null ? null : new ReportPlan(root, filter, context),
            errors
        );
    }

    static ReportBuildResult Refused(string path, string message) =>
        new(null, [new FilterBuildError(path, message)]);
}
