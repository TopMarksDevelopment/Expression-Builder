namespace ExpressionBuilder.Web.Sample.Pages;

using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TopMarksDevelopment.ExpressionBuilder.Web;

/// <summary>
/// The report builder: choose what to report on, filter it, choose its columns and order, and see what matches. The
/// roots are registered in Program.cs; the page only checks what is posted, for this user, and runs it.
/// </summary>
public class ReportsModel : PageModel
{
    /// <summary>How many rows the sample shows.</summary>
    public const int Shown = 50;

    /// <summary>The columns of a root when the user has chosen none.</summary>
    static readonly Dictionary<
        string,
        (string Path, string Heading)[]
    > Defaults = new()
    {
        ["products"] =
        [
            ("Id", "Id"),
            ("Name", "Name"),
            ("Price", "Price"),
            ("Supplier.Name", "Supplier"),
        ],
        ["suppliers"] = [("Name", "Name"), ("Country", "Country")],
    };

    [BindProperty]
    public ReportBuilderModel Report { get; set; } = new();

    /// <summary>What was reported on, once a report has run.</summary>
    public ReportRoot? Root { get; private set; }

    /// <summary>The headings of the columns, in order.</summary>
    public List<string> Headings { get; private set; } = [];

    /// <summary>The rows, each a cell for each heading.</summary>
    public List<object?[]> Rows { get; private set; } = [];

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

        var plan = result.Plan!;

        // The plan's columns and sort are checked for this user: each is a path the schema offers them. The sample
        // reads them from objects in memory; an application on a database would project them in its query.
        var columns =
            plan.Columns.Count > 0
                ? [.. plan.Columns.Select(c => (c.Path, Heading: c.Label))]
                : Defaults[plan.Root.Key];
        IEnumerable<object> rows = plan.Source().Cast<object>();

        if (plan.Sort.Count > 0)
        {
            var ordered = Order(rows, plan.Sort[0]);

            foreach (var key in plan.Sort.Skip(1))
                ordered =
                    key.Direction == ListSortDirection.Descending
                        ? ordered.ThenByDescending(r => Read(r, key.Field.Path))
                        : ordered.ThenBy(r => Read(r, key.Field.Path));

            rows = ordered;
        }

        Root = plan.Root;
        Headings = [.. columns.Select(c => c.Heading)];
        Rows =
        [
            .. rows.Take(Shown)
                .Select(r => columns.Select(c => Read(r, c.Path)).ToArray()),
        ];
    }

    static IOrderedEnumerable<object> Order(
        IEnumerable<object> rows,
        ReportSort key
    ) =>
        key.Direction == ListSortDirection.Descending
            ? rows.OrderByDescending(r => Read(r, key.Field.Path))
            : rows.OrderBy(r => Read(r, key.Field.Path));

    /// <summary>The value at a path (<c>Supplier.Name</c>), or null if a related object on the way is missing.</summary>
    static object? Read(object? item, string path)
    {
        foreach (var name in path.Split('.'))
            item = item?.GetType().GetProperty(name)?.GetValue(item);

        return item;
    }
}
