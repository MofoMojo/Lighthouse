---
name: lighthouse-mindmapper
description: Create or import MindMapper diagrams (.mmap JSON or Markdown outlines) inside a Lighthouse vault.
---

# Skill: Lighthouse MindMapper Importer

Use this skill when turning notes, specs, brainstorms, or outlines into visual MindMapper diagrams inside a Lighthouse vault.

## Where `.mmap` Files Live
- **Project brainstorms (recommended):** `<VaultRoot>/10_Projects/<slug>/<name>.mmap`
  - Automatically surfaces under **MIND MAPS** on that project's PARA card, and promoting any topic to a Next Action writes directly into that project's `_project.md`!
- **Area brainstorms:** `<VaultRoot>/20_Areas/<slug>/<name>.mmap`
- **Standalone maps:** `<VaultRoot>/_mindmaps/<slug>.mmap`

## `.mmap` Native JSON Schema (UTF-8)
```json
{
  "FormatVersion": 1,
  "Title": "Q3 Platform Migration",
  "ThemeName": "Mindomo Classic",
  "Layout": 0,
  "ColoredBranches": true,
  "CompactMode": false,
  "GlobalFontFamily": "Segoe UI",
  "BranchLineWidth": 1.8,
  "Root": {
    "Id": "root-001",
    "Text": "Q3 Platform Migration",
    "Children": [
      {
        "Id": "n-1",
        "Text": "Infrastructure",
        "Children": [
          { "Id": "n-1-1", "Text": "Audit VPC Terraform", "IsTask": true, "IsCompleted": false },
          { "Id": "n-1-2", "Text": "Provision staging cluster", "IsTask": true, "IsCompleted": false }
        ]
      },
      {
        "Id": "n-2",
        "Text": "Cutover Plan",
        "Notes": "Zero-downtime blue/green DNS switch",
        "Children": []
      }
    ]
  },
  "FloatingTopics": [],
  "Relationships": [],
  "Boundaries": [],
  "Summaries": []
}
```

### Layout Enum Values
- `0` — `MindomoBalanced` (organic balanced radial map)
- `1` — `RightTree` (left-to-right logic chart)
- `2` — `OrgChart` (top-down hierarchy)
- `4` — `LeftTree`

### Built-in Map Themes (`ThemeName`)
`Mindomo Classic`, `Clean Light`, `Dark Studio`, `Nordic Sage`, `XMind Dawn`, `Ocean Breeze`, `Midnight Neon`.

### TopicNode Key Fields
- `Id` (unique string), `Text` (string), `Children` (`TopicNode[]`)
- Optional: `Notes` (string), `Hyperlink` (URL), `IsTask` (bool), `IsCompleted` (bool), `IsCollapsed` (bool), `Labels` (`string[]`)
