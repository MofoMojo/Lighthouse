# Lighthouse — Architecture & Markdown Vault Blueprint

**Lighthouse** is a 100% local-first, plugin-driven **.NET 8 WPF** organizational toolbox that gives you a visual command center backed entirely by plain **Markdown** files — built for **GTD**, **PARA**, and **MindMapper**, and designed to stay effortlessly readable and editable by both you (in VS Code) and AI assistants.

---

## 1. Solution & Plugin Architecture

```text
Lighthouse.sln
├── src/
│   ├── Lighthouse.Core/                  # Zero-UI core library: Vault, Markdown/GTD parser, Index, Plugin contracts
│   │   ├── Models/                 # VaultConfig, ParaItem, GtdTask, GtdContext, ProjectNote, LinkRef
│   │   ├── Markdown/               # YAML frontmatter + Markdown task/link serializer & parser
│   │   ├── Vault/                  # VaultManager (multi-vault), VaultIndex, FileSystemWatcher live sync
│   │   └── Plugins/                # ILighthousePlugin, IPluginHost, IViewProvider, IFileHandler, IVaultEventBus
│   │
│   ├── Lighthouse.App/                   # .NET 8 WPF Shell
│   │   ├── Shell/                  # MainWindow, Vault Switcher, Dynamic Sidebar Rail, Command Palette (Ctrl+K)
│   │   ├── Capture/                # Quick Capture dialog (Ctrl+N) -> writes to 00_Inbox/inbox.md
│   │   ├── Plugins/                # Built-in + external DLL (AssemblyLoadContext) plugin loader
│   │   └── Themes/                 # Clean Light / Dark Studio themes (matching MindMapper polish)
│   │
│   └── Plugins/
│       ├── lighthouse.plugin.GtdPara/    # Core GTD + PARA visual views & workflows
│       │   ├── Views/              # Inbox & Clarify Wizard, Next Actions, Waiting For, Someday/Maybe,
│       │   │                       # Calendar/Tickler, PARA Explorer, Weekly Review, Markdown Editor/Preview
│       │   └── Services/           # Clarify workflow, recurring area rituals, email/file attachment helper
│       │
│       └── lighthouse.plugin.MindMapper/ # Ported from I:\Repos\MindMapper as a first-class plugin
│           ├── Controls/           # MindMapCanvas (vector DrawingContext renderer)
│           ├── Models/             # MindMapDocument, TopicNode, Relationships, Boundaries, Summaries, Themes
│           ├── Services/           # LayoutEngine, TreeOperations, UndoManager, XMind/FreeMind/MD I/O
│           └── Bridge/             # Open .mmap inside PARA folders; promote topic -> GTD Next Action
│
└── tests/
    └── Lighthouse.Tests/                 # xUnit tests for Markdown parsing, PARA moves, GTD rules & MindMapper
```

### Plugin Contracts (`Lighthouse.Core.Plugins`)
Every plugin implements `ILighthousePlugin`:
- **Navigation Views (`IViewProvider`)**: Registers sidebar items (icon, label, section, WPF `UserControl` factory).
- **File Handlers (`IFileHandler`)**: Claims file extensions (e.g., `.mmap` for MindMapper, `.md` for Markdown/Project editor) so clicking any file in PARA opens the right visual editor.
- **Commands (`ICommandContribution`)**: Adds actions to the `Ctrl+K` command palette and context menus.
- **Vault Event Bus (`IVaultEventBus`)**: Subscribes to live file/index updates (including external edits from VS Code or AI assistants).

---

## 2. Multi-Vault Markdown Layout (PARA + GTD)

Lighthouse supports **multiple switchable vaults** (e.g., `Work` and `Personal`). Each vault is just a normal folder on disk — no database lock-in, Git-friendly, and directly openable in VS Code:

```text
<VaultRoot>/                        # e.g. C:\Users\<you>\Vaults\Work
├── .lighthouse/
│   └── vault.json                  # Vault name, custom @contexts, UI prefs
├── 00_Inbox/
│   └── inbox.md                    # Raw quick-capture items awaiting Clarify
├── 10_Projects/
│   └── q3-platform-migration/
│       ├── _project.md             # Frontmatter + Outcome + Next Actions + Notes
│       ├── architecture.mmap       # Optional MindMapper diagram (Natural Planning)
│       └── _attachments/           # Dragged .msg/.eml emails, PDFs, screenshots
├── 20_Areas/
│   └── engineering-leadership/
│       └── _area.md                # Standards, recurring rituals, links to active projects
├── 30_Resources/
│   └── typescript-patterns.md      # Reference notes & topic subfolders
├── 40_Archives/
│   ├── Projects/                   # Completed or paused projects
│   ├── Areas/                      # Retired areas
│   └── Resources/                  # Archived references
└── _lists/                         # Standalone GTD lists not tied to a project
    ├── next-actions.md             # Single-step Next Actions
    ├── waiting-for.md              # Standalone delegated items
    ├── someday-maybe.md            # Incubated ideas & future wishes
    └── calendar.md                 # Strictly time-/day-specific commitments
```

