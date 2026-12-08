# Skill: cut a release

Use when asked to prepare a release. Publishing itself is a human action (creating the GitHub release) — never push, tag
or publish unless explicitly asked, and never handle nuget.org credentials. None is stored: the workflow publishes by
Trusted Publishing ([docs/standards/git.md](../../docs/standards/git.md#releases)).

1. **Start clean.** `git status` must be clean on an up-to-date `main` (or a `chore/release-x.y.z` branch off it).
2. **Version.** One version for every package: `VersionPrefix` / `VersionSuffix` in the root `Directory.Build.props`
   (`1.0.0` + `rc.1`; an empty suffix is a stable release).
3. **Changelog.** In `ChangeLog.md`, rename `## Unreleased` to `## [x.y.z] - YYYY-MM-DD`, add its `[comp:x.y.z]` compare link at
   the bottom (copy the previous entry), and start a new empty `## Unreleased`. Check each package that changed has an entry.
4. **Public API.** Move every line of each `src/**/PublicAPI.Unshipped.txt` into the same project's `PublicAPI.Shipped.txt`,
   except a `*REMOVED*` line, which deletes its line from `Shipped` instead; leave `Unshipped` holding only `#nullable enable`
   ([testing.md](../../docs/standards/testing.md#public-api-check)).
5. **Verify everything CI will.**
   ```powershell
   dotnet build ExpressionBuilder.sln -c Release -p:ContinuousIntegrationBuild=true   # warnings are errors
   dotnet test ExpressionBuilder.sln -c Release --no-build
   dotnet csharpier check .
   cd src/ExpressionBuilder.Web/client; npm ci --ignore-scripts; npm run check; git diff --exit-code ../wwwroot
   cd ../../..; dotnet pack ExpressionBuilder.sln -c Release
   ```
6. **Inspect the packages** (`**/bin/Release/*.nupkg`; a `.nupkg` is a zip): the operation packages depend on `Api` (and `In`
   where they use it) and **not** on the generator; the web package contains `staticwebassets` for `js/` and `css/`; each has
   `README.md`, `LICENSE.md` and the icon.
7. Commit as `chore(release): x.y.z` (with the `Co-Authored-By` trailer when AI-assisted), open the PR, and leave
   publishing to the human: create a GitHub release for tag `vx.y.z` (tick "pre-release" when the version has a suffix),
   which runs the **Nuget Push CI** workflow. Offer the release description filled in from `.github/release-template.md`,
   with a box ticked only where you checked it yourself. Its first job fails the run, before anything is built or pushed, if the
   tag is not `v` + the version in `Directory.Build.props`, the pre-release flag does not match the suffix, or the
   tagged commit is not on `main`. The push then waits for a reviewer to approve the `nuget` environment.
