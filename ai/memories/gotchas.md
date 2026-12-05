# Gotchas

Things that cost a session time before, so they don't again. Keep each one current: correct or delete it when it stops being
true, rather than adding a note beside it.

- **Dependency limits** are in `.github/dependabot.yml`: `Microsoft.CodeAnalysis.*` must not be newer than the compiler of the SDK in
  `global.json` (a generator built against a newer Roslyn fails with CS9057), so raise both together; EF Core, `Microsoft.AspNetCore.*`
  and MetadataLoadContext stay on the 10.x line while the target is `net10.0`.
- **CSharpier is pinned** (`.config/dotnet-tools.json`, 1.4.2). A bump reformats files: do it in its own commit.
- **Branch protection requires one check, "all checks passed".** A docs-only pull request skips the code jobs and still passes it.
- **Read the whole output of `dotnet csharpier check .`.** The files that fail are listed before the closing "Checked N files"
  line, so `| tail -2` hides them and looks clean. Check the exit code instead.
- Line endings can differ between files in the working tree (`core.autocrlf=true`; the docs and `.cs` files checked on 2026-10-16
  were LF), so check before a multi-line `sed`/`perl` pattern, or use the editor tool. Large bash heredocs full of quotes can fail to
  parse and write nothing. On the owner's Windows PC, `python` is `/c/Python314/python`; `python3` is the Store shortcut and does not run.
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
