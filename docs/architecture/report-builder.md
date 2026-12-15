# Report builder: design

**Status: reviewed; decisions D1 to D8 made (see [Decisions](#decisions) for dates); slices a to d are built
([#52](https://github.com/TopMarksDevelopment/Expression-Builder/issues/52),
[#53](https://github.com/TopMarksDevelopment/Expression-Builder/issues/53),
[#54](https://github.com/TopMarksDevelopment/Expression-Builder/issues/54),
[#55](https://github.com/TopMarksDevelopment/Expression-Builder/issues/55)).** Besides those slices, the code written
for it is measurement code in `tools/ExpressionBuilder.Benchmarks` (see [Measurements](#measurements)) and the changes that come
[before the first slice](#delivery-in-slices). Names of types and members below are illustrative, except where slices a to d have
built them; the guide ([../report-builder.md](../report-builder.md)) has the real ones. What the review decided is in [Decisions](#decisions); the review also asked how computed columns, totals,
custom tables and charts would fit, which is answered in [Outputs beyond columns](#outputs-beyond-columns).

A report builder lets a user pick **what to report on** (one of several classes), build the filter for it with the existing
[filter builder](../web-filter-builder.md), choose **columns** and **sorting**, and get **results** (a page of them, or a CSV
file). Its slices are tracked as issues in the [v1.0.0-rc.3 milestone](https://github.com/TopMarksDevelopment/Expression-Builder/milestone/2).

- [What "done" means for this document](#what-done-means-for-this-document)
- [Recommendations at a glance](#recommendations-at-a-glance)
- [What exists and what is reused](#what-exists-and-what-is-reused)
- [Where the design departs from the brief](#where-the-design-departs-from-the-brief)
- [How a request flows](#how-a-request-flows)
- [Roots: the allow-list](#roots-the-allow-list)
- [One gate: the schema built for the user](#one-gate-the-schema-built-for-the-user)
- [The posted document, version 2](#the-posted-document-version-2)
- [Building a plan without naming the class](#building-a-plan-without-naming-the-class)
- [Running a plan: the shape of a row](#running-a-plan-the-shape-of-a-row)
- [Paging, sorting and cost limits](#paging-sorting-and-cost-limits)
- [Security](#security)
- [The interface](#the-interface)
- [Export](#export)
- [Outputs beyond columns](#outputs-beyond-columns)
- [Delivery in slices](#delivery-in-slices)
- [Saved reports and built-in reports](#saved-reports-and-built-in-reports)
- [Measurements](#measurements)
- [Decisions](#decisions)
- [Documents that change](#documents-that-change)

## What "done" means for this document

It is done when a reviewer can answer, without reading code: what will be built and in which order; what each slice delivers
on its own and how it is tested; what an application has to write to use it; what the security model is and what stays the
application's job; and what it costs, measured. Every choice carries a recommendation and the main alternative; the ones that
are the project owner's to make are marked **DECISION** and collected [at the end](#decisions).

## Recommendations at a glance

| # | Choice | Recommendation | Main alternative | Why, in a line |
| --- | --- | --- | --- | --- |
| R1 | Which classes can be reported on | An allow-list registered in code, chosen by a stable **key** (`"orders"`), never a type name | Resolve a type name or table name from the post | The browser must never name a type (`AGENTS.md`) |
| R2 | How the data is reached | The **source** (the app's scoped `IQueryable<T>`, with its tenant and soft-delete rules) is registered with the root, and cannot be omitted | The app passes a query in when it runs a plan | A root with no scope cannot exist, so no root can be run unscoped by forgetting |
| R3 | Schema | **One `FilterSchema` per root**, built for the current user on each request; changing the root is a page navigation | One schema holding every root, switched by the script | Smaller pages, per-user by construction, no change to the existing schema contract |
| R4 | Who may see which property | Rules attach to the **type's property**, not to a root, and are evaluated when the schema is built | Rules per root; separate checks for filter, columns and sort | A rule per root leaks the property through another root's navigation; one gate cannot be forgotten |
| R5 | Posted document | **One** version 2 document: `root`, `filter`, `columns`, `sort`. No page number. **Unknown members are refused** | Separate form fields; the page inside the document | A definition is what gets saved; refusing the unknown makes additions safe |
| R6 | Building without the class as a type argument | Close the generics **once, when the root is registered** | Reflection (`MakeGenericType`) on each request | Measured: see [below](#building-a-plan-without-naming-the-class); also keeps the browser from steering reflection |
| R7 | Shape of a row | A projection built as an expression tree to **`object?[]`** | A registered typed result; a generated class; a dictionary; the whole entity | Translates, selects only the chosen columns, and nothing else was measurably quicker |
| R8 | Who runs the query | The **app** (`ToListAsync`); the library only composes `IQueryable`s | The library takes a dependency on EF Core, or defines an executor interface | No EF dependency, no new abstraction until a second user wants one |
| R9 | Paging | **Offset** paging, one extra row to know there is another page, a total only on request, a maximum offset | Keyset paging | Random access and simplicity; keyset needs a total order on mixed, nullable columns |
| R10 | Column headings | The schema's labels only | Headings the user types | Less to encode, escape and store |
| R11 | Export | **CSV**, streamed, a row cap checked **before** streaming, text cells neutralised against formulas | Truncate silently or at the cap; XLSX | A partial file that looks complete is worse than a refusal |
| R12 | Grouping | **Not in `rc.3`.** The row shape will have to change for it; totals and per-row measures do not need grouping and come first | Build it now on `object[]` | Measured: `GroupBy` on an `object[]` key does not translate |
| R13 | Saved reports | An `IReportStore`, a document stored as plain text, **re-validated for whoever runs it**; an EF store later, as its own package | Run a stored report with its author's rights | A shared report must not be a way to borrow someone's access |
| R14 | Reordering columns | Move up / move down **buttons** | Drag and drop | **Decided (D4):** buttons; drag and drop is in the backlog (`next-steps.md`, "Parked") |
| R15 | Where the code lives | In `ExpressionBuilder.Web`, in a `Reports/` folder; `<report-builder>` composes the filter builder | A new package now | **Decided (D1):** stay in `Web` |
| R16 | When it ships | Slices a to d in **`1.0.0-rc.3`**, after `rc.2` (published 2026-12-05); the rest after | After 1.0.0, as 1.1.0 | **Decided (D2):** `rc.3` |
| R17 | A shared report that uses a column the runner may not see | Refuse the report | Leave the column out and say so | **Decided (D3):** refuse |
| R18 | What the output of a report can be | A ladder: property columns, then totals, then per-row measures, then grouping, then computed columns; charts draw a grouped result | One expression language for everything, now | [Outputs beyond columns](#outputs-beyond-columns); **decided: D5, D6** |

## What exists and what is reused

| Piece | Today | In the report builder |
| --- | --- | --- |
| `FilterSchema.For(Type, FilterBuilderOptions)` | Builds, by reflection, what of one class can be filtered. Since `rc.2` a class holds only its own properties, collections and relationships; a relationship leads to the schema of the class it points to ([Relationships](#relationships-and-paths-from-rc2)). About 95 µs and 105 KB for a 126-field class, measured **before** relationships were followed rather than copied. Measured again with slice a ([below](#6-the-schema-again-with-slice-a)): the same class is now 96 fields in 8 classes, 29.3 KB of JSON and 82.6 KB allocated. Not cached on purpose (`RESULTS.md`, "Not cached") | Used as it is, once per root per request. It gains one internal input: whether a property is allowed for this user |
| `FilterCompiler` | Checks a posted filter against a schema and makes statements. Reflection is already used for the property type of each statement | Used as it is. One mechanical change first: a method that takes the parsed filter node, so the report document can hand it its `filter` |
| `FilterBuilderModel.Build<T>` | The typed entry point | Unchanged. A report has its own model (`ReportBuilderModel`) with a non-generic `Build` |
| `Filter<T>.ToExpression()` | Values become variables, so a database sends parameters | Used as it is. The report adds nothing that carries a user's value into a query except through it |
| Posted document `version: 1` | `{ version, root: <group> }` | Left alone. A report uses `version: 2` (and `root` becomes a key; see [the document](#the-posted-document-version-2)) |
| The script | Builds the filter UI from a schema and templates; `FilterBuilder.attach`, `.json`, `.load`, `eb:change` | The report script **wraps** one filter builder through that API; it does not fork it |
| `FilterBuilderIgnore`, `Exclude<T>` | Hide a property from everyone | Still hide a property from everyone, in every root |

## Where the design departs from the brief

The brief (section 5 of the to-do list that `ai/instructions/next-steps.md` held until 2026-12-05; it is in the git history) set
constraints and a suggested direction. These are the places this design differs, so they can be argued with:

1. **One schema per root, not one schema with several roots (R3).** The brief says "extend [the schema] to several roots" and
   changing the root resets the filter. A single schema holding every root means every page carries every root's fields (for a
   126-field class that is 38.6 KB of JSON; five such roots about 190 KB), is built for every root whether or not it is used, and
   changes the schema contract the script's fixtures pin. Because the filter, the columns and the sort all reset when the root
   changes anyway, a round trip costs the user nothing they would keep. The alternative is right if the product needs no-reload
   switching; it can be added later by sending several schemas, since each is already complete.
2. **Buttons, not drag and drop, to reorder columns (R14).** The brief says "drag to order". Drag and drop has no keyboard
   equivalent in the platform, is poor on touch, and the project's browser tests hold the filter builder to keyboard-only
   operation and axe. Move up / move down buttons are the platform (`AGENTS.md`: prefer the platform). **Decided (D4):** buttons;
   drag and drop is parked.
3. **The library composes queries but does not run them (R8).** The brief says "gets results". Running needs `ToListAsync`, which
   is EF Core's. Composing `IQueryable<object?[]>` and leaving three lines of materialising to the app keeps EF Core out of the
   package and out of its version policy. If every app writes the same three lines, add a convenience package then (KISS: the
   second use, not the first).
4. **The first candidate with reports (`rc.3`) stops at columns, sorting, paging and CSV (R12).** Grouping stays in the brief as
   "only if still wanted"; the measurements show it cannot use the row shape recommended here. The review asked for totals,
   sums, custom tables and charts as well: they are designed in [Outputs beyond columns](#outputs-beyond-columns) and come after
   `rc.3`, in an order that keeps each step useful on its own.
5. **No long-lived branch (house rule: trunk-based, review continuously).** Done: the work for `rc.2` was merged to `main`
   (PR #25) and published, so each slice is a short branch from `main` (see [delivery](#delivery-in-slices)), never a stack of
   slices on one branch. CI runs only for `main` and pull requests to it, which is one more reason.
6. **The version.** `1.0.0-rc.1` was published on 2024-09-19 and `1.0.0-rc.2` on 2026-12-05 (tags `v1.0.0-rc.1` and
   `v1.0.0-rc.2`, NuGet). The report builder ships as `1.0.0-rc.3` (D2); the version is set when it is released
   (`ai/skills/release.md`).

## How a request flows

```text
GET  /reports?root=orders
  roots the user may use ─────────────────────────────▶ links: Orders · Customers   (the picker)
  ReportSchema for "orders", for this user ───────────▶ filter schema + columns + limits, in the page

POST /reports   (the definition, version 2)
  1. size, JSON, version, unknown members            refuse
  2. root key → the registered root                  not there / not allowed: one message
  3. schema for this root and this user              ◀── the only gate: filter, columns and sort all go through it
  4. filter  → statements (FilterCompiler)
     columns → fields of the schema that can be shown      limits: count, duplicates
     sort    → fields of the schema that can be ordered
  => ReportPlan: immutable, nothing left in it that is text from the browser

RUN (plan, page, size)                        in the root's closed generic code
  q = root.Source(context)                    the app's scope: tenant, soft-delete, row rules
  q = q.Where(userFilter)                     a separate Where: the user's Or can never reach the scope
  q = q.OrderBy(sort…).ThenBy(root.Key)       the key makes pages stable
  q = q.Skip(offset).Take(size + 1)
  rows  = q.Select(x => new object?[] { … })  only the chosen columns
  => ReportQuery { Page, Matching, Export }   IQueryables; the app materialises them
```

## Roots: the allow-list

```csharp
// Illustrative. Registered once, at start-up.
services.AddReportBuilder(reports =>
{
    reports.AddRoot<Order>("orders", "Orders")
        .Source(ctx => ctx.Services.GetRequiredService<ShopDb>().Orders
            .AsNoTracking()
            .Where(o => o.TenantId == ctx.User.GetTenantId()))   // the app's own, mandatory rules
        .UniqueKey(o => o.Id)                                    // unique; orders pages
        .Authorize(ctx => ctx.User.IsInRole("Sales"))            // may this user use this root at all
        .MaxPageSize(100);

    reports.AddRoot<Customer>("customers", "Customers")
        .Source(ctx => ctx.Services.GetRequiredService<ShopDb>().Customers.AsNoTracking())
        .UniqueKey(c => c.Id);

    // Rules follow the type, wherever it is reached from (R4)
    reports.Restrict<Customer>(c => c.CreditLimit, ctx => ctx.User.IsInRole("Finance"));   // one property
    reports.Restrict<Supplier>(ctx => ctx.User.IsInRole("Buyers"));                        // a whole type, and every navigation to it
    reports.Exclude<Order>(o => o.InternalNotes);                                           // nobody, in every root
});
```

- **The key is the contract.** `[a-z][a-z0-9-]{0,39}`, case-sensitive, unique, checked when registering (a duplicate or a
  malformed key throws at start-up, not on the first request). It appears in URLs and, later, in stored reports, so it is
  permanent: renaming a key breaks the reports saved under it. The CLR type is held by the registration and is never sent to the
  browser or read from it.
- **`Source` is required (R2).** `AddRoot` returns a builder that has no way to produce a root without one, and `Key`, too.
  *Alternative:* the app passes the query in when it runs a plan. That puts a `switch` on the root key in the app, which is exactly
  where one root's tenant filter gets forgotten. The cost of the recommendation is that the source is a factory
  (`ctx => IQueryable<T>`) because a `DbContext` is scoped to the request: the `ReportContext` carries the user and the request's
  services.
- **Mandatory filters come first and cannot be widened.** The user's filter is applied as its own `Where` after the source, so
  `scope AND (a OR b)`. A test pins this with a filter that is true for every row.
- **`Authorize` decides whether a user may use the root at all.** A root the user may not use is absent from the picker and is
  refused with the same message as a key that does not exist (no way to learn which roots exist).
- **`Key` is a tie-break.** Every ordering ends with it so that two pages never overlap or skip a row. It should be a surrogate
  (an id), because it orders rows within ties even when it is not a column the user can see.

## One gate: the schema built for the user

The web builder's central idea is *one schema, two readers*: the schema that draws the form is the one that checks the post. The
report builder keeps that and uses it as its security model: **filter, columns and sort all resolve a property path through the
schema built for this user and this root.** There is no second list to keep in step and no separate check to forget.

```text
FilterSchema.For(root type, options, allowed: property => rule is satisfied for this user)
```

- A property the user may not see is **not in the schema**. A post that names it in a filter, a column or a sort gets the message
  a property that does not exist gets: `"X" is not a property that can be filtered on.` (the existing wording for an unknown or
  ignored property; the new messages for columns and sort say the same kind of thing). Hidden and missing cannot be told apart.
- **Rules follow the type (R4).** `Restrict<Customer>(c => c.CreditLimit, …)` applies wherever `Customer` is reached: as the root
  `customers`, or as `Customer.CreditLimit` from `orders`. A rule attached to a root would let `orders` show what `customers`
  hides. `[FilterBuilderIgnore]` and `Exclude<T>` still win, and apply to everyone.
- **The rule is a synchronous predicate over the context**, evaluated once per property when the schema is built. A rule on a
  whole type hides the type's properties and every navigation that leads to it. Keep it to
  claims and roles; do not call a database from it. Its cost, measured on its own, is in [Measurements](#measurements).
- The schema is built per request and per user and is **not cached** (`RESULTS.md`, "Not cached": a stale schema is a security
  fault, not a slow page). A per-user schema makes that more true, not less.
- The page carries the schema of **one root** (R3). The columns and sort lists are derived from the same fields, so they are not
  a second source of truth. A column or sort key is a **value**: a property of the root or of a class reached through
  relationships (`Customer.Name`). A collection is not a value to show or to order by (until measures, e2), and a relationship
  itself is not either.

## Relationships and paths (from `rc.2`)

`rc.2` changes how related objects reach the filter builder, and the report builder is built on the changed model, so it is
written down here once.

- **A relationship is a field that leads to a class**, not a copy of that class's properties under a dotted name. The schema is
  a graph of classes by id (cycles share a class: an order's customer has orders). `FieldSchema.ItemType` is the class a
  collection holds, or the class a relationship leads to.
- **A path is resolved one name at a time through the schema** (`FilterSchema.FindField`): every name but the last must be a
  relationship the schema offers, never a collection or a plain value, and the path may have at most `MaxNavigationDepth`
  names (default 5, part of the schema so that the script and the server agree). Filter conditions, collection groups,
  **columns and sort keys all use this one lookup** (R4: the one gate). A rule on a type applies at every step, so a hidden
  type removes every relationship that leads to it.
- **The picker is a path above a list.** Choosing a relationship moves it into a path (`Order › Customer ›`) and the list
  offers what it leads to; earlier steps are a way back. The list has up to three headings: properties, collections,
  relationships. The report builder's **column and sort pickers are the same control** over the same schema, offering the
  value fields and the relationships that lead to more, but not collections (D7).
- **A collection group matches any item or every item** (`"match": "All"` in the posted form, `FilterGroup.Match` in the
  library), and the collection can sit behind relationships (`Customer.Orders`). A measure over a collection (e2) is a
  different question ("how many lines", "the sum of quantity") and does not use it; a measure's filter is a filter, and may
  contain such groups.
- **A schema holds every class it can reach**, so on a large model the page for a root can carry a lot. Slice a measures it
  (size and build time) on a realistic model, and `Exclude<T>` / `[FilterBuilderIgnore]` / `Restrict<T>` are the way to keep
  classes out. If the schema is too big, the answer is to send the classes a root's paths can reach within the limit, not to
  go back to copying their properties.

## The posted document, version 2

```json
{
  "version": 2,
  "root": "orders",
  "filter": { "type": "group", "connector": "And", "items": [
    { "type": "condition", "field": "Placed", "operation": "GreaterThanOrEqual", "values": ["2026-01-01"] }
  ] },
  "columns": [ { "field": "Reference" }, { "field": "Customer.Name" }, { "field": "Total" } ],
  "sort":    [ { "field": "Placed", "direction": "Desc" } ]
}
```

- **`filter` is exactly the version 1 `root` node**, so the existing compiler reads it unchanged. `root` changes meaning (it was
  the group; it is now the key), which is the one reason this is version 2 and not an addition to version 1. The standalone
  filter builder keeps reading and writing version 1.
- **Plain text, validated against the schema.** A `field` is looked up, never used to reach into the class; `direction` is `Asc`
  or `Desc`; there is no member that holds a type name, a method name, an expression or SQL.
- **No page number, no page size, no format.** Those belong to *running* a report, not to what the report *is*. The definition is
  what gets saved and shared; the page comes from the request and is clamped by the root's limits.
- **Unknown members are refused (R5)**, where the version 1 reader ignores them. A stored or shared report that carried a member
  an older server does not understand must fail, not run as something it is not. That also makes additions safe: `columns` and
  `sort` can arrive in a later slice than `root` and `filter` without a version bump, because a server without them refuses a
  document with them. A change in what an existing member *means* bumps the version.
- **Headings are the schema's labels (R10).** A user-typed heading is text from a browser that ends up in HTML and in a CSV
  header (see [Export](#export)). It can be added with saved reports if it is wanted.
- **Upgrade path:** a stored document is read through `ReportDocument.Upgrade(json)`, which is a chain of small, pure functions
  from each older version. Version 2 is the first, so the chain starts empty; the seam exists so storing documents does not
  freeze the format.
- Limits reuse `FilterBuilderOptions` (`MaxPayloadLength`, `MaxConditions`, depth, values) and add the report's (below).

## Building a plan without naming the class

A `Filter<T>` needs `T`, and a report's `T` is chosen at run time. The question is where the generic code runs.

**Recommendation (R6): close the generics where the class is known.** `AddRoot<T>` is called with the type, in the application's
code. It creates a `ReportRoot<T>` that implements a non-generic `ReportRoot` base: the generic methods (`new Filter<T>`,
`ToExpression`, `Where`, `OrderBy`, `Select`) are ordinary code inside it, and everything else sees `ReportRoot`. The posted
text only ever selects *which* registered object to use.

**Alternative:** keep `FilterBuilderModel`-style code and call `typeof(Filter<>).MakeGenericType(type)`,
`Activator.CreateInstance` and `MakeGenericMethod(type).Invoke` on each request. It works, and `FilterCompiler` already does the
same for each statement.

The cost of the two, measured on the same checked filter (see [Measurements](#measurements)): reflection on each request added
about 2 µs for a 3-condition filter (13.1 to 15.2 µs) and nothing that can be told apart from noise for 20 and 100 conditions; a
whole post, schema and check included, differed by 2% or less (281 and 282 µs, 456 and 463 µs, 1,282 and 1,305 µs).

So the choice is not about speed; it is about what the browser can influence (nothing, in the recommended one) and about
`IFilter.ToExpression<T>()` and `IFilter.Items`, which the alternative would call through reflection. No change to the `Api`
interfaces is needed. (Adding a non-generic `ToExpression(Type)` to `IFilter` would break anyone who implements it.)

## Running a plan: the shape of a row

A plan names columns by path. Running it means a `Select` whose members are known only at run time.

| Option | How it works | Result |
| --- | --- | --- |
| **O1. `object?[]` by expression tree** (recommended) | `x => new object?[] { x.Reference, x.Customer.Name, … }`, built per request from the plan | Translates; selects only the chosen columns; the headings are held once, by the plan |
| O2. A dictionary per row | `new Dictionary<string, object?> { … }`, or O1 and then a dictionary | Translates both ways; about 20% more memory a row (125 KB against 104 KB for a page of six columns) and no speed difference beyond noise. Every row repeats the names the plan already holds |
| O3. A registered typed result | The app writes `OrderRow` and the root's `Select`; the user's column choice hides columns | The query is always one shape; every column is always read; per-user columns need conditionals in the projection; a column the user did not choose is still fetched |
| O4. A generated class | `Reflection.Emit` a class for each set of columns, then a `MemberInit` | Translates; making the class and a way to read it took 3.3 to 5.3 ms for each new set of columns (an `object[]` projection took 30 to 60 µs), and it was not faster once built. It also keeps a type for every set a user tries |
| O5. The whole entity, then pick | Read `x`, then read columns from it with compiled getters | About twice as slow a request and 2.4 times the memory (247 KB against 104 KB for six columns), and it reads columns nobody asked for, including ones the user may not see |

**Recommendation: O1.** It is the only one that needs no per-set machinery, adds nothing to keep, reads only what was asked
for, and was not measurably slower than the compile-time shapes it stands in for. The numbers are under
[Measurements](#measurements); the facts the choice rests on:

- **It translates** in EF Core 10 (SQLite): `Select(x => new object[] { … })` after `Where`, `OrderBy`, `Skip` and `Take`, with the
  filter's values still parameters, only the chosen columns in the `SELECT`, and a join only for a related object that a chosen
  column reaches.
- **The null guard is for objects in memory, not for the database.** `x.Customer.Name` throws `NullReferenceException` over a list
  when the customer is missing; `x.Customer == null ? null : x.Customer.Name` does not, and EF Core produced identical SQL with and
  without it. The projection therefore always guards: one code path, a microsecond or two to build, and no change to the SQL. The filter side already does this
  (`ExpressionExtensions.GetExpression`).
- **A new set of columns costs a translation** (about 6 ms measured here) and two entries in EF's query cache. This is true of every
  option and is the real cost of letting users choose columns: a report that is run again with other values is the cheap path
  (one cached plan); a report with a new column set is not. EF's cache is bounded (10,240 units, 5% dropped when full, as the earlier experiment made its own), so
  a user cycling through column sets cannot grow it without limit, but can push other queries out. That is what the column and
  request limits are for.
- **EF Core already turns `Skip` and `Take` constants into parameters**: 400 requests over 40 different pages added no cache
  entries as constants or as variables. No holder is needed for the page, unlike for the filter's values.
- **Grouping cannot use O1.** `GroupBy(x => new object[] { … })` does not translate (EF cannot compare arrays). A `ValueTuple` key,
  a generated class and an anonymous type did (tested with two columns). Grouping is therefore a different projection design, not
  an extension of this one, which is why it is deferred (R12).

Rows come back as `object?[]` in the order of `plan.Columns`. A `ReportFormatter` turns a cell into text by the column's kind
(an enum member's label, `Yes`/`No` from `FilterBuilderLabels`, dates by culture for the page and ISO for the file).

**Who materialises (R8).** The library returns a `ReportQuery` of ordinary `IQueryable`s; the app runs them:

```csharp
// Illustrative
var query = plan.Compose(context, new ReportRun(page: 2, size: 50));
using var cts = query.LinkToken(HttpContext.RequestAborted);          // applies the time limit

var rows  = await query.Page.ToListAsync(cts.Token);                   // size + 1 rows
var total = run.IncludeTotal ? await query.Matching.CountAsync(cts.Token) : (int?)null;
var page  = query.ToPage(rows, total);                                 // trims the extra row; sets HasMore
```

*Alternative:* an executor interface the app registers (`UseEntityFramework()`), so `await plan.RunAsync(…)` is one line. It is a
good convenience and a bad first abstraction; it can be added as a small package without changing anything above.

## Paging, sorting and cost limits

| Limit | Default | Why |
| --- | ---: | --- |
| Columns in a report | 25 | Rows are fetched whole; width is cost |
| Sort columns | 3 | |
| Conditions in the filter | 30 (the filter builder's own default is 100) | A report is run more often than a search form is |
| Page size | 50 (maximum 200; a root can lower it) | |
| Maximum offset | 10,000 rows | `OFFSET` makes the database read and discard; beyond this, narrow the filter or export |
| Time limit for a page | 30 s | The app passes it as a cancellation token and should also set the command timeout |
| Rows in an export | 50,000 (a root can change it) | |
| Time limit for an export | 120 s | |
| `RequireFilter` (per root, off) | off | For a very large table: a report must have at least one condition |

These are proposals to confirm, not measurements; each is a setting. The time limits are only honoured if the app passes the
token to the provider and sets `CommandTimeout`; the documentation says so.

- **Offset paging, one extra row (R9).** `Take(size + 1)` says whether there is a next page without a `COUNT`. A total is a second
  query over the same filter and scope, run only if asked. *Alternative:* keyset paging avoids the deep-offset cost but needs a
  strict total order over user-chosen, nullable, mixed-direction columns and cannot jump to page 7. Revisit if a root has millions
  of rows.
- **Ordering is stable.** Every `OrderBy` ends with the root's `Key`. Without it, two rows with equal sort values can swap between
  pages. Sorting by text uses the database's collation, nulls sort where the provider puts them, and an enum sorts by its number,
  not its label; the guide says so.
- **A column may be sorted if the user may see it, whether or not it is shown.** (Sorting by a column the user can see cannot
  reveal anything they could not read.) *Alternative:* only shown columns. Simpler to explain, and it makes no difference to what can be learned.
- **Result size.** The page and export caps bound rows; the HTML table shortens long text (a `Notes` column of megabytes would
  otherwise be fetched and rendered). Roots with very large text columns should leave them out of the schema.

## Security

The posted report is untrusted input, like the posted filter. The model: *the browser names things by key and path; the server
decides, for this user, what each key and path means.*

| Threat | Control | Pinned by a test that… |
| --- | --- | --- |
| The browser names a type, method or table | Roots by key; fields by schema path; no member can hold a type or SQL; unknown members refused | posts a type name in each member and a `$type` |
| A root the user may not use | `Authorize`; same refusal as an unknown key | compares the two responses |
| Filtering on a column the user cannot see (leaks its values) | The schema is per user; the filter resolves through it | tries every restricted property in a condition |
| **Sorting on** a hidden column (leaks its order) or **choosing** it | The same schema | tries every restricted property as a sort and as a column |
| **Aggregating** a hidden column (later; `Sum(Salary)` leaks) | Aggregates resolve through the same schema | (slice e) |
| A user widens the app's scope (`tenant = 1 OR true`) | The source is the root's; the user's filter is a separate `Where` | runs a true-for-all filter and counts only the tenant's rows, for the page, the **count** and the export |
| A hidden column is read though not shown | The projection selects only the chosen columns | asserts the SQL's `SELECT` list |
| Related rows from another scope (`Order.Customer` in another tenant) | **The app's job**: global query filters on the related entity. The documentation says so, and the sample does it | the sample's test has a customer from another tenant |
| A property rule on one root bypassed through another | Rules follow the type | a hidden property is absent from every root that reaches it |
| Resource exhaustion | The limits above; `RequireFilter`; the filter builder's own limits | posts one over each limit |
| A page of enormous text | Truncation in the table; leave such columns out | |
| **CSV injection** in an export (`=HYPERLINK(…)`) | Text cells that start with `=` `+` `-` `@` tab or CR are prefixed with `'`; only text cells, never numbers | a golden file with each trigger |
| Script injection through a heading or cell | Razor encodes; the schema is JSON in a non-executing block with `<` escaped, as now; headings are ours | renders `<script>` as a value |
| A stored report used to borrow rights | It is parsed and checked again, for the **runner**, on every run | runs a Finance report as a user who is not in Finance |
| A stored report silently running as something else | An unknown member or version is refused; a refused condition refuses the report (a dropped condition widens the result) | |
| Learning what is hidden from an error message | One message for hidden, missing and not allowed; the detail goes to the log with the report id | compares the messages |
| Cross-site request | POSTs carry the anti-forgery token, as the filter builder's do. Running a saved report by id is a GET and read-only | |
| Results leaking between users through a cache | Documentation: key any cache by user and scope; the library caches nothing | |
| Unaudited exports | A structured log entry per run (root, user id, hash of the definition, rows, duration — never values) | |

**Reduce the blast radius at the database:** the report's connection should be a read-only login (or a replica). A bug in the
projection or the scope then cannot write. This is the app's job and the guide says it first.

## The interface

**It is a composition, in the same Razor class library (D1).** `ExpressionBuilder.Web` is already a Razor SDK project
(`Microsoft.NET.Sdk.Razor`): a tag helper (`<filter-builder>`), a view component it wraps, a view, and static assets served from
the package. `<report-builder>` is a second tag helper in that library. It draws the root picker and the columns, sort and run
parts, and renders the **same filter builder view component** for the filter, so the filter builder's markup, templates,
script and tests are reused, not copied. The one change to the filter builder is an `internal` way to render a `FilterSchema`
that was already built (for this user and root) instead of a `Type` (D8): `FilterBuilderViewComponent.ViewModel(name, schema, json,
id)` builds the view's model, and `<report-builder>` renders the filter builder's view (`Components/FilterBuilder/Default`, so an
application's copy of that view still wins) with it. The view component's one `Invoke`, which `FilterBuilderTagHelper` calls, is
unchanged and hands off to the same method. The report script wraps the filter builder through its markup contract (its `[data-eb-input]` and `eb:change`) rather than
by importing its module: the tag helper loads the filter builder's module with a `?v=` for cache busting, and a second copy
of it, imported without one, would start every filter builder on the page twice (found when slice b was built).

The page for a root, from top to bottom, in the same markup contract as the filter builder (`data-eb-*` attributes and
`<template>`s that the view owns and the script clones):

1. **Root picker.** A list of links (`<nav aria-label="Report on"><ul>`, the current one `aria-current="page"`) to `?root=key`,
   showing only the roots the user may use. It is a GET: no script, no form (a `<select>` inside the user's form would submit the
   whole filter into the URL). If anything would be lost (conditions, columns or a sort), the script asks before leaving:
   each takes as long to choose as the others (decided 2026-12-10, #98; slice b asked only for conditions).
2. **The filter builder**, unchanged, for the chosen root's schema.
3. **Columns.** The path picker of the filter builder (a path of relationships above a list of the fields that can be shown;
   D7), an *Add column* button, and an ordered list of the chosen ones, each with move up, move down and remove buttons (R14, decided; drag and drop
   is parked, and would sit on top of the buttons). Focus goes to a sensible
   neighbour after every removal or move: this is where the filter builder had bugs (focus lost after removing a condition), and the
   keyboard tests will cover it from the start.
4. **Sort.** Up to three rows of field, direction and remove, with *Add sort*.
5. **Run.** *Run*, *Download CSV*, and the results table with a pager (buttons that post the definition again with a page number,
   so no state sits in the URL).

New templates: `column`, `sort`. All the text is in a `ReportBuilderLabels` beside `FilterBuilderLabels`, translated the same way,
and a run announces its result (`role="status"`: "50 rows"). The report script (`report-builder.js`, a second bundle, so a page with only a filter builder does not load
it) assembles one hidden input from the filter builder's `json`, the
columns and the sort. The Razor view can be replaced as the filter builder's can. It works under the same strict CSP.

## Export

- CSV (RFC 4180), UTF-8 **with** a byte-order mark by default (the people who export a report open it in Excel), switchable.
- Dates are ISO 8601, numbers invariant, enums are their labels, booleans `true`/`false`, so the file does not depend on the
  server's culture.
- Text cells are neutralised against formulas (see Security). Numbers are written as numbers.
- It streams: `Export` is an `IQueryable` the app turns into an `IAsyncEnumerable` (`AsAsyncEnumerable`), and the writer takes
  that, so memory does not grow with the rows.
- **The row cap is checked before streaming (R11).** A `COUNT` over the same filter and scope runs first; if it is over the cap
  the response is a refusal that says to narrow the filter. Truncating at the cap would hand over a file that looks complete.
  *Alternative:* stream to the cap and append a marker row; it saves a query and makes a worse file.
- The file name is made from the root key and the date, never from user text. `Content-Disposition: attachment` and
  `X-Content-Type-Options: nosniff`.
- Not in the first release: Excel files (a dependency), JSON (a few lines in the app from `object?[]`).

## Outputs beyond columns

*Raised in the review:* who chooses what is output ("SELECT") and how it is formatted: does the library, or the application? Can
a report have custom columns (a sum of some variable), custom tables, charts? How would they tie in?

**Recommendation (R18): the library owns choosing and formatting the output, in a closed vocabulary, and builds it up in steps
that each stand alone.** The user never types an expression: they pick from a list, and the server compiles only what the schema
for that user allows, exactly as for a filter. An application that needs something outside the vocabulary still has a way out:
slice c delivers a **checked, ordered list of columns** the application can project itself.

### The ladder

| Step | A report can then show | How it is built | Row shape | Measured |
| --- | --- | --- | --- | --- |
| 0. Slices c, d | A property or a path through related objects (`Customer.Name`) | `object?[]` projection, as above | `object?[]` | Yes |
| **e1** Totals | A **totals row** under the table: count, sum, average, minimum, maximum of chosen columns **over every matching row**, not just the page | One more query over the same `Where` (the scope plus the user's filter), only when asked, like the total | Unchanged; the totals are a separate small result | No |
| **e2** Measures | A column that is an aggregate **of a collection on the row**: "number of lines", "sum of `Lines.Quantity`", optionally only the lines that match a filter | A correlated aggregate inside the same `Select` (`o.Lines.Where(f).Sum(l => l.Quantity)`); the filter is the filter builder again, aimed at the collection's type | Unchanged: it is still one value per row | No |
| **e3** Grouping | "Total by customer", "orders per month": group-by columns plus measures | `GroupBy` with a key that EF can compare; the key is **not** an `object[]` (see Measurements, section 5) | Changes | Translation only (two columns) |
| **g** Computed columns | A value worked out from other columns: `Quantity × UnitPrice`, a text join, a date part, `if filter then a else b` | A small expression tree of validated nodes (below) inside the `Select` | Unchanged | No |
| **h** Charts | A bar, line or pie drawn from a grouped result | Rendering only; needs e3 | | |

Nothing above the first row is measured. Each of e1 and e2 should be translated and costed (in the benchmark project, as this
document's numbers were) **before** its slice is built; that is the first task of the slice, and the numbers go in this document.
EF Core normally translates an aggregate over a navigation collection inside a `Select`, but that is a belief until it is run
against the providers in use.

**Per-row measures (e2) are the cheap way to get "sums of certain variables"**, and they do not need grouping: the answer is
still one value per row, so the `object?[]` shape is kept. Only summing across rows into groups (e3) changes the shape. What
e2 costs is database work: each measure is a correlated subquery, so a report with ten of them is ten subqueries per row of the
page. They are limited (a few per report) and each one counts towards the report's cost limits.

### "An output expression, not a result-type expression"

The filter side builds a **predicate**: every `IOperation` produces a `bool`. The output side builds a **value**, which is a
different family and does not reuse the operations. It should be a small tree in the posted document, validated against the
schema, never text that is compiled:

```json
{ "columns": [
    { "field": "Reference" },
    { "measure": "sum", "field": "Lines.Quantity", "where": { "type": "group", "connector": "And", "items": [] } },
    { "expr": { "op": "multiply", "left": { "field": "Quantity" }, "right": { "field": "UnitPrice" } } }
] }
```

- **Nodes are a closed set**, each type-checked when read: a field (from the schema), a constant, arithmetic (`add`, `subtract`,
  `multiply`, `divide`), text join, a date part, `coalesce`, and `if` whose condition is a **filter** (the existing builder and
  compiler) with two values. There is no member that names a method, a type or SQL.
- **The existing manipulators are the unary steps.** `IEntityManipulator` (`ExpressionMethodManipulator`, `ReplaceManipulator`)
  already turns a value into a value (the library's "adjustments"), so a text or date column can use the same list the filter
  does. That is reuse, not a new mechanism.
- **Operations, filters and output share one gate.** A field inside a measure, an arithmetic node or an `if` is resolved through
  the schema built for the user. `Sum(Salary)`, `Salary * 0` and `if Salary > 100 then 1 else 0` all leak Salary as surely as a
  filter on it does, so none of them can name it. (The test is the matrix again: every restricted property, in every node type.)
- **Types are checked.** Arithmetic only on numbers, with the result type promoted as C# does; a mismatch is a refusal with the
  usual message, not an exception from EF. Division by zero and overflow are the database's behaviour, and the guide says so.
- **Limits**: nodes per expression, expressions and measures per report, depth. Each is a setting with a proposed default, and
  each is tested by posting one over it.
- **The UI is the expensive part, not the compiler.** A free tree editor is hard to make keyboard-, touch- and
  screen-reader-friendly. Recommendation: start with **one row per column**, `[operation] [left] [right]` where each side is a
  field or a constant (so `Quantity × UnitPrice`, and chain by adding another computed column that uses the first only if a need
  appears), and `if` as a row with a nested filter builder. That covers the sums, differences and ratios that reports ask for.
- **Headings.** A computed column has no schema label, so its heading must come from somewhere. Start with a generated one
  ("Sum of Lines.Quantity", "Quantity × UnitPrice"); a heading the user types is [R10's](#recommendations-at-a-glance)
  alternative and arrives here if it is wanted, with the encoding rules (HTML, CSV) that come with it.
- **Sorting by a computed column or measure** is an alias in the `OrderBy`; allowed in the slice that adds the column, with the
  tie-break unchanged.

### Tables and charts

A result is **headings, a kind per column, and rows of cells**. A table, a CSV file, a JSON response and a chart are *renderers*
of that one result; none of them should know how the query was built. That is what makes "custom tables and charts" a
rendering question once the result is right.

- **A custom table**: with e1 to e3 it is already one: chosen columns, measures as columns, a totals row, or groups. A
  **cross-tab** (rows by one thing, columns by another) is a grouped result with two keys drawn as a grid: a renderer on e3.
- **Charts need e3.** A chart is a grouped report with one or two group-by columns and one or more measures: "orders per month"
  is `groupBy: month`, `measure: count`. A chart of ungrouped rows is a chart of the page, which is rarely what anyone wants.
- **Do not ship a charting library.** The platform and the project's KISS rule point the same way. Decided (D6): data mainly, and a tiny built-in
  renderer to be considered when slice h is picked up:
  1. **Data first.** The result is available as JSON (the page's script keeps it, fires an event with it, and the application can
     ask for it as JSON), so the application can use whatever it already uses to draw.
  2. **The table is always there.** A chart without its data table is not accessible; the table is the accessible alternative and
     stays rendered.
  3. **A built-in chart, to be considered when h is picked up**: a small inline SVG bar and line renderer in the report script, coloured by the same CSS
     custom properties as the rest, working under the strict CSP (no inline script or style), with the browser and axe tests the
     filter builder has. Not before the application has a reason to prefer it over its own.
- **What the application can do now.** Slice c gives it a checked column list and slice d a page of `object?[]` with headings, so
  it can already render a table of its own, or feed a chart.

### Security and cost of this section

The table in [Security](#security) already lists aggregating a hidden column; computed columns, `if` and measures add the same
row for each new node type. Two new costs to bound: **correlated subqueries** (measures) and **expression size**. Both are
limits that a post can exceed, and both have a test that posts one over. Totals and group counts are limited like the page and
export. A totals or grouped query is read-only and scoped exactly as the page is: the scope first, then the user's filter, then the
aggregate, and a test pins that with the "true for every row" filter for every new query the library composes.

## Delivery in slices

**Before the first slice** (each its own commit or branch, none is feature work):

1. Done: `rc.2` was merged to `main` (PR #25) and published on 2026-12-05. Branch each slice, and each change below, from
   `main`.
2. Mechanical: split `FilterCompiler.Compile(string)` into reading and `Compile(FilterNode)`; no behaviour change.
3. Small and behaviour-neutral: render the filter builder's view from a built `FilterSchema`, not only from a class (D8,
   [#51](https://github.com/TopMarksDevelopment/Expression-Builder/issues/51)).

Each slice stands on its own: after it, the library does something useful, the documentation says what, and `main` can be
released. They are released behind documentation, not a flag.

**What ships when (D2).** `rc.2` is published (2026-12-05). **`rc.3` is slices a to d**: several roots, the picker, columns and sort,
and running with CSV export, in the sample app and in an application. Slices a to c are useful alone, so a slice may be
published as a prerelease of its own if the application wants it earlier. After `rc.3` comes a soak (the owner's own
application and workforce), then `1.0.0`. **Consequence to weigh:** `1.0.0` freezes the public API it contains. Everything
in `rc.3` that is public becomes a promise, so keep the new surface small: `internal` until an application needs it, and the
members that are illustrative above (`ReportQuery`, `ReportRun`, the root builder) are the ones to review hardest during the
soak. Slices e to h (below) are additive and can ship in `1.0.x` or `1.1.0`; the "unknown members are refused" rule (R5) is what
lets a document gain `totals`, `groupBy` or computed columns later without a version bump.

**Reviewed before `rc.3`** ([#56](https://github.com/TopMarksDevelopment/Expression-Builder/issues/56), 2026-12-15): every
public addition of slices a to d is something an application uses, and stays public, with five changes. The root builder's
`Key(x => x.Id)` is `UniqueKey`, as "key" already names the root's posted key; `Authorise` is `Authorize`, the platform's
spelling and the only British one in the public API; the labels `MoveUp` and `MoveDown` are `MoveColumnUp` and
`MoveColumnDown`, beside `RemoveColumn`; `ReportBuilderTagHelper` is sealed; and `ReportBuilderOptions.Roots(context)` is
`internal`, as the tag helper and a replacement view's model (`ReportBuilderViewModel.Roots`) already list the roots.

### Slice a. Several roots, the user's schema, a non-generic build

*Delivers:* `AddReportBuilder`, `AddRoot<T>(key, label)` with `Source`, `UniqueKey`, `Authorize`, `Restrict`, `Exclude`; the roots a
user may use; `FilterSchema` built for a user and a root; `ReportBuilderModel.Build(context)` that returns a `ReportPlan` holding
the checked filter; `plan.Source()`, the scoped and filtered query for the root as an untyped `IQueryable`. (Not
`Source(context)`: the plan keeps the context it was checked for, so it can't be run for another user;
decided on review of slice a, 2026-12-07. Slice d's `Compose` should follow it.) Useful alone:
a page that filters one of several classes and shows the entities.

*Tests:*

- Registration: duplicate key, malformed key, missing `Source`, missing `Key`, a non-class: each throws, at start-up, with a
  message that says what to do.
- Roots: a user sees only the roots they may use; **an unknown key and a root the user may not use produce the same error**.
- The schema per user: for every root × user × field, *offered if and only if allowed* (a matrix, like
  `OfferedOperationsWork`); a type rule reached through a navigation; `FilterBuilderIgnore` beats a permission; the JSON for a
  root with no rules is identical to `FilterSchema.ToJson()` (the existing fixture still passes).
- The document: wrong version, no root, unknown member at each level, oversize, deeply nested, `$type`.
- Non-generic build: two roots in one process; each plan's expression has its own root type; each result matches LINQ over the
  same data (the oracle approach of `EfCoreTests`).
- **Scope:** the app's scope and a filter that is true for every row return only the scope's rows, in memory and through SQLite.
- EF Core: the filter's values are parameters, and different values share one cache entry (as `EfCoreTests` already proves for
  one class).
- Public API check (`docs/standards/testing.md`): additions only; list them in the changelog.

### Slice b. The root picker

*Delivers:* `<report-builder>` renders the picker and the chosen root's filter builder; `?root=` handled; the script confirms
before discarding conditions (and, from slice c, columns and sort); the sample shows several classes. Useful alone: a multi-class search page.

*Tests:* the tag helper lists only the allowed roots, marks the current one, and handles an unknown or disallowed `?root=` by
showing the first allowed root and no error that distinguishes the two; client tests for the confirm (model and DOM, against the
real view); the sample app over HTTP; **browser tests** (Chromium, Firefox, WebKit): choose a root with the keyboard, the
builder shows that root's fields, the filter is reset, axe in light and dark; the strict-CSP published-app test still passes.

### Slice c. Columns and sort

*Delivers:* `columns` and `sort` in the document; their validation; the column and sort UI; `plan.Columns`, `plan.Sort`. Useful
alone: an app gets a **checked, ordered list of columns and sort keys** it can use with its own projection.

*Tests:* a hidden property refused as a column and as a sort with the same message as a missing one; non-value fields (related
objects, collections) refused; a path through a collection, through a plain value, or longer than `MaxNavigationDepth` refused
with the same message; a column behind a restricted type refused; duplicates; limits (columns, sorts); order preserved; the matrix extended to columns and sort; the
fixtures in both directions (`client/test/fixtures/posted/` gains report documents, and a .NET test builds each);
client model and DOM tests; browser tests for the whole flow with the keyboard alone, **focus after every add, move and remove**,
names and roles, axe.

### Slice d. Execution and export, in the sample app

*Delivers:* `plan.Compose(context, run)` returning `ReportQuery`; the projection, ordering, tie-break, paging and limits; the
formatter; the results table and pager; the CSV writer; the sample app on EF Core with SQLite and several roots (a tenant scope,
a soft-delete global filter, a Finance-only column, a customer from another tenant).

*Tests:*

- An **oracle**: generated definitions (seeded; many combinations of columns, sorts, filters and pages) run through SQLite and
  compared with LINQ over the same objects.
- SQL assertions: the `SELECT` list is exactly the chosen columns (a hidden column is never read); values and page numbers are
  parameters; different values and pages share one cache entry; a new column set adds two.
- Paging: no overlap or gap across pages with many ties; `HasMore`; the maximum offset; the total is scoped.
- The projection over objects in memory with a missing related object (the case that throws without the guard).
- Limits: each refused; the time limit cancels (a provider that honours the token).
- Export: a golden file with commas, quotes, newlines, Unicode, a BOM, and every formula trigger; the cap refuses before
  streaming; streaming does not buffer (memory stays flat for a large export).
- Browser tests: run a report; download the CSV and compare; the published-app test under a strict CSP.
- Benchmarks kept in `tools/ExpressionBuilder.Benchmarks` (the ones used for this document).

*As built* ([#55](https://github.com/TopMarksDevelopment/Expression-Builder/issues/55), with
[#84](https://github.com/TopMarksDevelopment/Expression-Builder/issues/84)); the guide has the details:

- `plan.Compose()` takes **no context and no run**: the plan keeps the context it was checked for (slice a's rule), and the
  page is posted beside the report as `ReportBuilderModel.Page`, so `Build` checks it against `MaxOffset` in the one refusal
  path. `ReportQuery` has `Page`, `Matching` (unordered, for a count: a total, or the count before a download) and `Export`,
  each an `IQueryable<object?[]>`; `LinkToken(token)` (the page's time limit); `ToPage(rows, total)` → `ReportPage`
  (`Rows`, their `Text`, `HasMore`, `Next`, `Total`…); `CheckExport(count)`; and `Csv(rows)`, an `IActionResult` that
  streams the file and applies the export's time limit. No `ReportRun` type: a page size per request is not offered.
- **A report must have at least one column** (decided in this slice). A default set would change what a saved report
  shows whenever its class changed (the reason for R5); refusing now and relaxing later is not a breaking change, while
  the reverse would be. `plan.Source()` is unchanged for an app's own projection.
- `<report-builder>` renders *Run* and *Download CSV* (to `download-action`) as well as the table and the pager: *Run* must
  be the form's first submit button, or Enter in a field would press the pager.
- The limits are app-wide (`PageSize`, `MaxOffset`, `PageTimeLimit`, `MaxExportRows`, `ExportTimeLimit`) and
  `RequireFilter()` is per root. A root's own page size and export limit are
  [#100](https://github.com/TopMarksDevelopment/Expression-Builder/issues/100), to add if an application needs them.
- **Logging (#84):** the library logs, through the request's `ILoggerFactory` (category
  `TopMarksDevelopment.ExpressionBuilder.Web.Reports`), as [Documents that change](#documents-that-change) has it ("the log
  entry the library writes"); a callback for the app would have been public API to freeze for no gain over a logging
  provider. A refusal is logged at `RefusalLogLevel` (`Warning`) with which root or property and why; a page and a download
  at `Information` with the root, the user, an id that is a hash of the definition, the rows and the duration; never a
  value. The hash stands in for the "report id" until saved reports (slice f) have ids of their own.
- The download is typed `application/octet-stream`, not `text/csv`: WebKit (the browser tests' engine) shows any `text/*`
  response it can display in the page, `Content-Disposition: attachment` or not, so its users would have seen the rows
  rather than got the file. The `.csv` name and the byte order mark say what it is.
- Found while building it: SQLite can't `ORDER BY` a `decimal` (the guide says to convert it), and it checks a
  cancellation token between rows, not inside one long step such as a count. The time-limit test therefore reads rows.

### Slice e. Totals, measures and grouping (after `rc.3`)

Designed in [Outputs beyond columns](#outputs-beyond-columns), as three steps that each stand alone: **e1** a totals row, **e2**
measures per row, **e3** grouping. Aggregates are an allow-list by kind (count for all; sum and average for numbers; minimum
and maximum for numbers and dates) and go through the same schema, because `Sum(Salary)` leaks Salary as surely as a filter
does. Tests, for each step: an oracle against LINQ over the same data, and every restricted property refused as an aggregate
and (e3) as a group key.

### Slice f. Saved reports and built-in reports

See [the section below](#saved-reports-and-built-in-reports). It depends on c and d, not on e, so it can come before or after it.

### Slices g and h. Computed columns; charts

Designed in [Outputs beyond columns](#outputs-beyond-columns). **g** needs a value-expression vocabulary of its own; **h** needs
e3. Neither is in `rc.3`.

**Order after `rc.3` (recommendation):** e1, f, e2, e3, g, h. e1 is the cheapest thing a reader of a table asks for; f is what
makes reports something a workforce comes back to; e3 and h are the biggest changes and want the soak's feedback first. The order
is decided (D5).

## Saved reports and built-in reports

*From the brief:* any report can be saved as a "built-in" report for the application (a dashboard, a "Your reports" page), with a
name, stored, and optionally **global** (shown to everyone).

**What is stored: the version 2 document, as text** (R13). Not the library's own JSON, which names .NET types, and not a
compiled form. It is already validated on the way in and is the same thing the browser posts.

```text
SavedReport
  Id               guid
  Name             text(100)     encoded wherever shown
  Description      text(500)
  RootKey          text(40)      copied from the document, for listing and for finding reports a removed root orphaned
  Definition       text          the document; capped at MaxPayloadLength
  DefinitionVersion int          so out-of-date documents can be found and upgraded
  Scope            Private | Global       (Shared with roles: later)
  OwnerId          text          from the claim the app names
  TenantId         text?         the store is itself a row-scoped data set
  Created, Updated datetimeoffset;  UpdatedBy text
  Revision         int           optimistic concurrency
```

**The store.** `IReportStore`: list for a context, get, save (with the expected revision), delete. Every method takes the
`ReportContext` and **the store applies its own row rules**: a user lists their own, the global ones, and nobody else's, within
their tenant. Implementations: an in-memory one (tests and the sample), and an EF Core one as its own package
(`…Reports.EntityFrameworkCore`: the entity, `modelBuilder.ApplyReportStore()`; the app owns its migrations). A custom store is
the same interface. *Alternative:* no interface, only an EF entity; it ties every app to EF Core and makes the in-memory tests
different from production.

**Running a saved report:** load the document; **parse and check it again, for the user who is running it, against today's
schema**; run it. A report is never run with its author's rights, and a stored document is not trusted merely because it was
once valid (R13): the schema may have changed, the user may be someone else, and the row in the database is writable by more
people than the page.

- A condition that cannot be satisfied (a property removed, or one the runner may not see) **refuses the whole report**. Leaving
  it out would widen the result, which is the wrong direction to fail in.
- A column that cannot be shown: **refuse the report (decided, D3).** The author of a global report has to stick to columns
  everyone who runs it can see. (Leaving the column out with a note would be friendlier but quietly changes what the report
  says; the same rule applies to a computed column or measure that reaches a hidden property.)
- The message to the runner is the single generic one; the detail (which property, which report) goes to the log.

**Saving.** A user may save privately. Choosing *Global* needs a permission the app defines
(`reports.CanPublishGlobal(ctx => …)`), because a global report is visible to everyone and a definition can contain literal values
(a filter on someone's name). The UI says so. Limits: reports per user, name length, definition size.

**Built-in reports in code.** `reports.AddBuiltIn("orders-this-month", "Orders this month", json)`: read-only, global (or with
`Authorize`), validated **at start-up** with a context that has every permission so a typo is found on deploy, then validated
again for each runner. They sit in the same list as saved ones.

**Showing them.** A "Your reports" page is a list from `IReportStore` plus the built-ins, each linking to
`/reports/run/{id}`. A dashboard tile is a view component (`<report-table report="orders-this-month" />`) that runs a saved or
built-in report and renders the first page; it is subject to the same checks. Editing loads a stored document into the builder
(like `FromFilter`, it refuses rather than show something that means something else).

*Storage needs, in short:* one table (above) and one index each on `(OwnerId)` and `(Scope, TenantId)`; no stored results; nothing
secret. Slice f depends on c and d.

## Measurements

Costs were measured with throwaway code in `tools/ExpressionBuilder.Benchmarks` before any recommendation here relied on them.

### Machine and method

| | |
| --- | --- |
| Date | 2026-10-15 |
| CPU | AMD Ryzen 5 3600X, 6 cores / 12 threads |
| OS | Windows 11 (10.0.26200) |
| .NET | SDK 10.0.402, runtime 10.0.13 (X64 RyuJIT, x86-64-v3) |
| Libraries | Expression Builder 1.0.0-rc.2 (the branch), BenchmarkDotNet 0.15.8 (default job), Entity Framework Core 10.0.13 with SQLite in memory |

- **This is not the machine of `tools/ExpressionBuilder.Benchmarks/RESULTS.md`** (an i5-12600KF). Do not mix the two: building the
  126-field schema took 222 µs here and 95 µs there. Every comparison below is within this one session.
- **The machine was not quiet**: a game and a virtual machine were running throughout. BenchmarkDotNet's error bars measure its
  own process, not that. The EF experiment therefore prints the lowest and highest of its runs, and the ranges are wide. Only
  differences much larger than the range are claimed here; where a number is not affected by load (memory allocated) it is quoted
  in preference. A second run of the experiment agreed with the first on every ordering below. **Re-run on a quiet machine before
  relying on any ratio near 1.**
- The code is throwaway: `ReportSpike.cs` (the projection, ordering and paging, built the way this design would), `ReportBenchmarks.cs`
  (BenchmarkDotNet), `ReportExperiment.cs` (`-- report`, through EF Core) and `ReportModels.cs`, all in `tools/ExpressionBuilder.Benchmarks`.
  None of it is library code, and the numbers cover the *shape* of the work, not an implementation.

```powershell
cd tools/ExpressionBuilder.Benchmarks
dotnet run -c Release -- report                                  # the EF experiment (a few minutes)
dotnet run -c Release -- --filter "*NonGenericBuild*" "*ReportCompose*" "*ResolveColumns*" "*AuthorisationHook*" --buildTimeout 1500
```

### 1. A class chosen at run time

The same checked filter (`ICollection<IFilterItem>`) turned into an expression. "Typed" is `new Filter<Large> { Items = … }`;
"closed when registered" is a delegate made once; "reflection" finds the generic type and method on every request. "Whole post"
adds the schema and the check.

| Conditions | Typed | Closed when registered | Reflection each request | Whole post, typed | Whole post, reflection |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 3 | 13.1 µs (10.8 KB) | 13.4 µs (10.8 KB) | 15.2 µs (11.1 KB) | 281 µs (117 KB) | 282 µs (118 KB) |
| 20 | 85.4 µs (52.0 KB) | 83.4 µs (51.7 KB) | 86.1 µs (51.7 KB) | 456 µs (189 KB) | 463 µs (190 KB) |
| 100 | 496 µs (297 KB) | 496 µs (298 KB) | 489 µs (297 KB) | 1,282 µs (574 KB) | 1,305 µs (577 KB) |

Reflection is not measurably dearer. Choose by what the browser can influence, not by speed (R6).

### 2. Composing the query

Everything the library would do to a root's query for one request, without running it (over an empty list): the user's filter,
the order, the tie-break, the page, and the `object[]` projection.

| Columns | Sorts | Projection alone | Projection, null-guarded | The whole query |
| ---: | ---: | ---: | ---: | ---: |
| 5 | 1 | 2.4 µs (1.6 KB) | 2.9 µs (1.9 KB) | 33 µs (20.7 KB) |
| 5 | 3 | 2.4 µs (1.6 KB) | 2.8 µs (1.8 KB) | 43 µs (28.2 KB) |
| 20 | 1 | 8.7 µs (5.1 KB) | 11.1 µs (6.1 KB) | 40 µs (24.1 KB) |
| 20 | 3 | 8.8 µs (5.1 KB) | 10.3 µs (5.9 KB) | 52 µs (32.1 KB) |

- Building the projection is a few microseconds; the null guard adds 0.5 to 2.4 µs. Most of the rest of the whole query is
  probably the lookup of `Queryable` methods by name that `Expression.Call` does each time (not measured separately); an
  implementation would look them up once, but the figure to budget is this one.
- Beside a request through EF Core that takes at least 0.9 ms (below), composing is 2 to 6%.
- Resolving the columns and sort keys in the schema (the same lookup a filter's fields use): 0.9 µs for 5 paths, 3.3 µs for 20 and
  3.8 µs for 23, taken from the end of a 126-field class (the slowest place; the lookup is a linear scan).
- The per-user hook that decides whether a property is allowed, measured on its own (a dictionary lookup of the rule and a set
  lookup of the permission) for the 94 properties of the classes in the 126-field schema: **1.3 µs**, against 222 µs and 105 KB
  to build that schema (0.6%). Measured inside the schema builder once it was written, in [section 6](#6-the-schema-again-with-slice-a).

### 3. A request through EF Core

A page of 50 from 10,000 orders (35 columns, a related customer, an owned address), with a new `DbContext` for each request and
a filter whose values differ each time, ordered by `Placed` descending then `Id`, from an index that matches that order. Each shape
ends as a list of rows of cells. 300 requests; median of 9 runs; the shapes in a different order each run. Allocation is per request.

| Columns | How the rows are shaped | Per request | Lowest to highest of the runs | Allocated |
| ---: | --- | ---: | ---: | ---: |
| 1 | `object[]` (the floor: almost nothing to shape) | 900 µs | 622 to 1,898 µs | 86 KB |
| 6 | Whole entity, then read the columns | 2,793 µs | 2,445 to 6,664 µs | 247 KB |
| 6 | Anonymous type (compile time) | 1,816 µs | 915 to 3,927 µs | 107 KB |
| 6 | Registered result class (compile time) | 1,449 µs | 1,071 to 2,699 µs | 107 KB |
| 6 | **`object[]` built per request** | 1,551 µs | 885 to 3,144 µs | 104 KB |
| 6 | `object[]`, null-guarded | 2,363 µs | 979 to 13,194 µs | 105 KB |
| 6 | `object[]`, then a dictionary per row | 1,779 µs | 1,049 to 3,762 µs | 125 KB |
| 6 | Generated class, made once per set | 1,330 µs | 1,033 to 4,564 µs | 113 KB |
| 20 | Whole entity, then read the columns | 3,185 µs | 2,235 to 22,817 µs | 261 KB |
| 20 | **`object[]` built per request** | 2,486 µs | 1,389 to 5,197 µs | 139 KB |
| 20 | `object[]`, null-guarded | 2,381 µs | 1,464 to 5,812 µs | 142 KB |
| 20 | `object[]`, then a dictionary per row | 2,346 µs | 1,669 to 15,222 µs | 188 KB |
| 20 | Generated class, made once per set | 2,696 µs | 1,706 to 3,069 µs | 153 KB |

What this supports, and what it does not:

- **Supported:** the whole entity is the dearest shape in time (about twice) and in memory (2.4 times at six columns, 1.9 at twenty),
  and it fetches what was not asked for. The compile-time shapes and every run-time shape sit in the same band, and their
  memory is within 10% of each other (dictionaries +20%). Building the `object[]` projection on every request is not what a
  request costs.
- **Not supported:** any ordering inside that band. The anonymous type, the registered class and `object[]` swap places between
  runs, and the ranges overlap. Do not read "`object[]` is faster than the anonymous type".
- **The database is the cost when there is no index.** The same experiment with no index for the order (every request sorts the
  10,000 rows) took 7.0 ms for one column and 9 to 11 ms for six in every shape except the whole entity (14.6 ms); the shapes
  cannot be told apart at all. A report on a large table is only as fast as the app's indexes.
- SQLite compares `decimal` with a function that calls back into .NET, which made a first version of this experiment (a
  filter on a `decimal`) cost 15 ms a request whatever the shape. The filter in these runs is on a date and an integer. A
  real server will have its own habits; none was measured.

### 4. The first request for a new set of columns

40 random sets of six of the 35 columns, each run twice (two different filters). Each variant has its own EF query cache.

| How the rows are shaped | Making the projection | First request | Second request | New query-cache entries per set |
| --- | ---: | ---: | ---: | ---: |
| `object[]` built per request | 59 µs | 7.7 ms | 1.5 ms | 2.0 |
| Generated class, made once per set | 3,283 µs | 10.9 ms | 2.5 ms | 2.0 |

A new set of columns costs EF about **6 ms** to translate (7.7 less 1.5) and two entries in its query cache; an earlier run of
the same experiment on a busier machine gave about 9 ms. Running the same set again with other values is the cheap path. This is
the same for every shape and is the real price of choosing columns at run time; the cache is bounded, so the worst a user can do
is push other queries out, which the column and request limits (and, in the app, a rate limit) are for.

### 5. Does it translate? (EF Core 10, SQLite)

| Query | Result |
| --- | --- |
| `Select(x => new object[] { … })` for six columns after filter, order, skip and take | Translates |
| The same, null-guarded (`x.Customer == null ? null : x.Customer.Name`) | Translates; the SQL is identical to the unguarded query |
| `Select` into a class generated for the columns | Translates |
| `Select(x => new Dictionary<string, object?> { { "Reference", x.Reference }, … })` | Translates |
| `GroupBy(x => new object[] { x.Status })` then `Count()` | **Does not translate** (`InvalidOperationException`) |
| `GroupBy` a `ValueTuple` of two columns; a generated class; an anonymous type | Translate (two columns each; more were not tried) |
| Over a list in memory, `x.Customer.Name` with no customer | **`NullReferenceException`** unguarded; fine guarded |
| `Skip` / `Take` as constants, over 40 different pages (400 requests) | No new cache entries: EF parameterises them itself. As variables, the same |

The SQL for six columns, with a page of 50 at offset 100 (the values are parameters, only the chosen columns are read, and the join
is there because a chosen column reaches the customer):

```sql
SELECT "o0"."Reference", "o0"."Placed", "o0"."Total", "o0"."Status", "c"."Name", "o0"."ShipTo_City"
FROM (
    SELECT "o"."Id", "o"."CustomerId", "o"."Placed", "o"."Reference", "o"."Status", "o"."Total", "o"."ShipTo_City"
    FROM "Orders" AS "o"
    WHERE "o"."Placed" >= @Value AND ef_compare("o"."Total", @Value1) >= 0
    ORDER BY "o"."Placed" DESC, "o"."Id"
    LIMIT @Value3 OFFSET @Value2
) AS "o0"
INNER JOIN "Customers" AS "c" ON "o0"."CustomerId" = "c"."Id"
ORDER BY "o0"."Placed" DESC, "o0"."Id"
```

(That query was taken from the first version of the experiment, which filtered on `Total`, a `decimal`; see the note above.
The `SELECT` list, the parameters and the join are the same with the later filter.)

### 6. The schema again, with slice a

Measured 2026-12-07 for [#52](https://github.com/TopMarksDevelopment/Expression-Builder/issues/52), in a cloud container: Intel
Xeon @ 2.10 GHz, 4 vCPUs, Ubuntu 24.04, .NET SDK 10.0.404 (runtime 10.0.15), BenchmarkDotNet 0.15.8 default job. **Not a quiet
machine**: the load average was about 6 on 4 vCPUs when it started, and the error bars are wide (standard deviation about 10%).
It is a third machine, so its times are not comparable with the two above.

```powershell
cd tools/ExpressionBuilder.Benchmarks
dotnet run -c Release -- --filter "*SchemaBenchmarks.Build" "*AuthorisationHookBenchmarks*"
```

| What | Time | Allocated |
| --- | ---: | ---: |
| `FilterSchema.For`, the large class (96 fields in 8 classes, 29.3 KB of JSON) | 148 µs (± 15 µs) | 82.6 KB |
| `FilterSchema.For`, the small class (7 fields) | 22 µs (± 2 µs) | 17.6 KB |
| The large class with a per-user rule on every property (`SchemaAccess`) | 160 µs (± 16 µs) | 81.3 KB |
| The rule alone, for its 94 properties | 0.8 µs | 0 |

- **Allocation, which load does not change, fell** from 105 KB (before relationships were followed, `RESULTS.md`) to 82.6 KB:
  the schema no longer copies a related class's properties under dotted names. Time is not compared: the 95 µs was another
  machine.
- **The rule inside the builder** (`SchemaWithHook` against `SchemaWithoutHook`, same run) came to a ratio of 1.08 ± 0.14:
  **inconclusive** on this machine. The rule alone is 0.8 µs, about 0.5% of building the schema, so it is not where a request's
  time goes. Re-run on a quiet machine before quoting a ratio.

### 7. Not measured

The CSV writer and the results table (they are not written, and are bounded by the row caps, not by a request); deep offsets and
`COUNT` over a large table (they depend on the database); a real database server (SQL Server, PostgreSQL), including how it caches
plans; the stored-report store; the browser side (columns and sort UI); a quiet machine. The cost limits in this document are
proposals, not results.

## Decisions

Made on review, 2026-10-16:

| # | Decision | Made | Consequence |
| --- | --- | --- | --- |
| **D1** | Where the code lives | **Stay in `ExpressionBuilder.Web`**, under `Reports/`. `<report-builder>` is a second tag helper in the same Razor class library and renders the filter builder view component for the filter ([The interface](#the-interface)) | The schema and compiler are in `Web` (a `Reports` package would depend on a package full of Razor); splitting them out is a refactor of its own. Someone who wants reports without MVC still references the MVC package. Revisit when a second consumer needs the core without the UI |
| **D2** | When it ships | **`1.0.0-rc.3`.** `rc.2` is published (2026-12-05); `rc.3` is slices a to d; then a soak, then `1.0.0` ([what ships when](#delivery-in-slices)) | Reports are in the 1.0 line and are tested by the owner's application and workforce during the candidates. `1.0.0` freezes whatever is public in `rc.3`, so the public surface of slices a to d is kept small |
| **D3** | A shared report that uses a column the runner may not see | **Refuse** | Simplest and never changes what a report means; authors of global reports use common columns. The same rule for computed columns and measures |
| **D4** | Reordering columns | **Buttons.** Drag and drop is in the backlog (`ai/instructions/next-steps.md`, "Parked") | Keyboard, touch and screen readers work from day one; drag can be added on top, with the buttons kept |

Also decided on review (2026-10-16), raised by the questions about output ([Outputs beyond columns](#outputs-beyond-columns)):

| # | Decision | Made | Consequence |
| --- | --- | --- | --- |
| **D5** | What comes after `rc.3`, and in what order | **As recommended:** e1 totals, f saved reports, e2 per-row measures, e3 grouping, g computed columns, h charts | Totals and measures keep the simple row shape and are the cheapest things a table reader asks for; grouping and charts are the big changes and benefit from the soak. If reports must be saved before totals are wanted, swap e1 and f |
| **D6** | How charts are drawn | **Data mainly:** the library supplies the data (JSON and an event) and the accessible table, and the application draws. **Consider a tiny built-in SVG renderer when slice h is picked up**, not before | No charting dependency, no CSP surprises, and nothing to keep up with. When h starts, weigh the small renderer then (bar and line, CSS custom properties, strict CSP, the table kept as the accessible alternative) against what the application already uses |
| **D7** | Columns and sort keys behind relationships | **One path picker for filter, columns and sort** ([Relationships and paths](#relationships-and-paths-from-rc2)): a column is a value reached through relationships, never a collection or a relationship itself | One lookup and one control to test and to make accessible, and nothing new for the server to trust. Decided with the `rc.2` change to relationships, 2026-11-03 |
| **D8** | How the filter builder renders a built schema | **An `internal` method, no new public API** ([The interface](#the-interface)): `FilterBuilderViewComponent.ViewModel` builds the view's model from a `FilterSchema`; the report builder renders the view with it, and `Invoke` hands off to it. Decided 2026-12-07, when #51 was picked up | The design first said "an overload of the view component", which ASP.NET Core does not allow: a view component may have only one public `Invoke`, and an `internal` view component is never discovered. Widening `Invoke` would change a published signature, and a second public view component would be API that `1.0.0` freezes for a caller in the same assembly (D1, D2). If an application needs to render a built schema itself, a public view component for it can be added later without breaking anything. A test renders the same class both ways and compares the HTML |

## Documents that change

**`SECURITY.md`** (with slice a, and again with c, d and f):

- *Trust boundaries* gains rows: *what the report builder posts* (**no**: root key, paths and text only, checked against a schema
  built for the user); *a stored report* (**no**: checked again, for whoever runs it); *a root key* (looked up in an allow-list
  the app registered, never a type name).
- A new section, *What the report builder enforces*: roots by key; one per-user schema for filter, columns and sort; unknown
  members refused; the scope applied before the filter and the count; the limits; one message for hidden, missing and not allowed;
  CSV cells neutralised; no result caching.
- *What it can't decide for you* gains: **the scope** (`Source`: tenant, soft delete, row rules, `AsNoTracking`); **related rows**
  (global query filters on entities reached through a navigation); **which properties are restricted** (`Restrict`,
  `Exclude`, `[FilterBuilderIgnore]`); a **read-only database login** for reports; the **time limit** (token and
  `CommandTimeout`); **rate limits** on running and exporting; indexes for the tables people will filter; who may **publish a
  global report**; and **auditing** (the log entry the library writes is the start of it).
- *Reporting a vulnerability* and *Supported versions* are unchanged.

**Others:** `docs/report-builder.md` (the guide, written with each slice, linked from `AGENTS.md`'s docs index);
`docs/architecture/overview.md` (a "Reports" section when slice a lands, linking here rather than repeating it);
`docs/web-filter-builder.md` (a pointer, and the note that the standalone builder is version 1); `docs/standards/testing.md` (the
new test projects or folders and the benchmark classes); `ChangeLog.md` (Added, per slice, under Web); `README.md` (a short
"Reports" paragraph when slice d ships); `tools/ExpressionBuilder.Benchmarks/README.md` (the new classes and `-- report`).
