# Where things stand

The state of the project in one page, for a session that is starting. The work itself is in GitHub issues; this file does not
list tasks (see [ai/README.md](../README.md)).

## Now

- **Published:** `1.0.0-rc.2` (2026-12-05), from `main`. `Directory.Build.props` says `1.0.0-rc.2` until the next release sets it
  (`ai/skills/release.md`).
- **Next release:** `1.0.0-rc.3`, the report builder's slices a to d, in the
  [v1.0.0-rc.3 milestone](https://github.com/TopMarksDevelopment/Expression-Builder/milestone/2). The design is
  [docs/architecture/report-builder.md](../../docs/architecture/report-builder.md); its decisions D1 to D7 are settled.
- **Then:** a soak of the release candidate, and `1.0.0`. What must happen before the API is frozen is in the
  [v1.0.0 milestone](https://github.com/TopMarksDevelopment/Expression-Builder/milestone/1); everything else is an issue with no
  milestone.

## How work is tracked

- **An issue per piece of work**, grouped by milestone. One short branch from `main` and one pull request per issue, which says
  `Closes #n`. Several sessions can work at once without editing the same file.
- **Decisions** go in the design or architecture docs, with their reasons; **what changed** goes in `ChangeLog.md`.
- **Nothing here records what a person has to do** (`ai/README.md`); a person's task is an issue too.

## Done so far (the detail is elsewhere)

- **Up to `rc.2`:** .NET 10 only; the restructure and the fluent methods generated from templates; the web filter builder with
  custom operations, restyling by templates, relationships and paths, and any/every groups; browser tests in three engines with
  axe; EF Core tests; values as SQL parameters; benchmarks; Trusted Publishing. The list is `ChangeLog.md`'s `1.0.0-rc.2`; the
  numbers are `tools/ExpressionBuilder.Benchmarks/RESULTS.md`.
- **Report builder:** designed, reviewed and decided (2026-10-16, D7 on 2026-11-03); slices a to d (several roots, the picker,
  columns and sort, running and CSV export) built for `rc.3`.

## Parked

Decided against for now, with what would bring each back. Candidates for a GitHub Discussion (Ideas).

- **A `FilterBuilderOptions` map of class names**: settings looked up per class rather than passed to each builder. Build it
  when a second user needs it. The report builder registers settings per class of its own (`AddRoot`, `Restrict<T>`), which is
  the likeliest second user; decide the two together.
- **Caching the filter schema.** Decided against: it is the gate for what a post may do, and it is 11-95 µs. What it would take is in
  `tools/ExpressionBuilder.Benchmarks/RESULTS.md` ("Not cached").
- **Drag and drop to reorder report columns** (decided 2026-10-16: the report builder ships with move up / move down buttons).
  Bring it back when users ask for it after the soak. It must sit **on top of** the buttons, never replace them: the platform has no
  keyboard or screen-reader equivalent for dragging, touch is poor, and the browser tests hold the builders to keyboard-only use and
  axe. It would need its own keyboard model and announcements (`aria-live`), and tests in all three browsers.
