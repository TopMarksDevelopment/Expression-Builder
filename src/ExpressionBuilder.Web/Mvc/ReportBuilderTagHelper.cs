namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// <c>&lt;report-builder for="Report" results="Model.Results" download-action="?handler=Csv" /&gt;</c>: the report
/// builder for a <see cref="ReportBuilderModel"/> on your model. It lists the roots the user may use, as links that
/// choose one with <c>?root=key</c>, and shows the filter builder, the columns and the sort for the chosen root, with
/// only what this user may see; then the buttons that run and download the report, and a page of its results.
/// </summary>
/// <remarks>
/// Add it to your views with <c>@addTagHelper *, TopMarksDevelopment.ExpressionBuilder.Web</c> in
/// <c>_ViewImports.cshtml</c>, after <c>services.AddReportBuilder(…)</c>. Place it inside a <c>&lt;form&gt;</c>; the
/// report is posted with the rest of the form. A <c>?root=</c> that is not one the user may use shows their first
/// root, as one that does not exist does.
/// </remarks>
[HtmlTargetElement(
    "report-builder",
    TagStructure = TagStructure.NormalOrSelfClosing
)]
public sealed class ReportBuilderTagHelper(IHtmlHelper html) : TagHelper
{
    /// <summary>
    /// The query string parameter that chooses a root, as the picker's links set it.
    /// </summary>
    internal const string RootParameter = "root";

    /// <summary>
    /// The <see cref="ReportBuilderModel"/> property to edit, such as <c>Report</c>.
    /// </summary>
    [HtmlAttributeName("for")]
    public ModelExpression? For { get; set; }

    /// <summary>
    /// A page of the report's results to show under it, with a pager whose buttons post the form again with a page
    /// number (<see cref="ReportBuilderModel.Page"/>): what <see cref="ReportQuery.ToPage"/> made. Leave it out
    /// before a report has run.
    /// </summary>
    [HtmlAttributeName("results")]
    public ReportPage? Results { get; set; }

    /// <summary>
    /// Where the <em>Download CSV</em> button posts the report to, such as <c>?handler=Csv</c> for a Razor Page
    /// handler or the URL of an action; that handler returns <see cref="ReportQuery.Csv"/>. Leave it out for no
    /// download button.
    /// </summary>
    [HtmlAttributeName("download-action")]
    public string? DownloadAction { get; set; }

    /// <summary>
    /// Whether to add the stylesheet and scripts (once per page). Turn it off if you bundle them yourself.
    /// </summary>
    [HtmlAttributeName("include-assets")]
    public bool IncludeAssets { get; set; } = true;

    /// <summary>
    /// The context of the view being rendered.
    /// </summary>
    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    /// <inheritdoc />
    public override async Task ProcessAsync(
        TagHelperContext context,
        TagHelperOutput output
    )
    {
        if (For == null)
            throw new InvalidOperationException(
                "<report-builder> needs 'for': the ReportBuilderModel property."
            );

        var http = ViewContext.HttpContext;
        var reports = http.RequestServices.GetService<ReportBuilderOptions>()
            ?? throw new InvalidOperationException(
                "The report builder is not registered. Call services.AddReportBuilder(…) at start-up."
            );

        var name = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(
            For.Name + "." + nameof(ReportBuilderModel.Json)
        );
        var id = output.Attributes.TryGetAttribute("id", out var given)
            ? given.Value?.ToString()
            : null;

        var model = ViewModel(
            reports,
            new ReportContext(http.User, http.RequestServices),
            name,
            (For.Model as ReportBuilderModel)?.Json,
            http.Request.Query[RootParameter].ToString(),
            id,
            ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(
                For.Name + "." + nameof(ReportBuilderModel.Page)
            ),
            Results,
            DownloadAction
        );

        ((IViewContextAware)html).Contextualize(ViewContext);

        output.TagName = null;
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Content.Clear();

        if (IncludeAssets && model.Filter != null)
        {
            output.Content.AppendHtml(BuilderAssets.FilterBuilder(ViewContext));
            output.Content.AppendHtml(BuilderAssets.ReportBuilder(ViewContext));
        }

        output.Content.AppendHtml(
            await html.PartialAsync("ReportBuilder/Default", model)
        );
    }

    /// <summary>
    /// What the view shows for a user. The root is the posted report's, else the one <c>?root=</c> chooses, else the
    /// first; each only if the user may use it, so a root they may not use is treated as one that does not exist.
    /// </summary>
    internal static ReportBuilderViewModel ViewModel(
        ReportBuilderOptions reports,
        ReportContext context,
        string name,
        string? json,
        string? requested,
        string? id = null,
        string pageName = "",
        ReportPage? results = null,
        string? downloadAction = null
    )
    {
        var access = reports.AccessFor(context);
        var roots = reports.Roots(context, access);
        var (postedRoot, filter) = Read(json);
        var current = roots.FirstOrDefault(r => r.Key == postedRoot)
            ?? roots.FirstOrDefault(r => r.Key == requested)
            ?? roots.FirstOrDefault();

        id ??= "eb-" + Guid.NewGuid().ToString("N")[..8];

        return new()
        {
            Id = id,
            Name = name,
            Roots = roots,
            Current = current,
            Filter =
                current == null
                    ? null
                    : FilterBuilderViewComponent.ViewModel(
                        // Not posted: the report's own input carries the filter, inside the report
                        "",
                        reports.SchemaFor(current, access),
                        current.Key == postedRoot ? filter : null,
                        id + "-filter"
                    ),
            Json = current != null && current.Key == postedRoot ? json : null,
            MaxColumns = reports.MaxColumns,
            MaxSorts = reports.MaxSorts,
            Labels = reports.Labels,
            PageName = pageName,
            DownloadAction = downloadAction,
            // Only with the report they are the results of: not after a change of root
            Results =
                current != null && current.Key == postedRoot ? results : null,
        };
    }

    /// <summary>
    /// The root and the filter (as the filter builder's version 1 document) of a posted report, as far as they can
    /// be read. A report that can't be read starts again empty: <see cref="ReportBuilderModel.Build"/> says why.
    /// </summary>
    static (string? Root, string? Filter) Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (null, null);

        try
        {
            using var document = JsonDocument.Parse(json);
            var report = document.RootElement;

            if (
                report.ValueKind != JsonValueKind.Object
                || !report.TryGetProperty("root", out var root)
                || root.ValueKind != JsonValueKind.String
            )
                return (null, null);

            var filter = report.TryGetProperty("filter", out var group)
                ? $$"""{"version":1,"root":{{group.GetRawText()}}}"""
                : null;

            return (root.GetString(), filter);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }
}
