namespace Consumer.Pages;

using Consumer.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TopMarksDevelopment.ExpressionBuilder.Web;

public class ReportsModel : PageModel
{
    [BindProperty]
    public ReportRequest Input { get; set; } = new();

    public void OnGet() { }

    public void OnPost()
    {
        var result = Input.Report.Build(
            new ReportContext(User, HttpContext.RequestServices)
        );

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Message);

            return;
        }

        Input.Rows = [.. result.Plan!.Source().Cast<object>()];
    }
}
