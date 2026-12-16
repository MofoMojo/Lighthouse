---
name: lighthouse-launcher
description: Manage, import, or organize quick-launch applications, Windows shortcuts, folders, and URLs in a Lighthouse vault (_launcher/**/_apps.md). Use when the user asks to add apps, tools, or shortcuts to their Lighthouse App Launcher.
---

# Lighthouse App Launcher Skill

## Where Launcher Data Lives
Every group is a folder under `<vault>/_launcher/` containing an `_apps.md` file:
- Root group (**Quick Launch**): `<vault>/_launcher/_apps.md`
- Named groups: `<vault>/_launcher/<GroupName>/_apps.md`

## File Schema (`_apps.md`)
Optional YAML frontmatter controls capsule appearance and layout:
```markdown
---
color: "#6366F1"
view: grid
order: 0
span: 1
---

# Dev Tools

- [VS Code](C:\Users\example\AppData\Local\Programs\Microsoft VS Code\Code.exe) | args:"--new-window" | dir:"I:\Repos" | Code editor
- [Lighthouse Repo](https://github.com/MofoMojo/Lighthouse) | Web repository
- [Documents](C:\Users\example\Documents) | Local folder
```

### Supported Item Fields
- **Target**: Executable path (`.exe`, `.bat`, `.ps1`, `.lnk`), folder path, or URL (`https://`, `outlook://`, `mailto:`).
- **`args:"..."`**: Optional command-line arguments.
- **`dir:"..."`**: Optional working directory.
- **Description**: Optional trailing text after `|`.