---

## 3. Clean, AI- & VS Code-Friendly Markdown Conventions

### Project File (`10_Projects/<slug>/_project.md`)
```markdown
---
title: Q3 Platform Migration
type: project
status: active          # active | on-hold | completed | archived
area: engineering-leadership
due: 2026-09-30
created: 2026-06-01
tags: [backend, cloud]
---

## Outcome Vision
All production services migrated to the new cluster with zero downtime.

## Next Actions
- [ ] Email Sarah for staging credentials @computer time:15m energy:low [Re: Staging Access](outlook://...)
- [ ] Review Terraform diff for prod VPC @computer time:45m energy:high due:2026-06-18

## Waiting For
- [ ] Security sign-off from InfoSec waiting:"Marcus" requested:2026-06-10 due:2026-06-20

## Notes & Links
- Mind map: [architecture.mmap](./architecture.mmap)
- Kickoff thread: [Kickoff Email](./_attachments/kickoff.msg)
```

### Task Metadata Conventions (Standard Markdown Checkboxes)
Tasks stay 100% readable in any Markdown viewer while giving Lighthouse structured filters:
- `@context` — GTD context (`@computer`, `@phone`, `@errands`, `@work`, `@home`, `@meeting`)
- `due:YYYY-MM-DD` — hard deadline
- `defer:YYYY-MM-DD` — Tickler / snooze date (hidden from Next Actions until that date)
- `waiting:"Name"` — marks item as Waiting For (appears in Waiting For view)
- `time:15m` — estimated duration (`5m`, `15m`, `30m`, `60m+`)
- `energy:low|med|high` — energy level for GTD Engage filtering
- `every:week|month|monday` — recurring Area ritual
- Standard Markdown links `[Label](url)` — supports `https://`, `outlook://`, `mailto:`, and relative file paths (`./_attachments/email.msg`).

---

## 4. Visual UX Highlights

1. **Inbox & Guided Clarify Mode**: Step through `00_Inbox/inbox.md` one item at a time with GTD decision buttons (*Trash*, *Reference -> Resources*, *Someday/Maybe*, *<2 min Do Now*, *Delegate -> Waiting For*, *Create Project*, *Defer -> Next Action / Calendar*).
2. **Next Actions Dashboard**: Filter visually by `@context`, **Time**, **Energy**, **Area**, or **Project**; check off tasks or drag them onto Projects.
3. **PARA Explorer**: Card/board view of `Projects` (flags active count vs. the 10–15 PARA sweet spot, and highlights any active project missing a Next Action), `Areas`, `Resources`, and `Archives` with one-click Archive/Restore.
4. **Weekly Review Mode**: Interactive GTD + PARA walkthrough that tracks your progress through Inbox -> Calendar -> Waiting For -> Projects -> Someday/Maybe.
5. **Email & File Drop**: Drag `.msg`/`.eml`/files or paste Outlook/webmail URLs onto any task or project card — automatically filed in `_attachments/` and linked in Markdown.
6. **MindMapper Integration**: Create or open `.mmap` files directly inside any Project/Area/Resource folder, and right-click any topic to **Send to Inbox** or **Promote to Next Action**.
7. **Live VS Code / AI Sync**: `FileSystemWatcher` refreshes Lighthouse automatically whenever you or an AI assistant edit Markdown files externally, plus an **"Open in VS Code"** button on every vault and note.

---

## 5. Phased Implementation Plan

- **Phase 1 — Foundation (`Lighthouse.Core` + `Lighthouse.App` + `Lighthouse.Tests`)**: Multi-vault switcher, PARA folder scaffolding, Markdown/frontmatter/task parser & writer, live `FileSystemWatcher` index, plugin host shell, and Quick Capture.
- **Phase 2 — `lighthouse.plugin.GtdPara`**: Inbox + Clarify wizard, Next Actions / Waiting For / Someday-Maybe / Calendar & Tickler views, PARA Explorer (with archive/restore), Email/File linking, and Weekly Review.
- **Phase 3 — `lighthouse.plugin.MindMapper`**: Port [MindMapper](I:/Repos/MindMapper) into `lighthouse.plugin.MindMapper`, register `.mmap` file handler, and add the "Promote topic -> GTD Next Action / Inbox" bridge.
- **Phase 4 — Polish & Extensibility**: `Ctrl+K` Command Palette, external DLL plugin loading from `plugins/`, "Open in VS Code", and full test suite.
