---
name: lighthouse-gtd
description: Import, capture, and manage Getting Things Done (GTD) items in a Lighthouse Markdown vault (Inbox, Next Actions, Waiting For, Calendar/Tickler, Someday/Maybe, and Completed Work Log).
---

# Skill: Lighthouse GTD Importer

Use this skill when importing tasks, meeting action items, emails, reminders, or to-do lists into a Lighthouse vault's GTD system.

## Vault Files
- **Inbox (unclarified capture):** `<VaultRoot>/00_Inbox/inbox.md`
- **Standalone Next Actions:** `<VaultRoot>/_lists/next-actions.md` (under `## Next Actions`)
- **Waiting For (delegated):** `<VaultRoot>/_lists/waiting-for.md` (under `## Waiting For`)
- **Calendar & Tickler:** `<VaultRoot>/_lists/calendar.md` (under `## Calendar`)
- **Someday / Maybe:** `<VaultRoot>/_lists/someday-maybe.md` (under `## Someday / Maybe`)
- **Project-specific tasks:** `<VaultRoot>/10_Projects/<slug>/_project.md` (under `## Next Actions` or `## Waiting For`)
- **Area recurring rituals:** `<VaultRoot>/20_Areas/<slug>/_area.md` (under `## Recurring Rituals`)

## Inbox Capture Format (`00_Inbox/inbox.md`)
Append one bullet per unclarified thought or incoming item (optional draft metadata and indented `  > ` details lines are supported and preserved):
```markdown
- [ ] Follow up on vendor quote @computer time:15m energy:low due:2026-12-20 [Vendor Email](outlook://msg-id-or-url) captured:2026-12-15
  > Compare pricing tiers against last year's contract.
- [ ] Draft Q1 architecture proposal captured:2026-12-15
```

## GTD Task Line Schema
Every task is a standard Markdown checkbox with optional inline metadata tokens and optional indented `  > ` context/details lines immediately beneath it:
```markdown
- [ ] <Concrete physical action> @<context> time:<dur> energy:<low|med|high> due:YYYY-MM-DD defer:YYYY-MM-DD waiting:"<Person>" requested:YYYY-MM-DD every:<freq> #<tag> [<Label>](<url-or-path>)
  > Optional multi-line details or context notes for this task.
```

### Supported Tokens
| Token | Meaning | Examples |
| --- | --- | --- |
| `@context` | GTD context (location/tool) | `@computer`, `@work`, `@phone`, `@meeting`, `@home`, `@errands` |
| `due:YYYY-MM-DD` | Hard deadline or calendar date | `due:2026-12-20` |
| `created:YYYY-MM-DD` | Date task/action was created (auto-stamped on add) | `created:2026-12-17` |
| `defer:YYYY-MM-DD` | Tickler/snooze date (hidden from Next Actions until date) | `defer:2027-01-05` |
| `waiting:"Name"` | Delegated/waiting-for person (quote if spaces) | `waiting:"Sarah"`, `waiting:"InfoSec Team"` |
| `requested:YYYY-MM-DD` | Date delegated/requested | `requested:2026-12-15` |
| `time:<est>` | Time estimate | `time:5m`, `time:15m`, `time:30m`, `time:60m` |
| `energy:<lvl>` | Cognitive energy needed | `energy:low`, `energy:med`, `energy:high` |
| `every:<freq>` | Recurrence (spawns next occurrence when checked) | `every:daily`, `every:weekly`, `every:biweekly`, `every:monthly`, `every:quarterly`, `every:yearly` |
| `pct:<0-100>` | Percent complete (`progress:<0-100>` also accepted) | `pct:25`, `pct:60%`, `pct:100` |
| `#tag` | Optional categorization tag(s) | `#finance`, `#q1` |
| `[Label](target)` | Web, email (`outlook://`, `mailto:`, webmail URL), or relative file (`./_attachments/file.msg`) | `[Re: Budget](https://outlook.office.com/mail/...)` |
| `done:YYYY-MM-DD` | Completion timestamp (for `- [x]` completed items) | `- [x] Shipped v1 done:2026-12-15` |

## Best Practices When Importing
1. **Default to Inbox** (`00_Inbox/inbox.md`) if items are raw/unclarified brain dumps.
2. **Use concrete physical next actions** (e.g., `"Email Alex for API key"` rather than `"API"`).
3. **Always add `done:YYYY-MM-DD`** when importing already-completed historical work so it surfaces in the **Work Log (Done)** view.
4. **Never place non-date-specific wish-list tasks in `calendar.md`** — Calendar is strictly for time-/day-specific commitments.
