# Next session: a prompt to start from

Work is tracked in GitHub issues and milestones, not in this folder: the current milestone is
[v1.0.0-rc.3](https://github.com/TopMarksDevelopment/Expression-Builder/milestone/2) (the report builder), then
[v1.0.0](https://github.com/TopMarksDevelopment/Expression-Builder/milestone/1). [next-steps.md](next-steps.md) says where
things stand. Paste the prompt below, naming an issue, or let the session pick the next open one.

```text
Read AGENTS.md and ai/instructions/engineering-principles.md first (standing instruction: call out anything in my requests that
conflicts with them, and give a real recommendation when I ask for an opinion). Then read ai/instructions/next-steps.md and
ai/memories/gotchas.md.

Work on issue #<number> (or, if I named none, the lowest-numbered open issue in the earliest open milestone whose dependencies are
closed; tell me which you picked and why). Read the issue and everything it links to; for the report builder that is
docs/architecture/report-builder.md, which is the spec. Then: say what you will do and what "done" means, using the issue's own
"Done when". Work on a short branch from main named type/scope-description; tests with every behaviour change; mechanical changes
in their own commits; the solution warning-free; run the AGENTS.md checks before handing back. Keep any new public surface as small
as possible and list every public addition, because 1.0.0 freezes the API.

Commit and push only when I ask. The pull request says "Closes #<number>". If the work turns up something else to do, open an
issue for it rather than doing it or writing it in a file. Finish with: what changed, what you verified and how, what you could
not verify, and what you suggest next.
```
