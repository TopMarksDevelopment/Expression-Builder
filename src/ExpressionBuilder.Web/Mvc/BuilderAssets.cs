namespace TopMarksDevelopment.ExpressionBuilder.Web;

using System.Reflection;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;

/// <summary>
/// The stylesheet and scripts the tag helpers add, each once per page however many builders it has.
/// </summary>
static class BuilderAssets
{
    const string BasePath =
        "~/_content/TopMarksDevelopment.ExpressionBuilder.Web/";
    const string FilterRendered =
        "TopMarksDevelopment.ExpressionBuilder.Web.Assets";

    const string ReportRendered =
        "TopMarksDevelopment.ExpressionBuilder.Web.ReportAssets";

    // Cache busting: a new version of the package means new files
    static readonly string? Version = typeof(BuilderAssets)
        .Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
        ?.InformationalVersion.Split('+')[0];

    /// <summary>The filter builder's stylesheet and script, unless the page has them already.</summary>
    public static IHtmlContent FilterBuilder(ViewContext context) =>
        Once(
            context,
            FilterRendered,
            $"<link rel=\"stylesheet\" href=\"{Url(context, "css/filter-builder.css")}\" />"
                + Script(context, "js/filter-builder.js")
        );

    /// <summary>The report builder's script, unless the page has it already.</summary>
    public static IHtmlContent ReportBuilder(ViewContext context) =>
        Once(context, ReportRendered, Script(context, "js/report-builder.js"));

    static string Url(ViewContext context, string path) =>
        new Microsoft.AspNetCore.Mvc.Routing.UrlHelper(context).Content(
            BasePath + path
        )
        + "?v="
        + Version;

    static string Script(ViewContext context, string path) =>
        $"<script type=\"module\" src=\"{Url(context, path)}\"></script>";

    static IHtmlContent Once(ViewContext context, string key, string html) =>
        context.HttpContext.Items.TryAdd(key, true)
            ? new HtmlString(html)
            : HtmlString.Empty;
}
