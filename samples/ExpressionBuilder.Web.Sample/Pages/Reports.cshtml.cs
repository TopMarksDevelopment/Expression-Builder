namespace ExpressionBuilder.Web.Sample.Pages;

using ExpressionBuilder.Web.Sample.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The report builder: choose what to report on, filter it, choose its columns and order, and see a page of what
/// matches or download all of it. The roots are registered in Program.cs; the page only checks what is posted, for
/// this user, and runs it.
/// </summary>
public class ReportsModel : PageModel
{
    [BindProperty]
    public ReportBuilderModel Report { get; set; } = new();

    /// <summary>The page of results, once a report has run.</summary>
    public ReportPage? Results { get; private set; }

    /// <summary>Who the user is, of the sample's people.</summary>
    public string Who => User.Identity?.Name ?? "";

    public async Task OnPostAsync()
    {
        if (Check() is not { } plan)
            return;

        // The library makes the queries; the app runs them, with its own database's methods
        var query = plan.Compose();
        using var limit = query.LinkToken(HttpContext.RequestAborted);

        var rows = await Rows.ToList(query.Page, limit.Token);
        var total = await Rows.Count(query.Matching, limit.Token);

        Results = query.ToPage(rows, total);
    }

    /// <summary>The download button: every row, as a CSV file, unless there are too many.</summary>
    public async Task<IActionResult> OnPostCsvAsync()
    {
        if (Check() is not { } plan)
            return Page();

        var query = plan.Compose();

        using (var limit = query.LinkToken(HttpContext.RequestAborted))
        {
            // Counted first: a file cut short at the limit would look complete
            var refused = query.CheckExport(
                await Rows.Count(query.Matching, limit.Token)
            );

            if (refused is { } error)
            {
                ModelState.AddModelError("", error.Message);

                return Page();
            }
        }

        return query.Csv(Rows.Stream(query.Export));
    }

    /// <summary>Switches between the sample's people (a real app signs users in).</summary>
    public IActionResult OnPostSignIn(string who)
    {
        Response.Cookies.Append(
            SampleUser.Cookie,
            SampleUser.People.ContainsKey(who) ? who : "sam",
            new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax }
        );

        return RedirectToPage();
    }

    ReportPlan? Check()
    {
        var result = Report.Build(
            new ReportContext(User, HttpContext.RequestServices)
        );

        foreach (var error in result.Errors)
            ModelState.AddModelError("", error.Message);

        return result.Plan;
    }

    /// <summary>
    /// Runs a report's query. Orders and customers are in a database, so they are read with Entity Framework's
    /// asynchronous methods; products and suppliers are lists in memory, which have none.
    /// </summary>
    static class Rows
    {
        public static async Task<List<object?[]>> ToList(
            IQueryable<object?[]> query,
            CancellationToken token
        ) =>
            query is IAsyncEnumerable<object?[]>
                ? await query.ToListAsync(token)
                : [.. query];

        public static async Task<int> Count(
            IQueryable<object?[]> query,
            CancellationToken token
        ) =>
            query is IAsyncEnumerable<object?[]>
                ? await query.CountAsync(token)
                : query.Count();

        public static IAsyncEnumerable<object?[]> Stream(
            IQueryable<object?[]> query
        ) => query as IAsyncEnumerable<object?[]> ?? query.ToAsyncEnumerable();
    }
}
