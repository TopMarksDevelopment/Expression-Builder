# The report builder

`TopMarksDevelopment.ExpressionBuilder.Web` can let a user choose **what to report on** (one of several classes your app
registers) and filter it with the [filter builder](web-filter-builder.md), checked for that user. This guide grows with the
report builder; what is not built yet is listed [at the end](#not-built-yet). The design, its decisions and its measurements
are in [architecture/report-builder.md](architecture/report-builder.md).

- [How it works](#how-it-works)
- [Register what can be reported on](#register-what-can-be-reported-on)
- [Who may see what](#who-may-see-what)
- [Show it on a page](#show-it-on-a-page)
- [Check and run a posted report](#check-and-run-a-posted-report)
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
  belongs to one root, starts again), and shows the [filter builder](web-filter-builder.md) for the chosen root, built
  for that user, so it offers only what they may see.
- The root shown is the posted report's, else the one `?root=` names, else the first. A `?root=` the user may not use is
  treated as one that does not exist: they see their first root, and nothing says which it was. A user who may use no
  root is told so (`ReportBuilderLabels.NoRoots`).
- If the filter has conditions, choosing a root asks first (`ReportBuilderLabels.ConfirmChange`).
- It adds the filter builder's stylesheet and script and its own `report-builder.js`, once per page; `include-assets="false"`
  leaves them to you. Like the filter builder, it uses no inline script, style or event handler.
- **Text:** `reports.Labels` (a `ReportBuilderLabels`) for the report builder's own text, and `reports.Filter.Labels` for
  its filter's.
- **Restyling:** copy `Views/Shared/ReportBuilder/Default.cshtml` from the package to the same place in your app (or
  `Pages/Shared/ReportBuilder/Default.cshtml`), as you can [the filter builder's view](web-filter-builder.md), and keep its
  `data-eb-*` attributes. Its model is a `ReportBuilderViewModel`. The filter inside it is the filter builder's own view.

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

## The posted format

```json
{
  "version": 2,
  "root": "orders",
  "filter": { "type": "group", "connector": "And", "items": [
    { "type": "condition", "field": "Placed", "operation": "GreaterThanOrEqual", "values": ["2026-01-01"] }
  ] }
}
```

- `filter` is exactly the `root` group of the [filter builder's format](web-filter-builder.md#the-posted-format) (version 1),
  checked the same way. `root` is now the key of a root, which is why this is version 2; the filter builder on its own still
  posts version 1.
- **A member that is not understood is refused**, at every level, inside the filter too (version 1 ignores them), as are a
  member given twice and a `$type`. A report must never run as something other than what it says.
- Errors in the filter are reported at paths such as `filter.items[2]`.

## Security

The posted report is untrusted input, and is checked as the [filter builder's](web-filter-builder.md#security) is, plus:

- The browser chooses a root by its key, looked up among the roots this user may use; it never names a class.
- Every property is looked up in the schema built for this user and root; nothing else is consulted.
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

The rest of the report builder is designed and comes in the next slices
([delivery](architecture/report-builder.md#delivery-in-slices)): columns and sorting; running a page of results with paging
and limits; and CSV export. Until then, your page decides what to show of the rows (the sample's Reports page shows each
root's own columns).
