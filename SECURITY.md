# Security policy

## Reporting a vulnerability

Please **do not open a public issue** for a security problem. Use GitHub's private reporting:
[Report a vulnerability](https://github.com/TopMarksDevelopment/Expression-Builder/security/advisories/new). Include what you
found, how to reproduce it, and the package and version. You will get a reply as soon as it can be looked at, and a fix and
disclosure will be agreed with you.

## Supported versions

The latest release (including release candidates, until the stable release) is supported. Fixes are not back-ported.

## How the packages are built and published

- A release is published from a GitHub release by `.github/workflows/push.yml`. The job that restores, builds, tests and
  packs holds no secret and can ask for no token; it refuses a tag that is not the version in `Directory.Build.props`, a
  pre-release flag that does not match it, or a commit that is not on `main`.
- No nuget.org key is stored, in the repository or in GitHub. A second job, which runs only after a maintainer approves
  the `nuget` environment, trades GitHub's OIDC token for a nuget.org key that lasts an hour (Trusted Publishing) and
  pushes the files the first job packed, after checking each is one of these packages at that version.
- Workflows use every action by its commit, have read-only tokens by default and install the web client's tools with
  no install scripts. Every commit is scanned for secrets with gitleaks, and the publish workflow scans the tree before
  it builds. See [CONTRIBUTING.md](CONTRIBUTING.md#workflows-and-dependencies).

## Trust boundaries

The library turns descriptions of a filter into expressions that run against your data, so what it is willing to _read_ matters.

| Input                                                       | Trusted?                | Notes                                                                                                                                  |
| ----------------------------------------------------------- | ----------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| Filters you build in code                                   | Yes                     |                                                                                                                                        |
| A filter's own JSON or protobuf (`JsonSerializer`, `DeserializeFrom`) | **Only from storage you trust** | The JSON names a CLR type for each value (`propertyType`) and an operation or manipulator by name. Don't deserialise it from a request. |
| What the web filter builder posts (`FilterBuilderModel.Json`) | **No**                 | Plain text only. Properties, operations and values are validated against the schema before anything is built; see below.               |
| What the report builder posts (`ReportBuilderModel.Json`)   | **No**                  | A root key, property paths and text only, checked against a schema built for the user who posted it; see below.                         |
| A report root key                                           | Looked up, never resolved | Found among the roots the app registered and this user may use; never a type name.                                                     |
| Operation and manipulator names                             | Looked up, never created | `OperationRegistry`/`ManipulatorRegistry` only return types that implement the interface. A _method_ manipulator (`x => x.Name.Trim()`) is stored as a CLR type and method name and run on the value; static methods are refused when a filter is read, but that is a second reason to treat the library's own JSON as trusted-only. |

### Operations and manipulators of your own

The web filter builder offers an operation or manipulator of yours only if your app has described it (`OperationCatalog`,
`ManipulatorCatalog`, or the options of one builder), and a browser can only choose it by name. Installing a package that
contains one is not enough, and a name that was not described is refused, so a post cannot reach any other type or method.
Custom ones are listed apart from the built-in ones and cannot take a built-in name. Once described, though, your code
runs on what the user typed: check it in `IEntityManipulator.Validate` / your operation's `Validate`, throw an
`ArgumentException` with a message fit for the user, and remember that text can be up to `MaxValueLength` characters.

### What the web filter builder enforces

A property path is only ever looked up in the schema (never used to reach into the class), one name at a time through the
relationships the schema offers, and never through a collection; an operation must suit the property;
values are parsed as the property's type (enum values must be a member name); adjustments are chosen from a fixed list and apply
to text only; and the sizes of a filter (conditions, values, value length, group depth, path length, adjustments, payload) are limited
(`FilterBuilderOptions`). Posted text is never rendered as markup, and the form is protected by ASP.NET Core's anti-forgery token
in the usual way.

### What the report builder enforces

A root is chosen by its key among the roots the app registered (`AddReportBuilder`) and this user may use (`Authorise`, and
any `Restrict<T>` on its class). The root's schema is built for the user on every request, leaving out what `Restrict<T>` says
they may not see, wherever that class is reached; the report's filter, its columns and its sort keys are checked against that
schema and nothing else, so a hidden property can't be filtered on, shown or sorted by. A column or sort key must be a value (not
a relationship or a collection, nor a path through one), and anything else gets the message a missing property gets. A member
of the posted report that is not understood, at any level, a member given twice and a `$type` refuse it. The root's source is
applied first and the user's filter as a `Where` of its own, so a filter can only narrow it. A root the user may not use and
one that does not exist get the same refusal, as do a hidden property and a missing one. The filter's limits apply (a report
allows 30 conditions), as do limits on columns (25) and sort keys (3), checked before any is looked up, and the library caches
no schema, plan or result.

Running a report reads only the columns chosen (a hidden property is not in the `SELECT`), with the root's scope first for the
page, the count and the download alike. A page is limited in size (50) and in how far it can be (10,000 rows before it); a
download in rows (50,000, counted and refused before anything is sent, never cut short) and in time, and its text cells are
kept from being read as formulas by a spreadsheet (a cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return
starts with `'`). Its file name is the root's key and the date, never the user's text, and it is sent as an attachment with
`nosniff`. Cells and headings on the page are encoded. A refusal is logged with what was refused and why (the user is told
only that it is not available), and every page and download is logged with the root, the user, a hash of the report, the rows
and the time taken; no log entry holds a value of a filter.

### What it can't decide for you

Which properties are safe to search. Being able to filter on a value reveals it ("Cost over 10", "Token starts with a"), even if it
is never displayed. Mark such properties `[FilterBuilderIgnore]` (or `options.Exclude<T>(…)`), and apply your own authorisation to
the data being filtered (`db.Orders.Where(mine).Where(filter)`) — a filter narrows a query, it must never be what widens it.

For the report builder, the same holds for each root, and more is the app's job: **the scope** (`Source`: tenant, soft delete,
the rows a user may see, `AsNoTracking`); **related rows** (an order's customer is not scoped by the orders' source, so use the
`DbContext`'s global query filters on entities reached through a relationship); **which properties and classes to restrict**
(`Restrict<T>`, `[FilterBuilderIgnore]`, `Exclude<T>`); and, ideally, a **read-only database login** for reports. So are
the **time limits** (pass the token of `ReportQuery.LinkToken` to the query, and set the database's command timeout: the token
is honoured only as far as the provider checks it), **rate limits** on running and downloading reports, **indexes** for what
people filter and sort on, and **auditing**: the log entries the library writes are its start, and where they are kept, and for
how long, is the app's decision. If the app caches results, it must key them by user and scope.

A filter can also be expensive. The limits above bound the size of one, but a database should still have a command timeout and the
page should be rate limited like any other search.
