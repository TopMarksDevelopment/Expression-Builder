# Next session: build the report builder (slice a) for `rc.3`

Paste the prompt below to start. Sections 1 to 5 of [next-steps.md](next-steps.md) are done (its "Progress" section has the history;
section 5 is the design, [report-builder.md](../../docs/architecture/report-builder.md), reviewed and decided on 2026-10-16). This file
says where to start, what you need to do yourself, and what to watch for.

## Where things stand

- **`1.0.0-rc.2` is published** (2026-12-05): tag `v1.0.0-rc.2`, a pre-release on GitHub, 29 packages on nuget.org. `main` has
  moved on only with dependency updates since (PR #44, in `ChangeLog.md` "Unreleased"). `Directory.Build.props` still says
  `1.0.0-rc.2`: the first slice that changes the library bumps it to `rc.3`, in its own commit.
- **The report builder design, its benchmarks and this plan are on `main`** (they came from `feat/report-builder-rc3`). Each slice
  is a short branch from `main` (`feat/report-builder-roots` and so on), merged when it is green and reviewed. CI runs only for
  `main` and pull requests to it, so work on a long-lived branch is never checked.
- **rc.2 changed how related objects work, and the report builder is built on it:** a relationship is a field that leads to the schema
  of its class, a path is resolved one name at a time (`FilterSchema.FindField`, limited by `MaxNavigationDepth`, default 5), the
  field picker is a path above a list (properties, collections, relationships), and a group on a collection matches `Any` or `All`
  (`IFilterGroup.Match`). See "Relationships and paths" in the design and decision D7.
- `net10.0` only, SDK 10.0.402+ (`global.json`). Publishing is by nuget.org Trusted Publishing behind the `nuget` environment's
  approval (`docs/standards/git.md`, "Releases"); no key is stored anywhere.
- On 2026-12-05, with the design merged in: `dotnet test ExpressionBuilder.sln` passed (30 projects, 1495 tests: Core 284,
  Web 596), and `dotnet csharpier check .` was clean. On `main` all of CI was green, `browsers` included (Chromium, Firefox
  and WebKit).
- **The decisions on the report builder (2026-10-16):** D1 stays in `ExpressionBuilder.Web` (a second tag helper that renders the filter
  builder); **D2 ships as `1.0.0-rc.3` = slices a to d** (so the public surface of those slices becomes part of 1.0.0: keep it small);
  D3 refuse a shared report that uses a column the runner cannot see; D4 buttons to reorder columns (drag and drop is parked); D5 the order after
  `rc.3` is totals, saved reports, measures, grouping, computed columns, charts; D6 charts are data mainly, and a tiny built-in SVG
  renderer is to be considered when slice h is picked up; D7 one path picker for filter, columns and sort.

## What you need to do yourself

1. **A human screen-reader pass** (NVDA or JAWS on Windows, VoiceOver on macOS and iOS) and keyboard use on a phone. The browser tests
   check names, roles, focus and axe, which is a proxy. Best done before the report builder adds a second set of controls.
2. **The announcement** ([announcement-draft.md](announcement-draft.md)) was written for `rc.2`, which is out. Post it (after checking
   the README "Performance" numbers on your own machine: they are from one machine on 2026-10-15; `cd tools/ExpressionBuilder.Benchmarks;
   dotnet run -c Release -- ef` takes a few minutes, the whole suite (`-- --filter "*"`) about 25) or delete it.
3. **Re-run the report measurements on a quiet machine** (`-- report`, and the `Report*` / `NonGenericBuild*` benchmarks) if you rely on
   any ratio near 1; the design says which ones. They were taken with a game and a virtual machine running.
4. **Delete the branches of closed pull requests:** `chore/dependency-updates` and the four `dependabot/...` branches.
5. **Decided earlier, nothing left to do:** the filter schema is not cached (recorded in `RESULTS.md`, "Not cached"); the
   `FilterBuilderOptions` map of class names is parked (decide it together with the report builder's `AddRoot` / `Restrict<T>` if it
   comes back).

## The prompt

```text
Read AGENTS.md and ai/instructions/engineering-principles.md first (standing instruction: call out anything in my requests that
conflicts with them, and give a real recommendation when I ask for an opinion). Then read ai/instructions/next-session.md,
ai/instructions/next-steps.md ("Progress" and "Parked"), docs/architecture/report-builder.md (the whole of it: it is the spec),
docs/architecture/overview.md, docs/web-filter-builder.md, docs/standards/testing.md, SECURITY.md and
tools/ExpressionBuilder.Benchmarks/RESULTS.md.

State: 1.0.0-rc.2 is published; the report builder design is reviewed and D1-D7 are decided (see "Decisions" in the design);
rc.3 will be slices a to d. Work in short branches from main, one pull request each: first the two "before the first slice"
changes in the design (split FilterCompiler.Compile(string) into reading and Compile(FilterNode); a FilterBuilder view component
overload that takes a built FilterSchema), each behaviour-neutral, then slice a ONLY: several roots, the user's schema, the
non-generic build, with the tests listed for slice a in the design. Bump VersionSuffix to rc.3 in its own commit in the first
pull request that changes the library. Keep the new public surface as small as you can (internal until it is needed), because
1.0.0 will freeze whatever rc.3 makes public; list every public addition for me. Do not start slice b.

Say what you will do and what "done" means before you start. Tests with every behaviour change (the security rows of the design are
tests, not intentions); keep mechanical changes in their own commits; keep the solution warning-free; run the AGENTS.md checks before
handing back. Commit in logical slices only when I have asked you to, and push only when I say so. Finish with: what changed, what you
verified and how, what you could not verify, and what you suggest next.
```

## Open items worth raising (small; none block the next session)

- **A hook for an "empty" class.** A design that floats its labels with a class toggled by script has no hook; `placeholder=" "` with
  `:placeholder-shown` works without one.
- **xunit v3** (section 6) and the custom-operation limits: an operation can only use the existing value shapes and property kinds.
- **Still rough in the library** (section 6 and `docs/architecture/overview.md`): `Filter<T>.CloseGroup` swallows exceptions;
  `IsNotNullable` uses `NullableAttribute` on the type; no-value operations use `object`/`dynamic` as the generic type on some receivers;
  library-format JSON still calls `Type.GetType` on a name in the document, so it stays "trusted storage only".
- **Not done on purpose in section 4:** a schema cache; making the registry's 2 µs miss cheaper; speeding up the parameterising pass
  (0.7 / 5 / 30 µs); the JSON reader, which parses each item twice (about 3 µs per condition). All are small beside what a request does.
- **The public surface of `rc.3` becomes 1.0.0's promise.** The design's illustrative names (`ReportQuery`, `ReportRun`, the root
  builder) are the ones to review hardest during the soak.

## Gotchas that cost time before

- **Dependency limits** are in `.github/dependabot.yml`: `Microsoft.CodeAnalysis.*` must not be newer than the compiler of the SDK in
  `global.json` (a generator built against a newer Roslyn fails with CS9057), so raise both together; EF Core, `Microsoft.AspNetCore.*`
  and MetadataLoadContext stay on the 10.x line while the target is `net10.0`.
- **CSharpier is pinned** (`.config/dotnet-tools.json`, 1.4.2). A bump reformats files: do it in its own commit.
- **Branch protection requires one check, "all checks passed".** A docs-only pull request skips the code jobs and still passes it.
- Line endings can differ between files in the working tree (`core.autocrlf=true`; the docs and `.cs` files checked on 2026-10-16
  were LF), so check before a multi-line `sed`/`perl` pattern, or use the editor tool. Large bash heredocs full of quotes can fail to
  parse and write nothing. `python` here is `/c/Python314/python`; `python3` is the Store shortcut and does not run.
- `tests/ExpressionBuilder.Web.E2E` is not in the solution on purpose. Run it with `dotnet test tests/ExpressionBuilder.Web.E2E`
  (`EB_E2E_BROWSERS=chromium` for speed).
- In a file that has `using Microsoft.Playwright;` after a file-scoped namespace, `Program` means Playwright's: write `global::Program`.
- A filter's expression holds `ValueHolder<T>` reads. Code (or a test) that looks for `ConstantExpression`s should call `InlineValues()`
  first. Filters used on lists (`list.Where(filter)`, `ToFilterable()`) are compiled from constants and never see the holders.
- **Benchmarks:** BenchmarkDotNet builds the project again from the files on disk for every run, so do not switch branches, stash or
  build while one is running, and do not run anything else heavy at the same time: the numbers are for the whole machine. To compare a
  change, stash it, run the benchmark, restore it, and run again, in the same session.
- BenchmarkDotNet's `--filter` takes several patterns, but the registry class names overlap (`*RegistryBenchmarks*` also matches the
  cold one); name the method too.
- The EF experiment needs a warm-up of a few queries of a different value, or the first timed query carries about 47 ms of start-up.
- A saved filter's `propertyType` for an application type is `Namespace.Type, AssemblyName` (no version). Older saves of such types could
  never be read, so there is nothing to migrate.
- A background `dotnet test` can leave a `testhost` holding files for a while; the next build then retries copies and warns (MSB3026).
  Wait for it to exit before building again.
