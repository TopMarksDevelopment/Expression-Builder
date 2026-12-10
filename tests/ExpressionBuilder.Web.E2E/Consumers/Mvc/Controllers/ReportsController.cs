namespace Consumer.Controllers;

using Consumer.Models;
using Microsoft.AspNetCore.Mvc;
using TopMarksDevelopment.ExpressionBuilder.Web;

public class ReportsController : Controller
{
    [HttpGet]
    public IActionResult Index() => View(new ReportRequest());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Index(ReportRequest request)
    {
        var result = request.Report.Build(
            new ReportContext(User, HttpContext.RequestServices)
        );

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Message);

            return View(request);
        }

        request.Rows = [.. result.Plan!.Source().Cast<object>()];

        return View(request);
    }
}
