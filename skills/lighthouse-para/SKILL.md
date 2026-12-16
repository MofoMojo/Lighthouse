---
name: lighthouse-para
description: Create, import, and organize Projects, Areas, Resources, Archives, and attachments in a Lighthouse PARA Markdown vault.
---

# Skill: Lighthouse PARA Importer

Use this skill when importing project plans, ongoing responsibilities, reference documents, notes, or email/file attachments into a Lighthouse vault's **P.A.R.A.** structure.

## PARA Folder Layout
- **`10_Projects/<slug>/`** — Short-term efforts with a clear finish line/deadline (PARA recommends 10–15 active max).
  - Primary file: `_project.md`
  - Optional attachments: `_attachments/<filename>` (e.g. `.msg`, `.eml`, `.pdf`, `.png`)
  - Optional mind maps: `<name>.mmap`
- **`20_Areas/<slug>/`** — Ongoing responsibilities with a standard to maintain and no end date.
  - Primary file: `_area.md`
- **`30_Resources/<slug>.md`** — Reference notes, guides, clips, and topics of future interest (subfolders allowed).
- **`40_Archives/`** — Inactive items preserving original category:
  - `40_Archives/Projects/<slug>/`
  - `40_Archives/Areas/<slug>/`
  - `40_Archives/Resources/<slug>.md`

## Slug Convention
Lowercase kebab-case (`q3-platform-migration`, `engineering-leadership`). Ensure uniqueness before creating.

## Project File Template (`10_Projects/<slug>/_project.md`)
```markdown
---
title: Q3 Platform Migration
type: project
status: active
area: engineering-leadership
due: 2026-09-30
created: 2026-12-15
tags: [backend, cloud]
---

## Overview & Purpose
Describe the background, need, or goal for this project.

## Outcome Vision
All production services migrated to the new cluster with zero downtime.

## Status Updates
2026-12-16: Baseline cluster provisioned; starting IAM audit.

## Next Actions
- [ ] Audit cluster IAM roles @computer time:30m energy:high due:2026-12-18

## Waiting For
- [ ] Security sign-off from InfoSec waiting:"Marcus" requested:2026-12-15 due:2026-12-22

## Notes & Links
- [Kickoff Thread](https://outlook.office.com/mail/...)
- [Spec PDF](./_attachments/migration-spec.pdf)
```
> **GTD Rule:** Every `active` project should have at least one unchecked Next Action (otherwise Lighthouse flags it with `⚠ Needs Next Action`).

## Area File Template (`20_Areas/<slug>/_area.md`)
```markdown
---
title: Engineering Leadership
type: area
status: active
created: 2026-12-15
tags: [work, management]
---

## Standards & Focus
Maintain healthy sprint velocity, clear 1:1s, and up-to-date architecture docs.

## Recurring Rituals
- [ ] Prep 1:1 talking points @work time:20m energy:med every:weekly

## Notes & Links
```

## Resource File Template (`30_Resources/<slug>.md`)
```markdown
---
title: TypeScript Patterns
type: resource
created: 2026-12-15
tags: [dev, typescript]
---

# TypeScript Patterns

Concise notes, links, and code snippets...
```

## Archiving & Attachments
- To **archive** a Project or Area, set `status: archived` in its frontmatter and move its entire folder into `40_Archives/Projects/` or `40_Archives/Areas/`.
- To **attach** local files or emails (`.msg`/`.eml`), copy them into `<ItemFolder>/_attachments/` and append `- [Label](./_attachments/<filename>)` under `## Notes & Links`.
