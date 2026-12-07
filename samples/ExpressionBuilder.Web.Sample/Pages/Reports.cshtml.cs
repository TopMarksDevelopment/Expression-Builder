namespace ExpressionBuilder.Web.Sample.Pages;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The report builder: choose what to report on, filter it, and see what matches. The roots are registered in
/// Program.cs; the page only checks what is posted, for this user, and runs it.
/// </summary>
public class ReportsModel : PageModel
{
    /// <summary>How many rows the sample shows.</summary>
    public const int Shown = 50;

    [BindProperty]
    public ReportBuilderModel Report { get; set; } = new();

    /// <summary>What was reported on, once a report has run.</summary>
    public ReportRoot? Root { get; private set; }

    public List<object> Rows { get; private set; } = [];

    public void OnPost()
    {
        var result = Report.Build(
            new ReportContext(User, HttpContext.RequestServices)
        );

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Message);

            return;
        }

        Root = result.Plan!.Root;
        Rows = [.. result.Plan.Source().Cast<object>().Take(Shown)];
    }
}
