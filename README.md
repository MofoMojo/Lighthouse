# Lighthouse

Lighthouse is a local-first organizational toolbox for Windows, built on .NET 8 and WPF. It gives you a visual command center for **GTD** (Getting Things Done) and **PARA** (Projects, Areas, Resources, Archives), backed entirely by plain Markdown files on disk — no database, no cloud account, no lock-in.

The idea is simple: your notes and tasks are just `.md` files in a folder you control. Lighthouse reads and writes that folder, watches it live, and gives you a fast, pretty UI for working with it. You can just as easily open the same files in VS Code, Obsidian, or edit them by hand (or hand them to an AI assistant), and Lighthouse will pick up the changes automatically.

## Why

Most task managers trap your data behind a proprietary format or a subscription. Lighthouse keeps everything as readable Markdown with light YAML frontmatter, so your "second brain" stays yours, stays Git-friendly, and stays editable from anywhere.

## Features

- **Multi-vault support** — switch between separate vaults (e.g. Work and Personal), each just a normal folder on disk.
- **Inbox & Clarify workflow** — capture everything into an inbox, then step through items one at a time with GTD-style decisions (trash, file as reference, someday/maybe, do now, delegate, turn into a project, defer).
- **Next Actions, Waiting For, Someday/Maybe, Calendar & Tickler** — the standard GTD lists, filterable by context, time, and energy, with sortable columns throughout.
- **PARA Explorer** — a card/board view of Projects, Areas, Resources, and Archives, with one-click archive/restore and nested resource topics.
- **Weekly Review mode** — a guided walkthrough through inbox, calendar, waiting-for, projects, and someday/maybe.
- **Global full-text search (`Ctrl+F`)** — searches across tasks, projects, notes, bookmarks, and app launcher entries, with category filters and jump-to-result.
- **Command palette (`Ctrl+K`)** for quick navigation and actions.
- **Mind mapping** — create and edit `.mmap` mind maps directly inside Project/Area/Resource folders, and promote any topic straight to a GTD next action or the inbox.
- **Bookmarks & App Launcher plugins** — import browser bookmarks and pin frequently used apps/links alongside your vault.
- **Theme Studio** — build and apply custom light/dark color themes.
- **Email & file attachments** — drag `.msg`/`.eml` files or paste Outlook/webmail links onto a task or project and Lighthouse files them under `_attachments/` and links them in the Markdown.
- **Plugin architecture** — the app ships as a thin WPF shell over a core library; everything above (GTD/PARA, MindMapper, Bookmarks, Launcher, Themes) is a plugin, and external plugin DLLs can be dropped into a `plugins/` folder next to the executable.
- **AI-friendly by design** — the vault format and a set of included AI skill files (see [skills/](skills)) let assistants like GitHub Copilot safely read from and write to your vault.

## How it's organized

```
Lighthouse.sln
├── src/
│   ├── Lighthouse.Core/        Vault management, Markdown/GTD parsing, plugin contracts (no UI)
│   ├── Lighthouse.UI/          Shared WPF controls (markdown rendering, themed dialogs, etc.)
│   ├── Lighthouse.App/         The WPF shell app — window, sidebar, command palette, plugin host
│   └── Plugins/
│       ├── Lighthouse.Plugin.Gtd/          GTD views (Inbox, Next Actions, Waiting For, Calendar...)
│       ├── Lighthouse.Plugin.Para/         PARA Explorer and related views
│       ├── Lighthouse.Plugin.MindMapper/   Mind mapping, ported from a standalone MindMapper app
│       ├── Lighthouse.Plugin.Bookmarks/    Bookmark import/organization
│       ├── Lighthouse.Plugin.Launcher/     App launcher
│       └── Lighthouse.Plugin.Themes/       Theme Studio
└── tests/
    └── Lighthouse.Tests/        xUnit tests for Markdown parsing, GTD rules, PARA moves, etc.
```

A vault itself is just a folder with a predictable layout:

```
<VaultRoot>/
├── .lighthouse/vault.json       vault name, custom contexts, UI preferences
├── 00_Inbox/inbox.md            quick-capture items waiting to be clarified
├── 10_Projects/<slug>/_project.md
├── 20_Areas/<slug>/_area.md
├── 30_Resources/<topic>/*.md
├── 40_Archives/                 retired projects, areas, and resources
└── _lists/                      next-actions.md, waiting-for.md, someday-maybe.md, calendar.md
```

Tasks are plain Markdown checkboxes with a small set of inline tags Lighthouse understands: `@context`, `due:YYYY-MM-DD`, `defer:YYYY-MM-DD`, `waiting:"Name"`, `time:15m`, `energy:low|med|high`, and `every:week|month|monday` for recurring area rituals. Everything still renders fine in a plain Markdown viewer — Lighthouse just uses the tags for filtering and views.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the full breakdown and [docs/GTD-and-PARA.md](docs/GTD-and-PARA.md) for background on the GTD and PARA methods themselves.

## Getting started

### Requirements

- Windows
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Run from source

```powershell
.\run.ps1
```

This builds the app in Debug and launches it. Pass `-Release` to build in Release instead, or a file path as the first argument to open a specific file on launch.

Or, the plain dotnet way:

```powershell
dotnet build Lighthouse.sln
dotnet run --project src\Lighthouse.App
```

### Run the tests

```powershell
dotnet test Lighthouse.sln
```

### Build a release package

`publish.ps1` builds, tests, and packages the app, and takes care of version bumping and changelog stamping:

```powershell
.\publish.ps1                                 # portable self-contained .exe
.\publish.ps1 -DeployType Slim                # smaller, framework-dependent .exe
.\publish.ps1 -DeployType Installer           # Windows Setup.exe (requires Inno Setup)
.\publish.ps1 -DeployType All -Bump Minor     # build everything and bump the minor version
```

Add `-GitHubRelease` to also push the commit and publish a GitHub Release with the built assets attached (requires the `gh` CLI, authenticated).

## AI skills

The [skills/](skills) folder contains `SKILL.md` files that teach AI assistants how to safely read from and write to a Lighthouse vault — importing tasks, PARA items, bookmarks, mind maps, and themes without clobbering existing content. If you change a vault format, plugin, or schema, please keep the matching skill file up to date alongside it.

## Contributing

Pull requests are welcome. Please keep [CHANGELOG.md](CHANGELOG.md) up to date with any user-facing change, and run the test suite before submitting.
