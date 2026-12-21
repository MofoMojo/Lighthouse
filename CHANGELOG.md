# Changelog

All notable changes to **Lighthouse** are documented in this file.

## [Unreleased]

## [1.0.15] — 2026-12-21

### Added
- **Project `README.md`**: Reworked the README to explain the app, vault layout, and plugins; added the latest-release link and notes on the prebuilt Windows downloads.
- **PARA Explorer Projects Grouped by Area**: The **Projects** list now groups cards under a top-level **🌱 Area** heading (with a **No Area** group for unassigned projects), sorted alphabetically with "No Area" last; group headings are clickable and jump to that Area. Added an **Area filter pill bar** (**All Areas**, each Area with a project count, and **No Area**) above the Projects list, mirroring the existing Resources topic filter.
- **Rename Notes on Projects & Areas**: The **Note Title** field in the Note editor (`ShowMarkdownNoteDialog`) is no longer read-only. Renaming a tracked note (one linked under a Project/Area's `## Notes & Links`) updates its link label via the new `VaultService.RenameNoteLink`, while renaming an untracked note attachment renames its underlying `.md` file via the new `VaultService.RenameNoteFile`.

## [1.0.14] — 2026-12-17

### Fixed
- **Deep-Link Selection & Scroll from Global Search**: Double-clicking or pressing Enter on a search result now selects, highlights, and scrolls directly to the exact Project/Area/Resource/Archive (`ParaExplorerView.SelectFile`), Task (`TaskListView` / `WorkLogView`), or Inbox item (`InboxView`), rather than just opening the top-level view.

## [1.0.13] — 2026-12-17

### Changed
- **Contextual Save Buttons Across PARA & GTD Inbox**: Save buttons (**💾 Save Details**, **💾 Save Notes**, **💾 Save Markdown**, **💾 Save Note** on existing notes, and **💾 Save Changes (Keep in Inbox)**) are now hidden when content matches what is already saved, appearing only when there are unsaved changes or new unsaved content.

### Added
- **Plugin-Aware Global Full-Text Search (`Ctrl+F` / `🔍 Search`) & PARA Filter**:
  - Added `PluginSearchProvider`, `PluginSearchResult`, `RegisterSearchProvider`, and `SearchAll` to `IPluginHost` / `PluginHost` so only currently enabled plugins contribute search results.
  - Added search providers in **GTD** (Inbox, Tasks, Details, Links), **PARA** (Projects, Areas, Resources, Archives, Overview/Outcome/Status, and attached `.md` notes), **Bookmarks**, **App Launcher**, and **MindMapper**.
  - Added **`🔍 Search` (`Ctrl+F`)** in the top bar with category filter pills, matched text snippets, and click-to-navigate; also added a `Filter items or text...` box in **PARA Explorer** and included task `Details` in **TaskListView** filtering.

## [1.0.12] — 2026-12-17

### Added
- **Create Dates & Multi-Field Asc/Desc Sorting Across All Views**:
  - **Task/Action `created:YYYY-MM-DD` Support**: Added `CreatedDate` to `GtdTask` (auto-stamped when adding tasks, parsed/formatted in `MarkdownParser`, shown as `🗓 Created YYYY-MM-DD` pills on task cards, and editable via the **Created Date** picker in **Edit Task (`✎`)**).
  - **Project & Resource `CreatedDate` Editing**: Added an editable **Created Date** picker on PARA Project cards, `created:` parsing on Resources, and `🗓 Created YYYY-MM-DD` pills on PARA cards.
  - **Asc/Desc Sort Bars Everywhere (`UiKit.SortBar`)**: Added sort field + **`↑ Asc` / `↓ Desc`** controls to **Next Actions**, **Waiting For**, **Calendar & Tickler**, **Someday / Maybe**, **Inbox**, **Work Log**, the **PARA Explorer** list (Projects, Areas, Resources, Archives), and **Tasks** inside PARA Project/Area detail cards (sorting by Create Date, Due Date, Done/Capture Date, Title, Project, % Complete, Last Modified, or Open Tasks).

## [1.0.11] — 2026-12-16

### Added
- **Nested Resource Topic Subfolders (`30_Resources/<Topic>/`)**: Create Resources directly in topic subfolders via `Topic / Resource Title` (or move existing Resources using the **Topic / Subfolder** picker on the Resource card), filter by topic pills, and see `📁 <Topic>` badges in the Resource list.
- **Unsaved Changes Confirmation Guard (`ParaExplorerView` + `MainWindow`)**:

### Fixed
- **Area Linked Project Count Pill (`📁 N project(s)`)**: Area cards in the left-hand PARA Explorer list now show **`📁 <N> project(s)`** for linked Projects (and only show task counts when the Area itself has direct tasks).
- **PARA Tab & Sidebar Selection Sync**: Clicking the horizontal **Areas / Projects / Resources / Archives** tabs (or a Project pill inside an Area) now navigates through the shell so the left-hand sidebar highlight stays in sync. Switching PARA items, categories, raw Markdown view, or sidebar tabs while a Project, Area, or Resource has unsaved edits now prompts to confirm discarding changes before leaving (and **Resource Notes** now uses the same dirty-aware **💾 Save Notes** dimming).

## [1.0.10] — 2026-12-16

### Added
- **Promote Any Task to a PARA Project (`📁 Promote to Project…`)**: Added **`📁 Promote to Project…`** in **Edit Task (`✎`)** (and upgraded **Someday / Maybe**'s promote button) to convert any task into a PARA Project while carrying over its Title, Details → Overview & Purpose, Target Due Date, Parent Area, and Links, removing the original task, and opening the new project.

## [1.0.9] — 2026-12-16

### Added
- **Rich Copy Menu on Markdown Fields (`📋 Copy ▾`)**: Replaced `📋 Copy TSV` with a **`📋 Copy ▾`** pull-out menu (and right-click context menu) offering **Copy Formatted (Teams / Outlook / Word)** via styled `CF_HTML`, **Copy as TSV (Excel / Sheets)**, and **Copy Raw Markdown**.

## [1.0.8] — 2026-12-16

### Added
- **Copy Markdown Preview as TSV (`MarkdownRenderer.ToTsv`)**: Added `Markdig`-based TSV extraction for tables and task/bullet lists.

### Fixed
- **Wrapped Pill Vertical Spacing (`UiKit.Pill` & Task Links)**: Updated default pill and task link margins from `(0, 0, 6, 0)` to `(0, 0, 6, 6)` so wrapped rows in narrower windows (e.g., PARA Project cards and task metadata) have equal vertical and horizontal spacing.
- **Direct Website Favicon Fallback (`LauncherIconCache`)**: Reuses `_bookmarks/.favicons/` and tries direct `<origin>/favicon.ico` before Google S2, validating image decoding before caching.

### Changed
- **Wrapped Multi-Line Labels in App Launcher Icon Grid**: Icon grid tiles in `LauncherView` now wrap long app/shortcut names onto multiple lines (`TextWrapping.Wrap`, top-aligned) instead of truncating with ellipsis.

## [1.0.7] — 2026-12-16

### Added
- **Add URLs & Bookmarks to App Launcher**:
  - **URL Support & Favicons in App Launcher**: Enhanced `LauncherView` to auto-prepend `https://` for bare domains (e.g. `github.com`), accept browser URL drags (`UniformResourceLocator`), and display cached website favicons (`_launcher/_favicons/`, reusing `_bookmarks/.favicons/` or fetching direct `/favicon.ico` + Google S2 fallback).
  - **Bookmark → App Launcher (`🚀 Add to App Launcher`)**: Right-clicking any bookmark in **Bookmarks** now offers **`🚀 Add to App Launcher`** when the App Launcher plugin is enabled (with a group picker when Launcher groups exist).

## [1.0.6] — 2026-12-16

### Fixed
- **App Launcher Icon Extraction (`LauncherIconCache`)**: Replaced `ExtractAssociatedIcon(string)` with `SHGetFileInfo` (`SHGFI_ICON | SHGFI_LARGEICON`) plus quote-stripping and `PATH` resolution so `.exe`, `.lnk`, and bare command names reliably display their native Windows icons.

## [1.0.5] — 2026-12-16

### Added
- **Resizable & Persistent Notes Window**: The PARA Markdown Notes dialog is now resizable from any edge or corner and remembers its dimensions across invocations and restarts (`AppSettings.NoteDialogWidth` / `NoteDialogHeight`).

### Fixed
- **Detached Updater Helper & Explicit Vault Mutex Release**: Updated [GitHubReleaseUpdater.cs](I:/Repos/Lighthouse/src/Lighthouse.Core/Updates/GitHubReleaseUpdater.cs) to launch the update helper with `UseShellExecute = true` from `%TEMP%` (with handle-release delay and `%TEMP%\lighthouse-last-update.log`), and disposed `VaultService` on `Application.Exit` in [App.xaml.cs](I:/Repos/Lighthouse/src/Lighthouse.App/App.xaml.cs) so `Lighthouse.exe` relaunches cleanly after upgrading.

## [1.0.4] — 2026-12-16

### Added
- **Rendered Markdown Preview with `Markdig` (`MarkdownRenderer`)**: Added `Markdig`-powered Markdown rendering (headings, bold/italic/strikethrough, tables, task lists, code blocks, blockquotes, and clickable links) with a **`👁 Preview` / `✎ Edit`** toggle on PARA **Notes**, **Overview & Purpose**, **Outcome Vision**, **Status**, and **Resource Notes** (populated notes/fields open in Preview by default without losing unsaved edits on toggle).

### Changed
- **Dedicated `NOTES` Section on PARA Projects & Areas**: Moved **`＋ Note`** out of the link input row into its own **`NOTES`** section header (with `📝` note pills grouped cleanly beneath it) above `EMAILS, LINKS & ATTACHMENTS`.

## [1.0.2] — 2026-12-16

### Added
- **Multiple Titled Markdown Notes on PARA Projects & Areas (`＋ Note`)**: Added a **`＋ Note`** button under **Emails, Links & Attachments** on PARA cards to create multiple titled `.md` notes inside `_attachments/`, and clicking any **`📝 <Note>`** pill opens a themed inline Markdown editor/viewer (with **Save**, **VS Code**, and **Delete** with Undo).
- **`Ongoing` Badge for Undated PARA Projects**: Projects without a target due date now display a **`📅 Ongoing`** pill in the left-hand PARA Explorer list.
- **Visible App Version Indicator**: Added the running `v<version>` label next to the **Lighthouse** wordmark in the top bar and at the bottom of the **`☰` menu**.

### Fixed
- **Guaranteed Relaunch After In-App `Setup.exe` Upgrade (`GitHubReleaseUpdater`)**: Updated the Inno Setup upgrade path to wait for the current process to exit, run `Setup.exe /SILENT /CLOSEAPPLICATIONS /NORESTART -Wait`, and relaunch `Lighthouse.exe` automatically (matching the Portable/Slim `.zip` updater).
- **Release Notes Fallback on Minor/Major Bumps (`publish.ps1`)**: When publishing a release without a matching `## [<ver>]` section in `CHANGELOG.md`, `publish.ps1` now generates notes from commits since the previous tag or falls back to the latest populated changelog section instead of posting a bare `compare/...` link.

## [0.1.10] — 2026-12-16

### Added
- **Single-Instance Workspace Lock (`VaultService` + Startup Dialog)**: Prevents two copies of Lighthouse from opening the same workspace simultaneously via a per-vault `Mutex`. If a workspace is already open in another window, a themed dialog lets you select an inactive workspace, create a new workspace, or exit (and the `☰` vault switcher marks active external workspaces as `🔒 (In Use)`).
- **In-App Update Checker & One-Click Upgrader (`GitHubReleaseUpdater`)**: Silently checks GitHub Releases on startup (and on-demand via **`☰` → `🔄 Check for Updates…`** or Command Palette), displays a toast with an **`⬆ Upgrade`** button and release notes dialog, and automatically downloads and launches either the silent Inno Setup upgrade (`Setup.exe`) or the Portable/Slim `.zip` swapper.
- **App Launcher Plugin (`Lighthouse.Plugin.Launcher`)**: Added a Markdown-backed quick-launch board (`_launcher/**/_apps.md`) supporting local applications (`.exe`, `.bat`, `.ps1`), Windows shortcuts (`.lnk`, automatically resolving target, arguments, working directory, and native Windows icons), internet shortcuts (`.url`), folders, and URLs — with Explorer/browser drag-and-drop, manual **Browse…** / URL entry, group capsules, Grid/List views, search, and `ThemedOverflowMenu` controls.

### Changed
- **Dirty-Aware `Save Details` Button in PARA**: **💾 Save Details** on Project/Area detail cards is now dimmed (`0.42` opacity, disabled) whenever all fields match the saved file, lighting up only when there are unsaved changes.
- **PARA Project `Status` Label**: Renamed the **Status Updates** field label on PARA Project detail cards to **Status**.

### Fixed
- **PARA Detail Drafts Reset by OneDrive Sync**: In-progress edits on PARA Project/Area detail cards (such as selecting **Parent Area** right after creating a project) are now preserved across background `FileSystemWatcher` / OneDrive sync refreshes until you click **💾 Save Details** or switch items.
- **Markdown-Formatted Links Failing to Open (`[Label](url)`)**: Pasting rich hyperlinks (e.g. from Teams/Outlook/Edge) into URL fields now unwraps `[Label](url)` into a clean URL and auto-fills the label when blank (`MarkdownParser.NormalizeLinkInput`), and `PluginHost.OpenLink` unwraps any previously saved `[Label](url)` targets before launching.

## [0.1.9] — 2026-12-16

### Added
- **Old Release Cleanup Script (`cleanup-releases.ps1`)**: Added a standalone PowerShell script to prune old local `dist\` artifacts and old GitHub Releases/tags while keeping the latest N versions (`-Keep`, `-LocalOnly`, `-GitHubOnly`, `-KeepTags`, `-WhatIf`).
- **Task Percent Complete (`pct:<0-100>`)**: Added `PercentComplete` to GTD tasks (`pct:60` / `pct:60%` / `progress:60` in Markdown), a color-coded **`📊 60%`** badge on task cards, and an editable **Progress %** selector (`0%–100%` or custom value) in the **Edit Task (`✎`)** dialog.
- **PARA Project `Overview & Purpose` & `Status Updates` Sections**: Added **Overview & Purpose** (`## Overview & Purpose` in `_project.md`) above **Outcome Vision (What Success Looks Like)** and **Status Updates** (`## Status Updates`) below it on PARA Project detail cards, with **💾 Save Details** aligned to the right.

### Changed
- **Single-Command Git Commit, Push & Release (`publish.ps1`)**: Passing `-GitHubRelease` (or `-CommitAndPush`) now automatically stages, commits (`Release v<ver>`), and pushes to `origin` after tests and builds succeed and before creating the GitHub Release, so `v<ver>` tags the exact release commit (pass `-SkipGit` to opt out).

## [0.1.8] — 2026-12-16

### Changed
- **Consolidated Overflow / Pull-Out Menus (`ThemedOverflowMenu`)**: Added a reusable themed pull-out menu in `Lighthouse.UI` and replaced crowded inline action bars across Bookmarks and PARA so titles and breadcrumbs are no longer cut off:
  - **Bookmarks Capsule Headers**: Reduced from 9 inline buttons to **`＋`** and **`⋯`**, moving Grid/List toggle, Board Span (`1×/2×/3×`), Inner Columns (`Auto / 2–6`), Border Color, New Subfolder, Move Up / Move to Folder, Rename, and Delete into the `⋯` pull-out menu (and ensured long folder titles trim cleanly with ellipsis).
  - **Bookmarks Page Header & Layout Bar**: Consolidated `＋ Folder`, `⬇ Import`, and `⬆ Export` into a `⋯` menu next to `＋ Link`, and consolidated `Collapse All`, `Expand All`, `View Mode`, and `Board Columns` into a single `⚙ Layout ▾` pull-out menu so breadcrumbs have full width.
  - **PARA Detail Cards**: Kept the primary 1–2 actions inline and grouped `✎ Rename…`, `Open in VS Code`, `Archive`, and `Delete` into a `⋯` pull-out menu.
- **Redesigned Application Icon (`Assets/Lighthouse.ico`)**: Replaced the old flat geometric icon with a detailed, multi-resolution (`16–256px`) coastal lighthouse featuring a cylindrical shaded red-and-white tower, rocky headland and ocean base, gallery catwalk, glass lantern room with mullions, domed cupola with spire, and soft translucent sweeping light beams.

## [0.1.7] — 2026-12-15

### Added
- **Drag Bookmark Folders Into & Out of Folders**: Dragging a bookmark folder onto the **middle 50%** of another capsule (or onto a subfolder chip) nests it inside that folder (cycle-safe); top/bottom 25% shows the insertion bar for before/after reordering. Move folders **out** effortlessly by dropping onto the open board background, onto a parent Breadcrumb, clicking **`↖`** on a nested capsule header, or right-clicking any subfolder chip (**↖ Move Out to Parent** / **📁 Move to Folder…**).

### Fixed
- **Explicit Starter Seeding in Non-Empty Vaults**: `Seed Starter Examples…` now restores any missing starter items (`Core Responsibilities` area, `Set Up Lighthouse Workflow` project, and starter Inbox items) even when other projects already exist in `10_Projects/`, without duplicating existing starter entries.

## [0.1.6] — 2026-12-15

### Changed
- **Impact-Aware Delete Confirmations**: Deleting a PARA Project, Area, Resource, or Bookmark Folder now displays a clear breakdown of everything affected (open/completed tasks, mind maps, attachments, nested subfolders, and any linked Projects that will become unlinked when deleting an Area).
- **PARA Detail Card Header Layout**: Moved the action buttons (`New Mind Map`, `Rename`, `Edit Markdown`, `VS Code`, `Archive`, `Delete`) onto their own row directly below the title and file path so long Area, Project, and Resource names display cleanly on a single line.
- **Top Bar & Starter Seeding Polish**: Replaced the tiny `⌘` Command Palette icon with a clear **`🔍 Commands`** button, and added a themed confirmation dialog before **Seed Starter Examples** runs to prevent accidental seeding.
- **Dynamic `@Context` Discovery & Active-Only Filter Pills**: **⚡ Next Actions** now displays only `@context` filter pills that actually have open tasks (with live task counts, auto-resetting to `All` when empty), dropdowns auto-discover any custom `@context` typed on tasks or inbox items, and **`☰` → `🏷 Manage @Contexts…`** lets you edit your vault's saved default contexts directly in the UI.
- **PARA Hierarchy Ordering (`Areas → Projects`)**: Listed **🌱 Areas** above **📁 Projects** in the sidebar and PARA Explorer tabs, and added a clickable **Projects in this Area** section on each Area's detail card for direct hierarchy drill-down.

### Added
- **Bookmarks Collapse All / Expand All**: Added **`▸ Collapse All`** and **`▾ Expand All`** buttons to the Bookmarks bar, persisting `collapsed:` across all folders in `_bookmarks/**/_links.md`.
- **Rename PARA Areas, Projects & Resources (`✎ Rename`)**: Added a `✎ Rename` button on PARA detail cards that updates the Markdown `title:` frontmatter, safely renames the backing folder or `.md` file to match the new slug, and automatically updates `area:` references in any linked Projects when an Area is renamed.
- **Delete Mind Maps (with Confirmation & Undo)**: Added a `✕` delete button next to each linked mind map on PARA Project/Area cards and a **🗑 Delete** button in MindMapper's toolbar, backed by `VaultService.DeleteFileWithUndo`.
- **Assign / Move Tasks to PARA Areas or Projects**: When the PARA plugin is enabled, both the **Edit Task (`✎`)** dialog and **GTD Clarify Wizard** let you associate or move any task directly into a **🌱 Area** (no Project required), a **📁 Project**, or `(Standalone List)` with full Undo support, and Area-linked tasks now display a `🌱 Area` badge in Next Actions.
- **Directional Drop Insertion Bars for Bookmark Folders**: Dragging a bookmark folder capsule now dims the dragged capsule and displays a bold top or bottom accent insertion bar on target capsules to show exact **before / after** placement (distinct from the full-border glow when dropping an individual link inside a folder).
- **Persistent Global Bookmark View Mode (`global_view`)**: Selecting **`⊞ All Grid`**, **`☰ All List`**, or **`⚙ Per-Folder`** in Bookmarks now persists in `_bookmarks/_links.md` frontmatter so forcing all folders to Grid or List sticks across view switches and restarts.

## [0.1.5] — 2026-12-15

### Fixed
- **UI Hardlock / Deadlock on File Saves & Bookmark Collapses**: Fixed a classic lock-ordering deadlock where `VaultService.RefreshIndex()` published `VaultChanged` while still holding `_syncLock` and UI views handled it with blocking `Dispatcher.Invoke(...)`. Now `_syncLock` is released before publishing events and all 14 UI event handlers across the shell and plugins use non-blocking `Dispatcher.BeginInvoke(...)`.
- **Crash on Deleting/Archiving Folders in OneDrive Vaults**: Paused `FileSystemWatcher` during mutations and added retry-with-backoff `SafeDeleteDirectory` / `SafeMoveDirectory` in `VaultService` and `BookmarkStore` (plus a global `DispatcherUnhandledException` guard) so transient OneDrive/Windows file locks never crash Lighthouse.

### Added
- **Editable Task Links & Emails**: The shared **Edit Task (`✎`)** dialog now displays all links attached to a task with editable **Label** and **URL** fields, per-link remove (`✕`), and a **＋ Add Link** button to attach additional web, email (`outlook://`), or file links.
- **Smart Rich-Text Paste (`SmartMarkdownPaste`) & Clickable Detail Links**: Pasting rich HTML from browsers, Outlook, Teams, or Word into any Lighthouse input automatically converts `<a href="...">` hyperlinks and bullet lists into clean Markdown `[Label](url)` (hold `Shift` for plain text), and `[Label](url)` links inside task details render as clickable links on task cards.
- **Vault-Level Undo (`Ctrl+Z` + Toast `↶ Undo`)**: Added a 25-step file-snapshot undo stack in `VaultService` covering task edits/toggles/deletes, inbox capture/clarify (coalesced into a single undo step), and PARA updates/archive/restore/delete — accessible via the inline **`↶ Undo`** toast button, `Ctrl+Z`, `☰` Menu, and `Ctrl+K` Command Palette.
- **Multi-resolution Application & Installer Icon**: Generated `Assets/Lighthouse.ico` (`16–256px`) and wired it into `Lighthouse.exe` and Inno Setup (`installer/Lighthouse.iss`).
- **Inline Visual PARA Editing**: Edit Project Target Due Date (`DatePicker`), Parent Area, Status, Outcome Vision, Area Standards & Focus, and Resource Notes directly in the visual card without touching raw Markdown.
- **Full Task Editing (`✎`)**: Click `✎` on any task row across GTD and PARA views to edit Title, Details/Context Notes, Due Date (`DatePicker`), Defer/Tickler Date (`DatePicker`), `@Context`, Time, Energy, Waiting On, and Recurrence in a themed modal dialog.
- **GTD Clarify Wizard Improvements**: Added WPF `DatePicker` for Due Date, multi-line `Details / Context Notes` (persisted as indented `  > ` Markdown lines), and explicit **💾 Save Changes (Keep in Inbox)** draft persistence.
- **AI Skills (`skills/`)**: Created modular `SKILL.md` guides for GTD, PARA, Bookmarks, MindMapper, and Themes in `Documents\Lighthouse\skills\` and `skills/`.
- **GitHub Release Publishing & Automatic Changelog Stamping**: Added opt-in `-GitHubRelease` (plus `-Draft` and `-Prerelease`) to `publish.ps1`, which now also automatically promotes `## [Unreleased]` in `CHANGELOG.md` to `## [<version>] — <date>` on version bumps and uses that exact section as the GitHub Release notes.
- **`.gitignore`**: Added `.NET` / WPF `.gitignore` and untracked previously committed `bin/` and `obj/` build outputs.

## [0.1.2] — 2026-12-15

### Added
- **Bookmarks Capsule Board (`Lighthouse.Plugin.Bookmarks`)**:
  - Rowless responsive **Masonry layout** (`MasonryPanel`) with `Auto` or `1–6` board columns, per-capsule column spans (`↔1×/2×/3×`), and per-capsule inner columns (`▦A / ▦2–6`).
  - Color-coded capsule borders (via shared `ColorPickerPopup`), per-capsule & global **Icon Grid / Compact List** switching, async locally cached website favicons, compact clickable subfolder chips with drill-down breadcrumbs, collapse/expand (`▾`/`▸`), and drag-and-drop for both bookmark links and folder capsules.
  - **Two-way Browser Import & Export** supporting Edge, Chrome, Brave, Vivaldi, Opera Chromium JSON (with path confirmation and automatic `.bak` backups on export) and universal Netscape `.html`.
- **Clean `☰` Hamburger Menu**: Moved Vault Switcher, Rename Vault, Add Vault, Open in VS Code, Refresh, Seed Starter, Theme toggle, Theme Studio, and Plugins into a sleek themed floating menu.
- **Taskbar-Safe Maximize & Zero WinForms Dialogs**: Added `WM_GETMINMAXINFO` work-area maximize handling and replaced all `MessageBox.Show` / standard dialogs with frameless themed WPF modals (`ThemedDialog`).

## [0.1.0] — 2026-12-14

### Added
- **Core Platform (`Lighthouse.Core` & `Lighthouse.UI`)**: Multi-vault Markdown + YAML frontmatter engine (`settings.json` stored in `Documents\Lighthouse\`), live `FileSystemWatcher` sync, decoupled plugin host with live enable/disable toggles and external DLL discovery (`plugins/`).
- **GTD Plugin (`Lighthouse.Plugin.Gtd`)**: Inbox & Clarify Wizard, Next Actions (`@context`/Energy filters), Waiting For, Calendar & Tickler, Someday/Maybe, Completed Work Log (`done:YYYY-MM-DD` + Markdown standup export), and Weekly Review.
- **PARA Plugin (`Lighthouse.Plugin.Para`)**: Projects (10–15 active target + `⚠ Needs Next Action` badges), Areas, Resources, Archives, drag-and-drop `.msg`/`.eml`/file attachments, and Archive/Restore/Delete.
- **MindMapper Plugin (`lighthouse.plugin.MindMapper`)**: Ported vector MindMapper canvas as a first-class plugin with `.mmap` file handling, cross-plugin *New Mind Map* actions on PARA Projects/Areas, and GTD Inbox / Next Action promotion.
- **Theme Studio Plugin (`Lighthouse.Plugin.Themes`)**: Frameless `WindowChrome` themed top bar, 8 curated palettes, 60-30-10 Color Theory Harmony generator, harmony-constrained randomization, and click-to-customize HSL color picker saved to `themes.json`.
- **Build & Packaging (`run.ps1`, `publish.ps1`, `installer/Lighthouse.iss`)**: Single-file Portable, Slim, and Inno Setup 6 Windows Installer targets with automatic versioning.
