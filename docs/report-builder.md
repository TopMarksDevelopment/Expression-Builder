# The report builder

`TopMarksDevelopment.ExpressionBuilder.Web` can let a user choose **what to report on** (one of several classes your app
registers), filter it with the [filter builder](web-filter-builder.md), and choose its **columns** and **sort**, all checked
for that user. This guide grows with the
report builder; what is not built yet is listed [at the end](#not-built-yet). The design, its decisions and its measurements
are in [architecture/report-builder.md](architecture/report-builder.md).

- [How it works](#how-it-works)
- [Register what can be reported on](#register-what-can-be-reported-on)
- [Who may see what](#who-may-see-what)
- [Show it on a page](#show-it-on-a-page)
- [Check and run a posted report](#check-and-run-a-posted-report)
- [Columns and sort](#columns-and-sort)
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
- A checked report is a `ReportPlan`. `plan.Source()` is your source with the user's filter applied after it, as a
  `Where` of its own, so the filter can narrow your query but never widen it. You run it, as you run any query.
- `plan.Columns` and `plan.Sort` are the columns and the order the user chose, checked through the same schema, for your
  own projection (until the report builder runs a page of results itself).

## Register what can be reported on

```csharp
builder.Services.AddReportBuilder(reports =>
{
    reports.AddRoot<Order>("orders", "Orders")
        .Source(ctx => ctx.Services.GetRequiredService<ShopDb>().Orders
            .AsNoTracking()
            .Where(o => o.TenantId == ctx.User.FindFirstValue("tenant")))   // your rules, always applied
        .Key(o => o.Id)                                                       // unique for each row
        .Authorise(ctx => ctx.User.IsInRole("Sales"));                        // who may use this root at all

    reports.AddRoot<Customer>("customers", "Customers")
        .Source(ctx => ctx.Services.GetRequiredService<ShopDb>().Customers.AsNoTracking())
        .Key(c => c.Id);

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
| `.Authorise(ctx => …)` on a root | The root | Users it says no to |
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
    <report-builder for="Report" />
    <button type="submit">Run</button>
</form>
```

- `for` is a `ReportBuilderModel` property of your page model or view model (below). The report is posted as
  `Report.Json`.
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
public class ReportPage(ReportBuilderOptions reports) : PageModel
{
    [BindProperty]
    public ReportBuilderModel Report { get; set; } = new();

    public IReadOnlyList<ReportRoot> Roots { get; private set; } = [];

    public List<object> Rows { get; private set; } = [];

    public void OnGet() => Roots = reports.Roots(new ReportContext(User, HttpContext.RequestServices));

    public async Task<IActionResult> OnPostAsync()
    {
        var context = new ReportContext(User, HttpContext.RequestServices);
        var result = Report.Build(context);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Message);

            return Page();
        }

        Rows = await result.Plan!.Source().Cast<object>().Take(50).ToListAsync(HttpContext.RequestAborted);

        return Page();
    }
}
```

- `reports.Roots(context)` lists the roots this user may use, for links that choose one.
- Build a plan for each request. It keeps the `ReportContext` it was built with and always runs with it, because its filter
  was checked for that user: a plan can't be run for anyone else.
- `plan.Source()` is an `IQueryable` of the root's class; nothing has run yet. Use a read-only database login for
  reports if you can.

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
  of `ReportSort`, each a `Field` (the same) and a `Direction` (`ListSortDirection`). Both are empty if nothing was chosen.
  Nothing in them is text from the browser: every path is one the user's schema offers.

```csharp
// The sample's Reports page reads the chosen columns from objects in memory (Read follows a path, property by property);
// on a database, project them in your query instead
var plan = result.Plan!;
var headings = plan.Columns.Select(c => c.Label);
IEnumerable<object> rows = plan.Source().Cast<object>();

foreach (var key in plan.Sort.Reverse())   // the last key first: each OrderBy is stable, so the first key wins
    rows = key.Direction == ListSortDirection.Descending
        ? rows.OrderByDescending(r => Read(r, key.Field.Path))
        : rows.OrderBy(r => Read(r, key.Field.Path));
```

- **Text:** `ReportBuilderLabels` has the headings, button names, announcements and limits of both parts; a label with `{0}`
  is given the column's label (and `ColumnMoved` its place, `{1}`, and the number of columns, `{2}`).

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
- `columns` and `sort` may be left out (none). A `field` is a path, as a condition's is; `direction` is exactly `Asc` or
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
  can make of it, for the rows and for a count of them.
- The library caches nothing: no schema, no plan, no result.

What it can't decide for you, and the security policy lists in full ([SECURITY.md](../SECURITY.md#what-it-cant-decide-for-you)):

- **The scope.** Everything a user must never see by row (tenant, soft delete, ownership) belongs in `Source`.
- **Related rows.** An order's customer is not scoped by the orders' source. Use your `DbContext`'s global query filters for
  entities reached through a relationship.
- **Which properties to restrict.** Being able to filter on a value reveals it ("Salary over 50,000"), even if it is never shown.
- Time and rate limits: a command timeout on the database, and rate limiting on the page, as for any search.

## Not built yet

The rest of the report builder is designed and comes in the next slice
([delivery](architecture/report-builder.md#delivery-in-slices)): running a page of results (the projection of the chosen
columns, the order with the root's key as a tie-break, paging and limits) and CSV export. Until then, your page runs
`plan.Source()` and uses `plan.Columns` and `plan.Sort` itself, as the sample's Reports page does.
