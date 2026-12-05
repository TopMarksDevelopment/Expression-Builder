# Git conventions

## Branches

`type/scope-description`, kebab-case, off `main`:

| Type        | Use for                                          |
| ----------- | ------------------------------------------------ |
| `feat/`     | New functionality                                |
| `fix/`      | Bug fixes                                        |
| `refactor/` | Restructuring with no behaviour change           |
| `chore/`    | Tooling, config, dependencies, repo housekeeping |
| `test/`     | Test-only changes                                |
| `docs/`     | Documentation-only changes                       |
| `perf/`     | Performance work with no functional change       |

Keep branches short-lived and scoped to one independently reviewable change. Start from the latest `main`; do not create
long-lived integration branches.

## Commits

[Conventional Commits](https://www.conventionalcommits.org/):

```text
type(scope): imperative subject

Optional body — the *why*, not a restatement of the diff.
```

Example: `fix(core): find operations that no code has used yet`.

Scope is the package or area touched (`api`, `core`, `ops`, `web`, `generators`, `ci`, `docs`) — omit it when the change is
genuinely repository-wide.

Keep mechanical changes (moves, renames, formatting) in their own commits, so a reviewer can skip them and `git blame`
still works (`git mv` first, then edit). Keep the `Co-Authored-By` trailer on commits made with AI assistance.

## Pull requests

Squash-merge to `main`. The pull-request title becomes the squash commit, so it must be a valid Conventional Commit
subject. Use `.github/pull_request_template.md` to record context, changes, verification, security impact, risk and
rollback.

A pull request must be up to date with `main` before merge. Sync `main` into the feature branch, resolve conflicts
there, and rerun the complete required check suite. Do not merge a change whose checks only passed before the branch was
updated. Branch protection (a ruleset on `main`) enforces this: it requires a pull request, the branch to be up to date
and the **all checks passed** check of **build and test** (which fails unless the secret scan passed and every other job
passed or was skipped for a documentation-only change), and blocks force pushes and deletion. Only squash merges are
allowed, with the default message **Pull request title and commit details**, so the title becomes the commit subject and
the commits' `Co-Authored-By` trailers are kept.

Each pull request closes an issue (`Closes #n` in its description), or says why it needs none (a dependency update, a
typo). Work is planned as issues grouped by milestone, one milestone per release; a task found along the way becomes a new
issue rather than a note in a file.

Prefer small, incremental pull requests that can be understood, tested and reverted independently. Do not split work so
narrowly that an intermediate pull request leaves `main` broken.

## Workflow actions

Actions in `.github/workflows` are pinned to a full commit SHA with the release in a trailing comment
(`uses: actions/checkout@<sha> # v7.0.1`). A tag can be moved to different code after you reviewed it, and the release
workflow can ask GitHub for the token nuget.org trades for a publishing key. Dependabot's `github-actions` ecosystem
updates the SHA and the comment together; review those pull requests like any other dependency bump. When adding an
action by hand, resolve the tag with `gh api repos/<owner>/<repo>/commits/<tag> --jq .sha`.

## Releases

A release is a GitHub release, which runs the **Nuget Push CI** workflow (`push.yml`). Its first job restores, builds,
tests and packs with no secret and no token; it fails before building if the tag is not `v` + the version, the
pre-release flag does not match the suffix, or the tagged commit is not on `main`. The second job runs only after a
reviewer approves the `nuget` environment: it checks that every file is one of our packages at that version, trades
GitHub's OIDC token for a nuget.org key that lasts an hour (Trusted Publishing, `NuGet/login`), and pushes the files the
first job made, unrebuilt. A manual run builds and packs only, unless **publish** is ticked, and then only from `main`.
All packages share one version (`VersionPrefix` and `VersionSuffix` in `Directory.Build.props`). Before releasing: set
the version, move the `Unreleased` section of `ChangeLog.md` under the new version with its date, and make sure
`npm run build` in `src/ExpressionBuilder.Web/client` leaves `wwwroot/js/filter-builder.js` unchanged. The procedure is
in [ai/skills/release.md](../../ai/skills/release.md).

### Trusted Publishing setup (once, by the owner)

No NuGet API key is stored. To set publishing up, or to check it before a release:

1. On nuget.org, under the account's **Trusted Publishing**, add a policy: repository owner `TopMarksDevelopment`,
   repository `Expression-Builder`, workflow file `push.yml`, environment `nuget`. A policy names the repository, so a
   rename or transfer needs a new one.
2. In GitHub, **Settings → Environments**, create `nuget` with a required reviewer, deployment branches and tags limited
   to `main` and `v*`, and "Allow administrators to bypass" off. The policy trusts any run of `push.yml` in that
   environment, so the approval is the gate; a tag can name any commit, so look at the commit before approving.
3. Add the repository variable `NUGET_USER`: the nuget.org profile name (not the e-mail address).

## Hand-off

Agents leave completed changes uncommitted for human review unless explicitly asked to commit. Report the files changed and
exact validation performed. Before switching branches, merging or deleting a branch, check `git status` and preserve any
existing work.
