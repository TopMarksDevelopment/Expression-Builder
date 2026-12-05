# /ai

Shared context for AI agents working in this repository, kept separate from `docs/` because it's written for machine
consumption first (loaded into agent context, referenced by tooling) rather than for a person reading top-to-bottom.
Start at [AGENTS.md](../AGENTS.md) — that's the entry point every agent should read first; this folder holds the
supporting material it points to.

```text
ai/
├── README.md          — this file
├── skills/            — reusable procedures (adding an operation, cutting a release)
├── instructions/      — task-specific instruction sets that don't fit the "skill" shape
│                        (next-steps.md: where things stand; next-session.md: a prompt to start a session)
└── memories/          — durable, shared agent memory — facts worth carrying between sessions
                         (engineering-principles.md; gotchas.md: things that cost time before)
```

## Rules for this folder

- **Never store secrets here.** No NuGet API keys, tokens, passwords or local environment files. This folder is
  committed to git; treat it as public.
- **`memories/` is for durable, project-level facts** an agent would otherwise have to re-derive every session —
  architectural decisions, gotchas, "don't do X because Y happened" notes. It is not a scratchpad and not a log; keep
  entries current, remove or correct ones that go stale rather than layering corrections on top.
- **`skills/`** entries should be self-contained enough that an agent with no other context can follow them — name the
  files/commands involved explicitly rather than assuming prior conversation.
- If something belongs to a human audience (user guidance, an architecture decision or a contributor runbook) it belongs
  in `docs/`, not here.
- **Nothing here, or in `docs/`, records what a person has to do or has done** (a setting to change, a key to revoke, a
  branch to delete, a post to publish, a manual check to run). Those are GitHub issues or discussions; a handover links
  to them. `docs/` may say how the repository is set up and how to set it up again, never that it is pending.

Populate this folder as real, recurring needs show up rather than pre-writing speculative content. Keep the current
standing behaviour in `memories/engineering-principles.md` aligned with its detailed instruction.
