# The report builder

`TopMarksDevelopment.ExpressionBuilder.Web` can let a user choose **what to report on** (one of several classes your app
registers), filter it with the [filter builder](web-filter-builder.md), and choose its **columns** and **sort**, all checked
for that user; then **run** it, a page at a time, or **download** it as a CSV file. What comes after this is listed
[at the end](#not-built-yet). The design, its decisions and its measurements are in
[architecture/report-builder.md](architecture/report-builder.md).

- [How it works](#how-it-works)
- [Register what can be reported on](#register-what-can-be-reported-on)
- [Who may see what](#who-may-see-what)
- [Show it on a page](#show-it-on-a-page)
- [Check and run a posted report](#check-and-run-a-posted-report)
- [Columns and sort](#columns-and-sort)
- [Pages, totals and downloads](#pages-totals-and-downloads)
- [Limits](#limits)
- [What is logged](#what-is-logged)
- [The posted format](#the-posted-format)
- [Security](#security)
- [Not built yet](#not-built-yet)

## How it works

- A **root** is something that can be reported on, such as orders. Your app registers it once, at start-up, with a **key**
  (`orders`), the **source** its rows come from (your own query, with your tenant and soft-delete rules), and a property that
  is unique for each row. A browser chooses a root by its key; it never names a class.
- For each request, the report builder builds the root's [filter schema](web-filter-builder.md#how-it-works) **for that
  user**, leaving out what your rules say they may not see. That schema is the only gate: a posted report can only use what
  is in it.
- A checked report is a `ReportPlan`. `plan.Compose()` makes its queries: your source, then the user's filter as a `Where`
  of its own (so it can narrow your query but never widen it), then the order the user chose ending with the root's key,
  then only the chosen columns, as a row of cells. **You run them**, as you run any query (`ToListAsync`), so the library
  does not depend on a database.
- `plan.Columns` and `plan.Sort` are the columns and the order the user chose, checked through the same schema, if you would
  rather project them yourself; `plan.Source()` is your source with the filter and nothing else.

## Register what can be reported on

```csharp
builder.Services.AddReportBuilder(reports =>
{
    reports.AddRoot<Order>("orders", "Orders")
        .Source(ctx => ctx.Services.GetRequiredService<ShopDb>().Orders
            .AsNoTracking()
            .Where(o => o.TenantId == ctx.User.FindFirstValue("tenant")))   // your rules, always applied
        .UniqueKey(o => o.Id)                                                 // unique for each row
        .Authorize(ctx => ctx.User.IsInRole("Sales"));                        // who may use this root at all

    reports.AddRoot<Customer>("customers", "Customers")
        .Source(ctx => ctx.Services.GetRequiredService<ShopDb>().Customers.AsNoTracking())
        .UniqueKey(c => c.Id);

    reports.Restrict<Customer>(c => c.CreditLimit, ctx => ctx.User.IsInRole("Finance"));
    reports.Restrict<Supplier>(ctx => ctx.User.IsInRole("Buyers"));
    reports.Filter.Exclude<Order>(o => o.InternalNotes);
});
```

- **The key is permanent.** A lower-case letter, then up to 39 lower-case letters, digits or hyphens. It is what the browser
  posts, and a saved report will name its root by it, so don't rename it once it is used.
- **`Source` and `Key` are required.** A root without either, a key that is malformed or used twice, or a class that is not one
  of your app's (`AddRoot<string>`) throws from `AddReportBuilder`, so the app does not start.
- `ReportContext` carries the user and the request's services, so a source can find its `DbContext`. Make one per request:
  `new ReportContext(User, HttpContext.RequestServices)`.
- `reports.Filter` holds the filter builder's settings for reports (operations, text, limits, `Exclude<T>`). A report allows
  30 conditions, not 100.
- `reports.MaxColumns` (25) and `reports.MaxSorts` (3) limit the columns a report can show and the properties it can be
  sorted by.
- The settings can't be changed after `AddReportBuilder`: they are shared by every request.

## Who may see what

| Rule | Hides | From |
| --- | --- | --- |
| `.Authorize(ctx => …)` on a root | The root | Users it says no to |
| `Restrict<T>(x => x.Property, ctx => …)` | One property of `T` and its subclasses, wherever `T` is reached: as a root, or through a relationship or collection from another root | Users it says no to |
| `Restrict<T>(ctx => …)` | All of `T`: every relationship and collection that leads to it, and a root of it | Users it says no to |
| `[FilterBuilderIgnore]`, `reports.Filter.Exclude<T>(…)` | A property | Everyone, whatever a rule says |

- Rules follow the **class**, not the root, so a property hidden from `customers` is also hidden from `orders › Customer`.
- Keep a rule to the user's claims and roles. It is asked at most once per request, when the schema is built; don't call a
  database from it.
- What a user may not see is answered exactly as what does not exist: a root they may not use gets the same refusal as an
  unknown key, and a hidden property the same message as a misspelt one.

## Show it on a page

```cshtml
@* _ViewImports.cshtml: @addTagHelper *, TopMarksDevelopment.ExpressionBuilder.Web *@
<form method="post">
    <report-builder for="Report" results="Model.Results" download-action="?handler=Csv" />
</form>
```

- `for` is a `ReportBuilderModel` property of your page model or view model (below). The report is posted as
  `Report.Json`, and the page number, when the pager posts it, as `Report.Page`.
- It draws a *Run* button, and a *Download CSV* button that posts to `download-action` (a Razor Page handler, as here, or the
  URL of an action); leave `download-action` out for no download. *Run* comes first in the form, so pressing Enter in a field
  runs the report.
- `results` is the page of results to show under it, a `ReportPage` (below), with a pager. Leave it out before a report has
  run.
- It lists the roots the user may use, as links that choose one with `?root=key` (a page of its own: the filter, which
  belongs to one root, starts again), and shows the [filter builder](web-filter-builder.md), the columns and the sort for
  the chosen root, built for that user, so they offer only what they may see.
- The root shown is the posted report's, else the one `?root=` names, else the first. A `?root=` the user may not use is
  treated as one that does not exist: they see their first root, and nothing says which it was. A user who may use no
  root is told so (`ReportBuilderLabels.NoRoots`).
- If the report has conditions, columns or a sort, choosing a root asks first (`ReportBuilderLabels.ConfirmChange`), as they
  would be lost.
- A report that was posted is shown again with its filter, columns and sort, so it can be changed and run again.
- It adds the filter builder's stylesheet and script and its own `report-builder.js`, once per page; `include-assets="false"`
  leaves them to you. Like the filter builder, it uses no inline script, style or event handler.
- **Text:** `reports.Labels` (a `ReportBuilderLabels`) for the report builder's own text, and `reports.Filter.Labels` for
  its filter's.
- **Restyling:** copy `Views/Shared/ReportBuilder/Default.cshtml` from the package to the same place in your app (or
  `Pages/Shared/ReportBuilder/Default.cshtml`), as you can [the filter builder's view](web-filter-builder.md), and keep its
  `data-eb-*` attributes and `<template>`s. Its model is a `ReportBuilderViewModel`. The filter inside it is the filter
  builder's own view.

## Check and run a posted report

```csharp
public class ReportsModel : PageModel
{
    [BindProperty]
    public ReportBuilderModel Report { get; set; } = new();

    public ReportPage? Results { get; private set; }

    public async Task OnPostAsync()
    {
        if (Check() is not { } plan)
            return;

        var query = plan.Compose();
        using var limit = query.LinkToken(HttpContext.RequestAborted);   // the time limit of a page

        var rows = await query.Page.ToListAsync(limit.Token);              // a page, and one row more if there is another
        var total = await query.Matching.CountAsync(limit.Token);          // only if you want a total: it is a second query

        Results = query.ToPage(rows, total);
    }

    public async Task<IActionResult> OnPostCsvAsync()
    {
        if (Check() is not { } plan)
            return Page();

        var query = plan.Compose();

        using (var limit = query.LinkToken(HttpContext.RequestAborted))
            if (query.CheckExport(await query.Matching.CountAsync(limit.Token)) is { } refused)
            {
                ModelState.AddModelError("", refused.Message);
                return Page();
            }

        return query.Csv(query.Export.AsAsyncEnumerable());
    }

    ReportPlan? Check()
    {
        var result = Report.Build(new ReportContext(User, HttpContext.RequestServices));

        foreach (var error in result.Errors)
            ModelState.AddModelError("", error.Message);

        return result.Plan;
    }
}
```

- `Report.Build(context)` checks the posted report for this user. Build a plan for each request: it keeps the
  `ReportContext` it was built with and always runs with it, because it was checked for that user, so a plan can't be run
  for anyone else (`Compose()` and `Source()` take no context).
- To show the roots another way, replace the view (see *Restyling* above): its model's `Roots` are the ones this user may use.
- Nothing has run until you run it. Use a read-only database login for reports if you can.
- The sample's Reports page (`samples/ExpressionBuilder.Web.Sample/Pages/Reports.cshtml.cs`) is this, over SQLite and over
  lists in memory (which have no `ToListAsync`).

## Columns and sort

- **Choosing.** The columns and the sort each have the filter builder's path picker (the relationships followed, above a
  list of one class's properties) and an *Add* button. A column or sort key is a **value**: a property of the root or of a
  class reached through relationships (`Customer › Name`), never a relationship or a collection itself. A property that is
  already chosen is not offered again in the same list.
- **Order.** Columns are shown in the order of the list, and each has *move up*, *move down* and *remove* buttons. A sort is
  up to three properties (`reports.MaxSorts`), the first first, each *Ascending* or *Descending*. A property can be sorted by
  whether or not it is a column: sorting by what a user can see reveals nothing they could not read.
- **With the keyboard.** Every button is named after its column ("Move Customer › Name up", "Remove column Total"), and focus
  goes somewhere sensible after every change: back to the list after *Add*, to the same button after a move (or the other
  move button, once the column is at that end), and to the item now in that place after a removal (else the one before, else
  the list). Each change is announced (`role="status"`).
- **In the plan.** `plan.Columns` is a list of the schema's own `FieldSchema`: `Path` is the whole path from the root
  (`Customer.Name`), `Label` a heading that shows the way (`Customer › Name`), and `Kind` what it holds. `plan.Sort` is a list
  of `ReportSort`, each a `Field` (the same) and a `Direction` (`ListSortDirection`), empty if no order was chosen.
  Nothing in them is text from the browser: every path is one the user's schema offers.
- **At least one column.** A report with no columns is refused ("Choose at least one column."): a report says what it
  shows, and showing a default set instead would change what a saved report shows whenever its class gained a property.

- **Text:** `ReportBuilderLabels` has the headings, button names, announcements and limits of both parts; a label with `{0}`
  is given the column's label (and `ColumnMoved` its place, `{1}`, and the number of columns, `{2}`).

## Pages, totals and downloads

- **A page.** `query.Page` is the page that was posted (`Report.Page`, from 1), in order, with one row more than a page holds
  if there is another: `ToPage(rows)` trims it and sets `HasMore`, so no count is needed to page. `ReportPage` has the
  `Columns`, the `Rows` as they were read (an `object?[]` per row, a cell per column, for JSON or a chart of your own), their
  `Text` to show, `Number`, `FirstRow`, `HasMore`, `Next` (the next page's number, or `null`) and `Total`.
- **The order.** The user's sort, then the root's `Key`, so rows that tie come in one order and pages never overlap or leave
  a row out. With no sort, rows come in the key's order. Text sorts as your database's collation does, `null` where your
  database puts it, and an enum by its number, not its label.
- **The text of a cell.** Numbers and dates as the request's culture writes them, an enum member as its label, `true` and
  `false` as the filter builder's `Yes` and `No`, nothing for `null`, and text longer than 200 characters cut short (the
  `Rows` keep it whole). Leave very long text out of a root's schema rather than fetch it to cut it.
- **A total.** `query.Matching` is every row that matches, to count (`CountAsync`). It is a second query, so count it only
  if you show the total. It is scoped exactly as the page is.
- **The pager.** `<report-builder results="…">` shows *Previous page* and *Next page* buttons that post the form again with
  the page number, so there is nothing in the address and nothing that needs the script. Beyond `MaxOffset` (below) there is
  no *Next page*; the page says to narrow the filter or download the report.
- **A download.** `query.Export` is every row that matches, in order. Count `Matching` first and give the count to
  `query.CheckExport(count)`: over `MaxExportRows` it is refused before anything is sent, because a file cut short at the
  limit would look complete. Then return `query.Csv(rows)`, given the rows as they stream (`AsAsyncEnumerable()`), so memory
  does not grow with them. The file:
  - is CSV (RFC 4180: commas, CRLF, a cell with a comma, a quote or a line break in quotes and its quotes doubled), UTF-8
    with a byte order mark so that Excel reads it (`CsvByteOrderMark = false` for none);
  - has the columns' labels as its headings; dates in ISO 8601 (`2026-12-10`, `2026-12-10T09:05:03`), numbers as the
    invariant culture writes them, enums as their labels, and `true` / `false`;
  - neutralises formulas: a text cell (a heading or an enum's label too) that starts with `=`, `+`, `-`, `@`, a tab or a
    carriage return starts with `'` instead, so a spreadsheet shows it as text. Numbers are written as numbers;
  - is named after the root's key and the date (`orders-2026-12-10.csv`), never after anything the user typed, and is sent
    with `Content-Disposition: attachment`, `X-Content-Type-Options: nosniff` and the type `application/octet-stream`
    (WebKit shows a `text/csv` response in the page, attachment or not, so the user would see the rows instead of getting
    the file);
  - stops, and drops the connection so that no file that looks complete is left, if it takes longer than
    `ExportTimeLimit` or more rows turn up than `MaxExportRows` (rows added since the count).

## Limits

| Setting (`ReportBuilderOptions`) | Default | What it does |
| --- | ---: | --- |
| `MaxColumns` | 25 | The most columns a report can have |
| `MaxSorts` | 3 | The most keys it can be sorted by |
| `Filter.MaxConditions` | 30 | The most conditions in its filter (the filter builder's other limits apply too) |
| `PageSize` | 50 | Rows on a page, 1 to 200 |
| `MaxOffset` | 10,000 | How many rows can come before a page; a page further on is refused. A database reads and discards every row before the page |
| `PageTimeLimit` | 30 s | How long a page, or a count, may take: applied by `query.LinkToken(…)` |
| `MaxExportRows` | 50,000 | The most rows a download can have; more is refused before anything is sent |
| `ExportTimeLimit` | 120 s | How long a download may take: applied by `query.Csv(…)` |
| `RequireFilter()` on a root | off | A report on it must have a condition: for a table too large to read whole |

- **A time limit only works if the token reaches the database.** Pass `limit.Token` to `ToListAsync` and `CountAsync`, and set
  your database's command timeout too. A provider checks the token when it can: SQLite, for one, checks it between rows, so a
  query that is reading rows stops, but a single long step (a count over a huge join) runs to the end.
- **SQLite** keeps a `decimal` as text and can't order by one: convert it (`HasConversion<double>()`, as the sample does) if
  users may sort by it. Other databases have no such limit.
- Rate limiting the page, as for any search, is yours to do.

## What is logged

Through the request's `ILoggerFactory`, under the category `TopMarksDevelopment.ExpressionBuilder.Web.Reports`; nothing is
logged if your app has no logging. No entry ever holds a value of a filter.

- **A refusal** (event `ReportRefused`), at `ReportBuilderOptions.RefusalLogLevel` (`Warning` unless you change it;
  `LogLevel.None` for none): one entry for each thing refused, with the report's id, the user, the root, where it is
  (`root`, `columns[1]`, `filter.items[0]`, `page`…), the name that was posted (cut to 100 characters, with control
  characters replaced) and why: *there is no root with this key*, *Authorize refused this user*, *its class is hidden from
  this user (Restrict)*, *it is hidden from this user (Restrict)*, *there is no such property…*, *it is a relationship or a
  collection…*, a limit, and so on. The user is told only that the root or property is not available; the log says which
  it was. A download over the limit is logged as a refusal too.
- **A run** (event `ReportRun`), at `Information`: one entry for each page (when `ToPage` is called) and each download
  (when it ends, or stops), with the report's id, the user, the root, `page` or `export`, the page number, the rows and the
  time taken (from `Compose()`), and whether it completed. This is the start of an audit of exports; keep it as long as your
  audit needs.
- **The report's id** is the first 16 hexadecimal digits of the SHA-256 of the posted report, so the entries of one report,
  refused or run, can be found together without the report itself (which can hold values) being written. **The user** is
  their `ClaimTypes.NameIdentifier` claim, else their name.

## The posted format

```json
{
  "version": 2,
  "root": "orders",
  "filter": { "type": "group", "connector": "And", "items": [
    { "type": "condition", "field": "Placed", "operation": "GreaterThanOrEqual", "values": ["2026-01-01"] }
  ] },
  "columns": [ { "field": "Reference" }, { "field": "Customer.Name" } ],
  "sort": [ { "field": "Placed", "direction": "Desc" } ]
}
```

- `filter` is exactly the `root` group of the [filter builder's format](web-filter-builder.md#the-posted-format) (version 1),
  checked the same way. `root` is now the key of a root, which is why this is version 2; the filter builder on its own still
  posts version 1.
- **A member that is not understood is refused**, at every level, inside the filter too (version 1 ignores them), as are a
  member given twice and a `$type`. A report must never run as something other than what it says.
- `columns` must have at least one column; `sort` may be left out (none). A `field` is a path, as a condition's is; `direction` is exactly `Asc` or
  `Desc`. A column or sort key the user may not see, that does not exist, that is a relationship or a collection, or whose
  path goes through one (or through a plain value, or is longer than `MaxNavigationDepth`), gets the same message:
  `"Salary" is not a property that can be shown.` (or `sorted by`). A duplicate, or more than the limits allow, is refused.
- Errors are reported at paths such as `filter.items[2]`, `columns[0]` and `sort[1]`, all at once.

## Security

The posted report is untrusted input, and is checked as the [filter builder's](web-filter-builder.md#security) is, plus:

- The browser chooses a root by its key, looked up among the roots this user may use; it never names a class.
- Every property, in the filter, a column or a sort key, is looked up in the schema built for this user and root; nothing
  else is consulted. A hidden property can't be filtered on, shown or sorted by.
- The root's source comes first, and the user's filter is a separate `Where`, so `tenant = 1 AND (a OR true)` is all a filter
  can make of it, for the page, the count and the download.
- Only the chosen columns are read: a hidden property is not in the `SELECT`, even to be thrown away.
- A download's text cells are neutralised against formulas, and its name is never the user's text. Cells and headings on the
  page are encoded by Razor.
- The limits above bound what one report can cost; a refusal is logged with its detail, and every page and download is
  logged.
- The library caches nothing: no schema, no plan, no result. If you cache results, key them by user and scope.

What it can't decide for you, and the security policy lists in full ([SECURITY.md](../SECURITY.md#what-it-cant-decide-for-you)):

- **The scope.** Everything a user must never see by row (tenant, soft delete, ownership) belongs in `Source`.
- **Related rows.** An order's customer is not scoped by the orders' source. Use your `DbContext`'s global query filters for
  entities reached through a relationship.
- **Which properties to restrict.** Being able to filter on a value reveals it ("Salary over 50,000"), even if it is never shown.
- Time and rate limits: pass the token and set a command timeout on the database, and rate limit the page, as for any search.
- Auditing: the log entries above are the start of it; where they go and how long they are kept is yours.

## Not built yet

Designed, in the order decided ([delivery](architecture/report-builder.md#delivery-in-slices)): a totals row, saved and
built-in reports, measures per row, grouping, computed columns and charts.
