# Lighthouse AI Skills

This folder contains reusable **AI Skills (`SKILL.md`)** that teach AI assistants (GitHub Copilot, Claude, VS Code agents, etc.) how to safely read, import, create, and organize information inside **Lighthouse** Markdown vaults.

## Discovering Active Vaults
Lighthouse stores root configuration in `<Documents>\Lighthouse\settings.json`:
- `Vaults[]` — list of `{ Id, Name, RootPath, AccentHex }`
- `ActiveVaultId` — the currently active vault's `Id`
- `Theme` — active theme name (custom themes live in `<Documents>\Lighthouse\themes.json`)
- `DisabledPluginIds[]` — disabled plugin IDs

> **Live Sync:** Lighthouse watches the active vault with `FileSystemWatcher`. Any valid Markdown or `.mmap` file written by an AI assistant appears in the UI within ~350 ms.

## Available Skills

| Skill | Purpose | Target Paths in Vault |
| --- | --- | --- |
| [lighthouse-gtd](./lighthouse-gtd/SKILL.md) | Capture inbox items, import tasks, Waiting For, Calendar/Tickler, Someday/Maybe, and Work Log entries | `00_Inbox/inbox.md`, `_lists/*.md` |
| [lighthouse-para](./lighthouse-para/SKILL.md) | Create/import PARA Projects, Areas, Resources, Archives, and email/file attachments | `10_Projects/`, `20_Areas/`, `30_Resources/`, `40_Archives/` |
| [lighthouse-bookmarks](./lighthouse-bookmarks/SKILL.md) | Import and organize nested browser bookmarks & capsule layout metadata | `_bookmarks/**/_links.md` |
| [lighthouse-mindmapper](./lighthouse-mindmapper/SKILL.md) | Create/import `.mmap` JSON mind maps and Markdown outlines linked to projects | `10_Projects/<slug>/*.mmap`, `_mindmaps/*.mmap` |
| [lighthouse-themes](./lighthouse-themes/SKILL.md) | Create or import custom color-theory themes for Lighthouse | `<Documents>\Lighthouse\themes.json` |

## Global Rules for AI Assistants
1. **Always resolve the target vault `RootPath`** from `<Documents>\Lighthouse\settings.json` (ask the user if multiple vaults exist and the request is ambiguous).
2. **Preserve existing content & frontmatter** — append under the appropriate `## Heading` rather than overwriting files.
3. **Use UTF-8 without BOM** and ISO dates (`YYYY-MM-DD`).
4. **Never invent unsupported metadata tokens** — stick strictly to the schemas defined in each `SKILL.md`.
