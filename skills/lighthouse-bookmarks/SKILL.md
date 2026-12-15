---
name: lighthouse-bookmarks
description: Import, organize, and style nested browser bookmarks in a Lighthouse vault (_bookmarks/**/_links.md).
---

# Skill: Lighthouse Bookmarks Importer

Use this skill when importing URLs, reading lists, browser exports, or organizing bookmark capsules inside a Lighthouse vault.

## Storage Layout
Bookmarks live under `<VaultRoot>/_bookmarks/`. **Directory nesting on disk directly defines the folder hierarchy in the UI**:
```text
_bookmarks/
├── _links.md                  # Root ("Bookmarks Bar") capsule + global board_columns
├── Dev/
│   ├── _links.md              # "Dev" capsule
│   └── DotNet/
│       └── _links.md          # Nested subfolder chip inside "Dev"
└── Work/
    └── _links.md
```
> Lighthouse parses `_links.md` first plus any other `.md` files in each folder. Favicons are cached automatically in `_bookmarks/.favicons/` (do not commit or manually edit `.favicons/`).

## Link Line Format
```markdown
- [Link Name](https://example.com/path) — Optional concise description
```
- Always include scheme (`https://` or `http://`).
- Deduplicate URLs within the same folder before appending.

## Supported YAML Frontmatter (`_links.md`)
```markdown
---
color: "#3B82F6"
view: grid
span: 2
inner_columns: 3
board_columns: 3
collapsed: false
order: 0
---

# Dev

- [GitHub Pull Requests](https://github.com/pulls) — Active PRs to review
```

| Field | Values | Scope |
| --- | --- | --- |
| `color` | Hex color string (`"#3B82F6"`) | Capsule border & dot color |
| `view` | `grid` \| `list` | Capsule default view (Icon Grid vs. Compact List) |
| `span` | `1`..`4` | How many masonry board columns this capsule spans |
| `inner_columns` | `1`..`8` (omit for Auto) | Explicit inner icon/list columns inside this capsule |
| `board_columns` | `1`..`6` (omit for Auto) | Root `_bookmarks/_links.md` only: fixed board column count |
| `global_view` | `grid` \| `list` (omit for Per-Folder) | Root `_bookmarks/_links.md` only: force all folders to Grid or List |
| `collapsed` | `true` (omit when expanded) | Starts capsule collapsed to its single-line header |
| `order` | integer (`0`, `1`, `2`...) | Visual sort order among sibling capsules on the board |

## Browser Import / Export
- Lighthouse also includes built-in **⬇ Import** (Edge/Chrome/Brave/Vivaldi/Opera Chromium `Bookmarks` JSON and Netscape `.html`) and **⬆ Export** (universal `.html` and direct Chromium JSON with `.bak` backup).
- When importing via AI from text, Slack, emails, or docs, group links logically into clean topic folders, write concise descriptions, and optionally assign cohesive `color` borders.
