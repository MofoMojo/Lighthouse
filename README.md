# Lighthouse

Lighthouse is a Windows desktop app for keeping track of projects, tasks, notes, and reference material. It brings two useful ways of organizing that work together:

- **Getting Things Done (GTD)** helps you capture open tasks, decide what each one needs, and keep the next action visible.
- **PARA** organizes information into Projects, Areas, Resources, and Archives.

Rather than storing your work in a private database, Lighthouse keeps most of it in files you can open and edit yourself. Tasks and notes use Markdown; mind maps use `.mmap` files. Your vault is an ordinary folder on your computer, so you can work with it in Lighthouse, a text editor, or other tools. When files change outside Lighthouse, the app watches the vault and refreshes its view.

## What you can do

- Capture loose thoughts in an inbox, then sort them into actions, projects, reference notes, or a later list.
- Keep separate vaults for different parts of your life, such as work and personal projects.
- Review next actions, delegated work, dated commitments, someday/maybe ideas, and completed work.
- Organize projects, ongoing areas of responsibility, reference material, and archives in one place.
- Search across your tasks, notes, bookmarks, launcher entries, and mind maps with `Ctrl+F`.
- Use `Ctrl+K` to find commands and move around the app.
- Make mind maps alongside projects and turn map topics into inbox items or next actions.
- Open bookmarks, applications, shortcuts, folders, and links from Lighthouse.
- Change the app's appearance with built-in and custom themes.
- Attach files and email messages to relevant work.

## Plugins

Lighthouse is made up of a desktop shell, shared services, and plugins. The shell provides the window, navigation, vault selection, and common commands. The core library handles vault data and shared contracts. Plugins add focused parts of the app to the shell.

Plugins can contribute navigation views, commands, search results, file handlers, and actions on projects or other items. This lets related features work together without putting every feature into the app shell. For example, MindMapper adds an action to create a map for a PARA project, and the GTD plugin can promote work into a project when the PARA plugin is enabled.

The app includes these plugins:

| Plugin | What it adds |
| --- | --- |
| **GTD** | Inbox and clarify workflow, Next Actions, Waiting For, Calendar & Tickler, Someday / Maybe, completed work log, and Weekly Review. |
| **PARA** | Browsing and editing Projects, Areas, Resources, and Archives, including project and area details, Markdown notes, and attachments. |
| **MindMapper** | A mind-mapping workspace for `.mmap` files, with XMind and Markdown support. Maps can live beside project material, and topics can be sent to the inbox or promoted to an action. |
| **Bookmarks** | Nested browser-style bookmarks stored as Markdown in the vault, with search and browser bookmark import. |
| **App Launcher** | A place to organize and open applications, Windows shortcuts, folders, and web links. Its entries are stored as Markdown in the vault. |
| **Theme Studio** | Built-in palettes and tools for creating and saving custom app themes. |

The six plugins above are included with Lighthouse; you can enable or disable them in the app. If you're developing an extension, Lighthouse also looks for compatible plugin DLLs in a `plugins` folder beside `Lighthouse.exe`. The plugin contract and overall design are described in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Vault layout

A vault is a folder that Lighthouse organizes using familiar names:

```text
<VaultRoot>/
├── .lighthouse/             Vault settings, including vault.json
├── 00_Inbox/                Items waiting to be clarified
├── 10_Projects/             Project folders and their notes
├── 20_Areas/                Ongoing responsibilities
├── 30_Resources/            Reference material and topic folders
├── 40_Archives/             Completed or inactive material
├── _lists/                  Standalone GTD lists
├── _bookmarks/              Nested folders of _links.md bookmark files
└── _launcher/               Groups of _apps.md launcher entries
```

The exact files inside each folder depend on what you add. A project folder might contain `_project.md` for its overview and outcome, a separate note, an `_attachments` folder, and a mind map. Lighthouse keeps related material together so a project still makes sense when you browse it outside the app.

Tasks are ordinary Markdown checkboxes. You can add details on the same line to help Lighthouse sort and filter them:

```markdown
- [ ] Send the project brief to Sam @computer due:2026-12-31 time:15m
```

Recognized details include a GTD context (`@computer`), a due date (`due:2026-12-31`), a defer date (`defer:2026-12-20`), who you're waiting on (`waiting:"Name"`), an estimate (`time:15m`), and an energy level (`energy:low`). They remain readable as ordinary Markdown in other editors.

For more on the folder and file conventions, see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). [docs/GTD-and-PARA.md](docs/GTD-and-PARA.md) explains the two organizing methods.

## Download Lighthouse

You don't need to build Lighthouse yourself to use it. The [GitHub Releases page](https://github.com/MofoMojo/Lighthouse/releases/latest) has the latest version and its prebuilt Windows downloads. As of this README's current release, that's **v1.0.14**.

Choose the download that suits you:

- **Setup.exe** installs Lighthouse on your PC.
- **portable-win-x64.zip** is a self-contained copy you can unzip and run without installing .NET separately.
- **slim-win-x64.zip** is a smaller download, but requires the .NET 8 Desktop Runtime to be installed.

The release page also lists older versions. Use the source instructions below only if you want to build Lighthouse yourself.

## Run Lighthouse

Lighthouse is a WPF desktop application for Windows and targets .NET 8.

### Requirements

- Windows
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Run from source

From the repository root, run:

```powershell
.\run.ps1
```

This builds the app in Debug and launches it. Use `.\run.ps1 -Release` for a Release build. You can also pass a file path to open that file when Lighthouse starts.

Alternatively, build the solution and launch the app with the .NET CLI:

```powershell
dotnet build Lighthouse.sln
dotnet run --project src\Lighthouse.App
```

### Run the tests

```powershell
dotnet test Lighthouse.sln
```

### Package a release

The publishing script runs the tests by default, then builds the selected package:

```powershell
.\publish.ps1                              # Portable, self-contained app
.\publish.ps1 -DeployType Slim             # Smaller app; requires .NET on the target PC
.\publish.ps1 -DeployType Installer        # Windows installer; requires Inno Setup
.\publish.ps1 -DeployType All -Bump Minor  # Build all package types and bump the minor version
```

The script also supports creating a GitHub Release. Be aware that using `-GitHubRelease` commits and pushes release changes as part of that workflow. See `.\publish.ps1 -?` for the available options.

## Contributing

For code changes, build the solution and run the tests. Please also add a concise entry under `[Unreleased]` in [CHANGELOG.md](CHANGELOG.md). If a change affects a vault format or plugin, update the related documentation and the corresponding guide in [skills/](skills).
