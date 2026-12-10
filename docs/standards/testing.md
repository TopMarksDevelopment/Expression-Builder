# Testing

## Stack

xUnit for .NET (with Coverlet for coverage), SQLite in-memory through EF Core for tests that must behave like a database, and
Node's built-in test runner with jsdom for the web client. Use the cheapest layer that proves the behaviour.

## Layout

`tests/` mirrors `src/`:

| Project                                             | What it proves                                                                                  |
| --------------------------------------------------- | ----------------------------------------------------------------------------------------------- |
| `ExpressionBuilder.Core.Tests`                      | `Filter<T>`, expressions, serialisation, registry, EF Core behaviour                            |
| `Operations/<Name>/…Tests`                          | One operation in isolation: its expression, its results, its validation                         |
| `ExpressionBuilder.Tests`                           | The main package: every operation is exposed, registered and found by name                      |
| `ExpressionBuilder.Tests.Probe`                     | A console app those tests run in a **separate process** (see below)                             |
| `ExpressionBuilder.Generators.Tests`                | The source generator, run in-process against sample code                                        |
| `ExpressionBuilder.Web.Tests`                       | The web builder: schema, compiler, round trip, and the sample app over HTTP; `Reports/` for the report builder |
| `ExpressionBuilder.Web.E2E`                         | Real browsers (Chromium, Firefox, WebKit): clicking, posting, axe, keyboard, published apps; `ReportBuilderTests`, `ReportColumnsTests` and `ReportRunTests` for the report builder |
| `ExpressionBuilder.TestBase`                        | Shared models (`Product`, `Category`…), seed data and the `TestBuilder` record                  |
| `src/ExpressionBuilder.Web/client/test`             | The scripts: pure model tests and DOM tests against the real Razor views (`report.test.ts` and `report-columns.test.ts` for the report builder's) |

## The operation test pattern

Each operation project has the same four files. A row in `AllTests` is a `TestBuilder<T>`: the expected expression plus the same
filter built through the factory, filterable, queryable and fluent APIs. `ExpressionMatchTests` compares the expression _text_;
`ResultMatchTests` runs it over the seed data and compares the _results_. Both are needed: the text catches a changed expression
shape, the results catch a wrong one. See [adding-an-operation.md](../adding-an-operation.md).

## What to prioritise

Prioritise behaviour that turns untrusted input into an expression, behaviour that depends on property types (nullable value
types, collections, navigation chains), and behaviour that depends on what is loaded at run time. Every bug fix gets a regression
test, and **it must fail without the fix** — revert the fix once to confirm.

Examples of that in this repo:

- `LoadingSavedFiltersTests` fails (a `TypeLoadException` in the probe) if the registry only looks at loaded assemblies.
- `NonGenericFilterableTests` drives the non-generic `IFilterable`/`IQueryFilterable` members that used to call themselves
  until the stack overflowed.
- `FilterBuilderModelTests.OfferedOperationsWork` is a matrix: every operation × every property kind it is offered for, built and
  run both as a delegate and as an expression tree. When it fails, either the operation or the catalog is wrong.

## Browser tests

`tests/ExpressionBuilder.Web.E2E` drives the real thing with Playwright in Chromium, Firefox and WebKit. It is **not** in
`ExpressionBuilder.sln`: it downloads the browsers and is slower, so `dotnet test ExpressionBuilder.sln` stays quick. CI runs it as
its own job (`browsers`). It has four parts:

- `FilterBuilderTests`: build a filter by clicking (every kind of box, collections, the app's own operation and adjustment), post
  it and compare the products shown with what LINQ says they should be.
- `AccessibilityTests`: axe over the builder in each state it can be left in, in light and dark. `KeyboardTests`: the whole flow
  with the keyboard alone, focus after every kind of removal, the names and roles a screen reader would read. This is a
  proxy for a screen reader, not a replacement: before a release, try NVDA/JAWS (Windows) and VoiceOver (macOS, iOS) by hand.
- `PublishedAppTests`: the packages are packed into a local feed and installed into a new MVC app (`MapStaticAssets`) and a new
  Razor Pages app (`UseStaticFiles`), which are published and run in **Production** under a Content-Security-Policy that allows
  nothing inline. The apps are the source under `Consumers/`; they are copied out and built by the test, so nothing is left in the
  repository.

```powershell
dotnet test tests/ExpressionBuilder.Web.E2E              # all three browsers (installs them the first time)
$env:EB_E2E_BROWSERS = "chromium"; dotnet test tests/ExpressionBuilder.Web.E2E   # just one, for speed
```

The Entity Framework Core side is in `ExpressionBuilder.Web.Tests/EfCoreTests.cs`: every operation the builder offers is run
against SQLite in memory and compared with the same filter run over the same objects, and the shapes people use (a collection, a
collection inside a collection, a collection of plain values, text adjustments, nullable and date comparisons) assert on the SQL, and that values are parameters
and share one entry in EF's query cache.

## Process-isolated tests

A test that depends on _which assemblies are loaded_ cannot share a process with other tests. Put the code under test in
`ExpressionBuilder.Tests.Probe`, run it with `dotnet <probe>.dll` from the test, and assert on its output and exit code. Name such
projects `*.Probe`; `tests/Directory.Build.props` then leaves out the test packages.

## Test data

Keep shared models in `ExpressionBuilder.TestBase`. Tests that need a particular shape define a small model beside them
(`ExpressionBuilder.Web.Tests/Models/Person.cs` has one of every property kind). Never use a developer's real data, connection
string or credentials.

When two layers must agree (the server's schema and the script), share a **fixture** and check it in one place:
`client/test/fixtures/person-schema.json` is read by the script's tests, and `SchemaContractTests` fails if it is not exactly what
the server produces. To update it, run the .NET tests once with `UPDATE_FIXTURES=1`, check the script's tests, commit.

The contract also runs the other way: `client/test/contract.test.ts` fills in the real interface like a user and writes the document
it posts to `client/test/fixtures/posted/*.json`; `PostedFixtureTests` builds each one on the server and checks it finds the right
people. The report builder's (`report-*.json`) are built by `ReportFixtureTests`, which also checks their columns and sort.
Regenerate those with `UPDATE_FIXTURES=1 npm test` in the client folder.

A report's CSV download is compared byte for byte with `ExpressionBuilder.Web.Tests/Reports/Golden/lines.csv` (`*.csv` is
`-text` in `.gitattributes`, so git never changes its line endings). If a change to the file is meant, read the difference and
replace the file with what the test produced.

## Performance checks

`tools/ExpressionBuilder.Benchmarks` holds BenchmarkDotNet benchmarks (and an Entity Framework Core experiment) for the library. It is in the
solution so it always builds, but it is not a test project and CI does not run it: numbers from a shared CI machine would mean little.
Before adding a cache or changing a hot path, measure it there first, and keep the benchmark that shows the change helped. How to run
it, and what each class measures, is in its [README](../../tools/ExpressionBuilder.Benchmarks/README.md).

## Public API check

Every package declares its public API, one symbol per line, in two files beside its project, read by
[Microsoft.CodeAnalysis.PublicApiAnalyzers](https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/PublicApiAnalyzers/PublicApiAnalyzers.Help.md)
(set up once for every package in `src/Directory.Build.props`):

- `PublicAPI.Shipped.txt`: what the last release published.
- `PublicAPI.Unshipped.txt`: what has changed since. A line is an addition; `*REMOVED*` before a line removes a shipped one.

A public type or member that the files do not list is warning **RS0016**; one they list that is gone or no longer public is
**RS0017**. Warnings are errors in CI, so an unreviewed change fails the build. The generated fluent methods are checked like
any other code, so a template change shows every method it adds or removes. The reviewer reads the `PublicAPI.*.txt` diff of a
pull request; that diff is the API change.

To accept a change, once you mean it:

- **An addition:** the IDE's "Add to public API" fix on the warning, or from the command line (repeat for each project that warns):
  ```powershell
  dotnet format analyzers src/ExpressionBuilder.Web --diagnostics RS0016 --severity warn
  ```
  Neither reaches the generated fluent methods. For those, copy the text between the quotes of each `Symbol '…'` warning into
  that project's `PublicAPI.Unshipped.txt`; the warning's text is the line the file needs.
- **A removal or a changed signature:** an `Unshipped` line that is gone, delete it; a `Shipped` line that is gone, leave it
  and add it to `PublicAPI.Unshipped.txt` with `*REMOVED*` in front. Removing or changing a shipped line is a breaking change.

Additions go in the changelog too. At a release, the entries move from `Unshipped` to `Shipped`
([release skill](../../ai/skills/release.md)).

`tools/ExpressionBuilder.ApiSnapshot` prints the surface of built assemblies (`dotnet run --project
tools/ExpressionBuilder.ApiSnapshot -- tests/ExpressionBuilder.Web.Tests/bin/Debug/net10.0`), which can still help compare two
builds, but the analyzer is the check.

## Running tests

```powershell
dotnet test ExpressionBuilder.sln                        # everything on .NET
dotnet test tests/ExpressionBuilder.Web.Tests            # one project
dotnet test tests/ExpressionBuilder.Web.E2E              # the browser tests (not in the solution; see above)

cd src/ExpressionBuilder.Web/client
npm ci --ignore-scripts
npm test                                                 # script tests
npm run check                                            # type-check + bundle + tests
```

### What CI runs

`build-and-test.yml` runs on every pull request and every push to `main`, so its checks can be required by branch
protection:

- **Secrets and changes runs first, every time.** It runs [gitleaks](https://github.com/gitleaks/gitleaks) over every
  commit the push or pull request adds, so a secret added and then removed is still caught (with no base to start
  from, a new branch or a dispatch, the whole history). gitleaks is a binary pinned by version and SHA-256 in
  `.github/scripts/install-gitleaks.sh`, because its action needs a licence key for an organisation; every default rule
  is on and `.gitleaks.toml` says what is allowed and why. It also decides whether anything but documentation changed:
  `docs/`, `ai/`, the issue templates and the Markdown files at the root other than `README.md` (which every package
  packs).
- **The rest runs only when something else changed,** and is skipped otherwise, which branch protection counts as
  passing: the .NET build, tests and pack on Linux, Windows and macOS; the CSharpier check; the browser tests; and the
  client checks, including that the committed bundle is current.
- **All checks passed runs last.** It is the one check branch protection requires, and fails unless the secret scan
  passed and every other job passed or was skipped.
- **A macOS job that never got a runner is re-run by itself.** Hosted macOS runners are often busy, and the job is then
  cancelled ("not acquired by Runner") with nothing wrong in the code. `rerun-macos.yml` re-runs the failed jobs of such a
  run after five minutes, up to three times, and only when that is the run's sole failure; it leaves a real failure, and
  a run a newer push replaced, alone. It runs from `main`, so a change to it can't be tried in its own pull request.
- **Every job has `timeout-minutes`**, so a hung job cannot run for six hours, and a newer push to the same branch
  cancels the run before it.
- **No dependency runs code at install time:** the client installs with `npm ci --ignore-scripts`.

The publish workflow (`push.yml`) scans the tree it packs for secrets before it builds; see
[git.md](git.md#releases).

## Coverage

Coverage is a diagnostic, not the target. CI collects it (Coverlet) and uploads the report; use it to find branches nobody has
exercised, then decide whether they matter. Don't add tests that only execute lines.
