# Contributing

Thank you for helping. This page gets you from a clone to a pull request. The conventions behind it are in
[AGENTS.md](AGENTS.md) and [docs/standards/](docs/standards/); how the packages fit together is in
[docs/architecture/overview.md](docs/architecture/overview.md).

## Set up

You need the **.NET 10 SDK, 10.0.402 or later** (`global.json`; the source generator references Roslyn 5.9, so an older
SDK fails with CS9057) and, only if you change the web filter builder's
script, **Node 24.15 or later** (jsdom, used by the client tests, requires it).

```powershell
git clone https://github.com/TopMarksDevelopment/Expression-Builder.git
cd Expression-Builder
dotnet tool restore        # CSharpier, at the version the code was formatted with
dotnet build ExpressionBuilder.sln
dotnet test ExpressionBuilder.sln
```

The first build also builds the source generator and the test probe app; it takes a minute. Open `ExpressionBuilder.sln` in your
editor of choice (the repo includes VS Code tasks).

## Where to make a change

| I want to…                              | Look at                                                                                     |
| --------------------------------------- | ------------------------------------------------------------------------------------------- |
| fix a bug in how a filter is built      | `src/ExpressionBuilder.Core`, or the operation in `src/Operations/<Name>`                   |
| add an operation                        | [docs/adding-an-operation.md](docs/adding-an-operation.md)                                  |
| change the fluent methods of operations | the templates in `src/ExpressionBuilder.Generators/Templates`                               |
| work on the web filter builder          | [docs/web-filter-builder.md](docs/web-filter-builder.md#working-on-the-filter-builder-itself) |
| try the web filter builder              | `dotnet run --project samples/ExpressionBuilder.Web.Sample`, then open http://localhost:5099 |

## Before you open a pull request

1. Branch as `type/scope-description` (`fix/`, `feat/`, `refactor/`, `chore/`, `test/`, `docs/`, `perf/`) and write
   [Conventional Commit](https://www.conventionalcommits.org/) messages. See [docs/standards/git.md](docs/standards/git.md).
2. Add tests with the change. A bug fix needs a regression test that fails without the fix.
3. Run what CI runs:
   ```powershell
   dotnet build ExpressionBuilder.sln -c Release       # no warnings: they are errors in CI
   dotnet test ExpressionBuilder.sln -c Release --no-build
   dotnet csharpier check .
   ```
   and, if you changed `src/ExpressionBuilder.Web/client`: `npm ci --ignore-scripts && npm run check`, then commit the
   rebuilt `wwwroot/js/filter-builder.js`.
4. Update the docs and [ChangeLog.md](ChangeLog.md) (under `Unreleased`) in the same pull request.
5. Fill in the pull request template.

## Workflows and dependencies

- Workflows use an action by its commit, with the version in a comment (`uses: owner/action@<40 hex digits> # v1.2.3`);
  a tag can be moved. Dependabot updates the commit and the comment together.
- Every workflow has read-only token permissions by default and checkouts that do not keep the token. Every job has a
  `timeout-minutes`.
- The web client installs with `npm ci --ignore-scripts`, so no package runs code at install time. Run it the same way
  locally for the same guarantee.
- Secrets are scanned with gitleaks on every pull request and push to `main`, and by the publish workflow before it
  builds ([What CI runs](docs/standards/testing.md#what-ci-runs)). To scan before you push:
  `gitleaks git --config .gitleaks.toml --redact --log-opts=origin/main..HEAD`.
- No nuget.org key is stored anywhere. One job of `push.yml`, behind the `nuget` environment's approval, may ask GitHub
  for an OIDC token, and it builds and tests nothing: it pushes what the earlier job packed
  ([Releases](docs/standards/git.md#releases)).

## Reporting problems

Use the issue templates. For a security problem, follow [SECURITY.md](SECURITY.md) instead of opening a public issue.
