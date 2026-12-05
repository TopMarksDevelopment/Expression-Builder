# Release

## Summary

<!-- Two or three user-facing sentences. -->

## Changes

<!-- Copy the version's section from ChangeLog.md. -->

## Verification

Tick a box (`- [x]`) only once it is true; if one is not, do not publish.

- [ ] CI (**build and test**) is green for the release commit, and that commit is on `main`.
- [ ] The tag is `v` + the version in `Directory.Build.props`, and **Set as a pre-release** is ticked exactly when the
      version has a suffix (`-rc.2`).
- [ ] `ChangeLog.md` has the version with today's date, and its compare link.
- [ ] The `nuget` environment still requires a reviewer, and the nuget.org Trusted Publishing policy still names this
      repository, `push.yml` and the `nuget` environment (no secret is used).

## Feedback

Report bugs through the [issue tracker](https://github.com/TopMarksDevelopment/Expression-Builder/issues) and security
issues through
[private vulnerability reporting](https://github.com/TopMarksDevelopment/Expression-Builder/security/advisories/new).
