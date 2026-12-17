using System.IO;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.Core.Themes;
using Lighthouse.Core.Updates;
using Lighthouse.Core.Vault;
using Lighthouse.Plugin.Bookmarks;
using Lighthouse.Plugin.Launcher;
using Lighthouse.UI;

namespace Lighthouse.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _tempRoot;

    public CoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "lighthouse-tests-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void ParseAndFormatTask_PreservesGtdMetadataAndEmailLinks()
    {
        var md = "## Next Actions\n" +
                 "- [ ] Send Q3 deck to Sarah @computer time:15m energy:low due:2026-12-20 #finance [Q3 Thread](outlook://msg-123)\n";

        var tasks = MarkdownParser.ParseTasks("test.md", md, GtdListKind.NextAction);
        Assert.Single(tasks);

        var t = tasks[0];
        Assert.Equal("Send Q3 deck to Sarah", t.Title);
        Assert.Equal("@computer", t.Context);
        Assert.Equal("15m", t.TimeEstimate);
        Assert.Equal("low", t.Energy);
        Assert.Equal(new DateOnly(2026, 12, 20), t.DueDate);
        Assert.Contains("finance", t.Tags);
        Assert.Single(t.Links);
        Assert.Equal(LinkKind.Email, t.Links[0].Kind);
        Assert.Equal("outlook://msg-123", t.Links[0].Target);

        t.IsCompleted = true;
        t.DoneDate = new DateOnly(2026, 12, 14);
        var formatted = MarkdownParser.FormatTaskLine(t);
        Assert.StartsWith("- [x] Send Q3 deck to Sarah", formatted);
        Assert.Contains("done:2026-12-14", formatted);
        Assert.Contains("[Q3 Thread](outlook://msg-123)", formatted);
    }

    [Fact]
    public void Frontmatter_RoundTrip_PreservesFieldsAndTags()
    {
        var fields = new Dictionary<string, string>
        {
            ["title"] = "Launch Lighthouse",
            ["type"] = "project",
            ["status"] = "active"
        };
        var md = MarkdownParser.WriteFrontmatter(fields, new[] { "gtd", "para" }, "## Outcome Vision\nShip v1.\n");
        var parsed = MarkdownParser.ParseFrontmatter(md);

        Assert.Equal("Launch Lighthouse", parsed.Frontmatter["title"]);
        Assert.Equal("active", parsed.Frontmatter["status"]);
        Assert.Equal(new[] { "gtd", "para" }, parsed.Tags);
        Assert.Contains("Ship v1.", parsed.Body);
    }

    [Fact]
    public void VaultService_QuickCapture_Project_Toggle_Archive_Restore()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings.json");
        var vaultPath = Path.Combine(_tempRoot, "WorkVault");
        var bus = new VaultEventBus();
        using var vault = new VaultService(bus, settingsPath);

        vault.AddVault("Work", vaultPath);
        vault.QuickCapture("Review architecture doc");
        Assert.Single(vault.CurrentSnapshot.InboxItems);

        var proj = vault.CreateProject("Platform Migration", outcome: "Zero downtime", firstNextAction: "Audit cluster @computer");
        Assert.Single(vault.CurrentSnapshot.Projects);
        Assert.Single(proj.Tasks);
        Assert.False(proj.NeedsNextAction);

        // Toggle task -> stamps done:YYYY-MM-DD
        vault.ToggleTask(proj.Tasks[0]);
        var updatedProj = vault.CurrentSnapshot.Projects.Single();
        Assert.Equal(1, updatedProj.CompletedTaskCount);
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today), updatedProj.Tasks[0].DoneDate);
        Assert.True(updatedProj.NeedsNextAction);

        // Archive and restore
        vault.ArchiveItem(updatedProj);
        Assert.Empty(vault.CurrentSnapshot.Projects);
        Assert.Single(vault.CurrentSnapshot.Archives);

        vault.RestoreItem(vault.CurrentSnapshot.Archives.Single());
        Assert.Single(vault.CurrentSnapshot.Projects);
        Assert.Empty(vault.CurrentSnapshot.Archives);

        // Delete permanently
        vault.DeleteItem(vault.CurrentSnapshot.Projects.Single());
        Assert.Empty(vault.CurrentSnapshot.Projects);
    }

    [Fact]
    public void ToggleRecurringTask_SpawnsNextOccurrence()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-rec.json");
        var vaultPath = Path.Combine(_tempRoot, "RecVault");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        vault.AddVault("Personal", vaultPath);

        var area = vault.CreateArea("Health");
        vault.AddTaskToFile(area.FilePath, "Recurring Rituals", new GtdTask
        {
            Title = "Weekly meal prep",
            DueDate = new DateOnly(2026, 12, 14),
            Recurrence = "weekly"
        });

        var task = vault.CurrentSnapshot.Areas.Single().Tasks.Single();
        vault.ToggleTask(task);

        var tasks = vault.CurrentSnapshot.Areas.Single().Tasks;
        Assert.Equal(2, tasks.Count);
        Assert.Single(tasks, t => t.IsCompleted && t.DoneDate.HasValue);
        Assert.Single(tasks, t => !t.IsCompleted && t.DueDate == new DateOnly(2026, 12, 21));
    }

    [Fact]
    public void VaultService_DefaultSingleVault_Rename_And_PluginToggle()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-default.json");
        var vaultPath = Path.Combine(_tempRoot, "MyWork");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        var entry = vault.AddVault("Work", vaultPath);

        vault.RenameVault(entry.Id, "Day Job");
        Assert.Equal("Day Job", vault.ActiveVault.Name);
        Assert.Equal("Day Job", vault.CurrentSnapshot.Config.Name);

        Assert.True(vault.IsPluginEnabled("lighthouse.plugin.mindmapper"));
        vault.SetPluginEnabled("lighthouse.plugin.mindmapper", false);
        Assert.False(vault.IsPluginEnabled("lighthouse.plugin.mindmapper"));
        vault.SetPluginEnabled("lighthouse.plugin.mindmapper", true);
        Assert.True(vault.IsPluginEnabled("lighthouse.plugin.mindmapper"));
    }

    [Fact]
    public void ColorTheoryEngine_And_ThemeStore_GenerateSaveAndDelete()
    {
        var generated = ColorTheoryEngine.Generate(ColorHarmony.Triadic, darkMode: true, baseHueOverride: 210);
        Assert.True(generated.IsDark);
        Assert.StartsWith("#", generated.SurfaceHex);
        Assert.StartsWith("#", generated.AccentHex);
        Assert.Equal(ColorHarmony.Triadic, generated.Harmony);

        var store = new ThemeStore(Path.Combine(_tempRoot, "themes.json"));
        var saved = store.SaveCustomTheme(generated);
        Assert.Contains(store.GetCustomThemes(), t => t.Name == saved.Name);
        Assert.Equal(saved.AccentHex, store.Resolve(saved.Name).AccentHex);

        Assert.True(store.DeleteCustomTheme(saved.Name));
        Assert.Empty(store.GetCustomThemes());
    }

    [Fact]
    public void BookmarkStore_NestedFolders_AddUpdateMoveDelete()
    {
        var vaultRoot = Path.Combine(_tempRoot, "BmVault");
        Directory.CreateDirectory(vaultRoot);

        var rootDir = BookmarkStore.GetBookmarksRoot(vaultRoot);
        var devDir = BookmarkStore.CreateSubfolder(rootDir, "Dev");
        var dotnetDir = BookmarkStore.CreateSubfolder(devDir, "DotNet");

        BookmarkStore.AddBookmark(dotnetDir, "MS Docs", "learn.microsoft.com", "Official .NET docs");

        BookmarkStore.SetFolderMetadata(rootDir, globalViewMode: "list");
        BookmarkStore.SetFolderMetadata(dotnetDir, borderColorHex: "#3B82F6", viewMode: "list", isCollapsed: true, sortOrder: 2);
        var tree = BookmarkStore.LoadTree(vaultRoot);
        Assert.Equal("list", tree.GlobalViewMode);
        Assert.Equal(1, tree.TotalLinkCount);
        var dev = Assert.Single(tree.Subfolders);
        Assert.Equal("Dev", dev.Name);
        var dotnet = Assert.Single(dev.Subfolders);
        Assert.Equal("DotNet", dotnet.Name);
        Assert.Equal("#3B82F6", dotnet.BorderColorHex);
        Assert.Equal("list", dotnet.ViewMode);
        Assert.True(dotnet.IsCollapsed);
        Assert.Equal(2, dotnet.SortOrder);

        var link = Assert.Single(dotnet.Links);
        Assert.Equal("MS Docs", link.Name);
        Assert.Equal("https://learn.microsoft.com", link.Url);
        Assert.Equal("Official .NET docs", link.Description);

        BookmarkStore.MoveBookmark(link, rootDir);
        var afterMove = BookmarkStore.LoadTree(vaultRoot);
        Assert.Single(afterMove.Links);
        Assert.Empty(afterMove.Subfolders[0].Subfolders[0].Links);

        // Move folder OUT of Dev to Root, and cycle-guard self/descendant moves
        var movedOut = BookmarkStore.MoveFolder(dotnetDir, rootDir);
        Assert.NotNull(movedOut);
        var afterFolderMove = BookmarkStore.LoadTree(vaultRoot);
        Assert.Equal(2, afterFolderMove.Subfolders.Count);
        Assert.Null(BookmarkStore.MoveFolder(movedOut!, movedOut!));
    }

    [Fact]
    public void BrowserBookmarkImporter_ParsesChromiumJsonAndHtml_AndDeduplicates()
    {
        var json = """
        {
          "roots": {
            "bookmark_bar": {
              "type": "folder",
              "name": "Bookmarks bar",
              "children": [
                { "type": "url", "name": "GitHub", "url": "https://github.com" },
                {
                  "type": "folder",
                  "name": "Docs",
                  "children": [
                    { "type": "url", "name": "DotNet", "url": "https://learn.microsoft.com" }
                  ]
                }
              ]
            }
          }
        }
        """;

        var parsedJson = BrowserBookmarkImporter.ParseChromiumJson(json);
        Assert.Equal(2, parsedJson.TotalLinks);
        Assert.Equal(1, parsedJson.TotalFolders);

        var vaultRoot = Path.Combine(_tempRoot, "ImpVault");
        var rootDir = BookmarkStore.GetBookmarksRoot(vaultRoot);
        var firstCount = BrowserBookmarkImporter.WriteIntoVault(parsedJson, rootDir);
        Assert.Equal(2, firstCount);

        // Re-importing same bookmarks should skip duplicates
        var secondCount = BrowserBookmarkImporter.WriteIntoVault(parsedJson, rootDir);
        Assert.Equal(0, secondCount);

        var html = "<DL><DT><H3>Reading</H3><DL><DT><A HREF=\"https://news.ycombinator.com\">HN</A></DL></DL>";
        var parsedHtml = BrowserBookmarkImporter.ParseNetscapeHtml(html);
        Assert.Equal(1, parsedHtml.TotalLinks);
        Assert.Equal("Reading", parsedHtml.Subfolders[0].Name);

        // Round-trip export (both HTML and Chromium JSON)
        var loadedTree = BookmarkStore.LoadTree(vaultRoot);
        var exportedHtml = BrowserBookmarkImporter.ExportToNetscapeHtml(loadedTree);
        var reparsedHtml = BrowserBookmarkImporter.ParseNetscapeHtml(exportedHtml);
        Assert.Equal(2, reparsedHtml.TotalLinks);

        var exportedJson = BrowserBookmarkImporter.ExportToChromiumJson(loadedTree);
        var reparsedJson = BrowserBookmarkImporter.ParseChromiumJson(exportedJson);
        Assert.Equal(2, reparsedJson.TotalLinks);
        Assert.Equal(1, reparsedJson.TotalFolders);
    }

    [Fact]
    public void ParaProject_UpdateDetails_SavesAndParsesProblemOverview()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-overview.json");
        var vaultRoot = Path.Combine(_tempRoot, "ParaOverviewVault");
        using var svc = new VaultService(new VaultEventBus(), settingsPath);
        svc.AddVault("Test", vaultRoot);

        var project = svc.CreateProject("Messaging Change", outcome: "Clear notification accountability", firstNextAction: "Draft SLA");
        // Simulate an older project file without "## Overview & Purpose" or "## Status Updates"
        var raw = File.ReadAllText(project.FilePath)
            .Replace("## Overview & Purpose\n\n", "")
            .Replace("## Status Updates\n\n", "");
        File.WriteAllText(project.FilePath, raw);
        svc.RefreshIndex();
        project = svc.CurrentSnapshot.Projects.Single(p => p.Slug == project.Slug);

        svc.UpdateParaItemDetails(
            project,
            newOutcomeOrFocus: "Clear notification accountability",
            newOverview: "Teams currently miss Message Center deadlines before deployment.",
            newStatusNotes: "2026-12-16: Met with PG leads; drafting escalation flow.");

        var updated = svc.CurrentSnapshot.Projects.Single(p => p.Slug == project.Slug);
        Assert.Equal("Teams currently miss Message Center deadlines before deployment.", updated.Overview);
        Assert.Equal("Clear notification accountability", updated.Outcome);
        Assert.Equal("2026-12-16: Met with PG leads; drafting escalation flow.", updated.StatusNotes);
        Assert.Single(updated.Tasks);
    }

    [Fact]
    public void TaskPercentComplete_ParsesClampsAndFormats()
    {
        var parsed = MarkdownParser.ParseTasks("test.md", "- [ ] Draft migration plan @computer pct:65%", GtdListKind.NextAction).Single();
        Assert.Equal(65, parsed.PercentComplete);
        Assert.Equal("Draft migration plan", parsed.Title);
        Assert.Equal("- [ ] Draft migration plan @computer pct:65", MarkdownParser.FormatTaskLine(parsed));

        var clamped = MarkdownParser.ParseTasks("test.md", "- [ ] Finalize deck progress:140", GtdListKind.NextAction).Single();
        Assert.Equal(100, clamped.PercentComplete);
        Assert.Equal("- [ ] Finalize deck pct:100", MarkdownParser.FormatTaskLine(clamped));
    }

    [Fact]
    public void NormalizeLinkInput_UnwrapsMarkdownLinksAndAngleBrackets()
    {
        var (lbl1, url1) = MarkdownParser.NormalizeLinkInput("[Copilot Rebook](https://teams.microsoft.com/l/chat/123)", "");
        Assert.Equal("Copilot Rebook", lbl1);
        Assert.Equal("https://teams.microsoft.com/l/chat/123", url1);

        var (lbl2, url2) = MarkdownParser.NormalizeLinkInput("<https://example.com>", "My Label");
        Assert.Equal("My Label", lbl2);
        Assert.Equal("https://example.com", url2);
    }

    [Fact]
    public void LauncherStore_CreatesParsesMovesAndDeletesAppsAndGroups()
    {
        var vaultRoot = Path.Combine(_tempRoot, "LauncherVault");
        var rootDir = LauncherStore.GetLauncherRoot(vaultRoot);
        var devDir = LauncherStore.EnsureGroupFolder(rootDir, "Dev Tools");

        LauncherStore.AddItem(devDir, new LauncherItem
        {
            Name = "VS Code",
            Target = @"C:\Apps\Code.exe",
            Arguments = "--new-window",
            WorkingDirectory = @"I:\Repos",
            Description = "Editor"
        });
        LauncherStore.AddItem(rootDir, new LauncherItem
        {
            Name = "GitHub",
            Target = "https://github.com"
        });

        var tree = LauncherStore.LoadTree(vaultRoot);
        Assert.Equal(2, tree.TotalItemCount);
        var dev = Assert.Single(tree.Subgroups);
        Assert.Equal("Dev Tools", dev.Name);
        var code = Assert.Single(dev.Items);
        Assert.Equal("VS Code", code.Name);
        Assert.Equal(@"C:\Apps\Code.exe", code.Target);
        Assert.Equal("--new-window", code.Arguments);
        Assert.Equal(@"I:\Repos", code.WorkingDirectory);
        Assert.Equal("Editor", code.Description);

        // Move item to root & delete group
        LauncherStore.MoveItem(code, rootDir);
        var afterMove = LauncherStore.LoadTree(vaultRoot);
        Assert.Equal(2, afterMove.Items.Count);
        Assert.Empty(afterMove.Subgroups[0].Items);

        LauncherStore.DeleteGroup(devDir);
        var afterDelete = LauncherStore.LoadTree(vaultRoot);
        Assert.Empty(afterDelete.Subgroups);
    }

    [Fact]
    public void GitHubReleaseUpdater_ParsesNewerReleaseAndAssets()
    {
        var json = """
        {
          "tag_name": "v1.0.0",
          "name": "Lighthouse v1.0.0",
          "draft": false,
          "html_url": "https://github.com/MofoMojo/Lighthouse/releases/tag/v1.0.0",
          "body": "- New App Launcher",
          "assets": [
            { "name": "Lighthouse-v1.0.0-Setup.exe", "browser_download_url": "https://example.com/Setup.exe" },
            { "name": "Lighthouse-v1.0.0-portable-win-x64.zip", "browser_download_url": "https://example.com/portable.zip" },
            { "name": "Lighthouse-v1.0.0-slim-win-x64.zip", "browser_download_url": "https://example.com/slim.zip" }
          ]
        }
        """;

        var newer = GitHubReleaseUpdater.ParseReleaseJson(json, new Version(0, 1, 9));
        Assert.NotNull(newer);
        Assert.Equal(new Version(1, 0, 0), newer!.Version);
        Assert.Equal("https://example.com/Setup.exe", newer.SetupAssetUrl);
        Assert.Equal("https://example.com/portable.zip", newer.PortableZipUrl);
        Assert.Equal("https://example.com/slim.zip", newer.SlimZipUrl);

        // Same or older version should return null
        Assert.Null(GitHubReleaseUpdater.ParseReleaseJson(json, new Version(1, 0, 0)));
    }

    [Fact]
    public async Task VaultService_SingleInstanceLock_PreventsConcurrentSameWorkspace()
    {
        var vaultPath = Path.Combine(_tempRoot, "LockedVault");
        var settings1 = Path.Combine(_tempRoot, "settings-lock-1.json");
        var settings2 = Path.Combine(_tempRoot, "settings-lock-2.json");

        using var svc1 = new VaultService(new VaultEventBus(), settings1);
        svc1.AddVault("Work", vaultPath);

        using var svc2 = new VaultService(new VaultEventBus(), settings2);
        // Named Windows Mutexes are re-entrant on the same thread; check from a separate thread to simulate another instance
        var lockedOnOtherThread = await Task.Run(() => svc2.IsVaultLockedByAnotherInstance(vaultPath));
        Assert.True(lockedOnOtherThread);

        // After svc1 disposes (releases mutex), svc2 can acquire it
        svc1.Dispose();
        var lockedAfterDispose = await Task.Run(() => svc2.IsVaultLockedByAnotherInstance(vaultPath));
        Assert.False(lockedAfterDispose);
    }

    [Fact]
    public void MarkdownRenderer_ToTsv_ExtractsTablesAndTaskLists()
    {
        var mdTable = """
        | Name | Status | Owner |
        | :--- | :---: | ---: |
        | **API** | `Ready` | [Alex](https://example.com) |
        | Docs | Pending | Sam |
        """;

        var tsv = MarkdownRenderer.ToTsv(mdTable);
        Assert.Equal("Name\tStatus\tOwner\r\nAPI\tReady\tAlex\r\nDocs\tPending\tSam", tsv);

        var mdTasks = """
        - [x] Ship v1
        - [ ] Write guide
        """;
        Assert.Equal("Done\tShip v1\r\nTodo\tWrite guide", MarkdownRenderer.ToTsv(mdTasks));

        var cfHtml = MarkdownRenderer.ToClipboardHtml(mdTable);
        Assert.StartsWith("Version:0.9", cfHtml);
        Assert.Contains("StartFragment:", cfHtml);
        Assert.Contains("<table style=\"border-collapse:collapse;", cfHtml);
        Assert.Contains("<th style=\"border:1px solid #cbd5e1;", cfHtml);
    }

    [Fact]
    public void VaultService_PromoteTaskToProject_TransfersDetailsDueAreaLinksAndDeletesTask()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-promote.json");
        var vaultPath = Path.Combine(_tempRoot, "PromoteVault");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        vault.AddVault("Work", vaultPath);

        var area = vault.CreateArea("Engineering");
        var task = new GtdTask
        {
            Title = "Migrate Auth Service",
            Details = "Current tokens expire inconsistently.",
            DueDate = new DateOnly(2026, 12, 31),
            Links = new List<LinkRef> { new() { Label = "Spec", Target = "https://example.com/spec", Kind = LinkKind.Web } }
        };
        vault.AddTaskToList(GtdListKind.NextAction, task);
        var savedTask = vault.CurrentSnapshot.AllTasks.Single(t => t.Title == "Migrate Auth Service");

        var project = vault.PromoteTaskToProject(
            savedTask,
            savedTask.Title,
            overview: savedTask.Details,
            outcome: "Zero auth errors",
            areaSlug: area.Slug,
            dueDate: savedTask.DueDate,
            firstNextAction: "Audit token TTL");

        Assert.Equal("Migrate Auth Service", project.Title);
        Assert.Equal("Current tokens expire inconsistently.", project.Overview);
        Assert.Equal("Zero auth errors", project.Outcome);
        Assert.Equal(area.Slug, project.AreaSlug);
        Assert.Equal(new DateOnly(2026, 12, 31), project.DueDate);
        Assert.Single(project.Tasks);
        Assert.DoesNotContain(vault.CurrentSnapshot.AllTasks, t => t.Title == "Migrate Auth Service");
        Assert.Contains("https://example.com/spec", File.ReadAllText(project.FilePath));
    }

    [Fact]
    public void VaultService_NestedResourceTopics_CreatesParsesAndMoves()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-res-topics.json");
        var vaultPath = Path.Combine(_tempRoot, "ResTopicsVault");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        vault.AddVault("Work", vaultPath);

        var created = vault.CreateResource("Cloud / Azure / VNet Design", "Hub-and-spoke");
        Assert.Equal("VNet Design", created.Title);
        Assert.Equal("Cloud/Azure", created.TopicPath);

        var moved = vault.MoveResourceToTopic(created, "Networking");
        Assert.NotNull(moved);
        Assert.Equal("Networking", moved!.TopicPath);
    }

    [Fact]
    public void TaskCreatedDate_AutoStampsParsesAndFormats()
    {
        var parsed = MarkdownParser.ParseTasks("test.md", "- [ ] Review PR @computer created:2026-12-10 due:2026-12-20", GtdListKind.NextAction).Single();
        Assert.Equal(new DateOnly(2026, 12, 10), parsed.CreatedDate);
        Assert.Equal(new DateOnly(2026, 12, 20), parsed.DueDate);
        Assert.Equal("- [ ] Review PR @computer due:2026-12-20 created:2026-12-10", MarkdownParser.FormatTaskLine(parsed));

        var settingsPath = Path.Combine(_tempRoot, "settings-task-created.json");
        var vaultPath = Path.Combine(_tempRoot, "TaskCreatedVault");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        vault.AddVault("Work", vaultPath);

        vault.AddTaskToList(GtdListKind.NextAction, new GtdTask { Title = "New Action" });
        var added = vault.CurrentSnapshot.AllTasks.Single(t => t.Title == "New Action");
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today), added.CreatedDate);
    }

    [Fact]
    public void PluginSearchResult_BuildSnippet_ExtractsMatchedExcerpt()
    {
        var text = "First paragraph.\nSecond line mentions Message Center notification deadlines in detail.\nThird line.";
        var snip = PluginSearchResult.BuildSnippet(text, "Message Center", radius: 15);
        Assert.NotNull(snip);
        Assert.Contains("Message Center", snip);
    }

    [Fact]
    public void InboxAndTask_DetailsAndDraftMetadata_PersistCleanly()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-details.json");
        var vaultPath = Path.Combine(_tempRoot, "DetailsVault");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        vault.AddVault("Work", vaultPath);

        vault.QuickCapture("Review vendor proposal");
        var item = Assert.Single(vault.CurrentSnapshot.InboxItems);

        item.Context = "@computer";
        item.DueDate = new DateOnly(2026, 12, 22);
        item.TimeEstimate = "30m";
        item.Energy = "high";
        item.Details = "Compare pricing tiers\nCheck SLA clauses";
        vault.UpdateInboxItem(item);

        var reloaded = Assert.Single(vault.CurrentSnapshot.InboxItems);
        Assert.Equal("@computer", reloaded.Context);
        Assert.Equal(new DateOnly(2026, 12, 22), reloaded.DueDate);
        Assert.Equal("30m", reloaded.TimeEstimate);
        Assert.Equal("high", reloaded.Energy);
        Assert.Equal("Compare pricing tiers\nCheck SLA clauses", reloaded.Details);
        Assert.Equal(2, reloaded.DetailsLineCount);

        // Move to Next Actions preserving details
        vault.AddTaskToList(GtdListKind.NextAction, new GtdTask
        {
            Title = reloaded.Text,
            Details = reloaded.Details,
            Context = reloaded.Context,
            DueDate = reloaded.DueDate,
            TimeEstimate = reloaded.TimeEstimate,
            Energy = reloaded.Energy
        });
        vault.RemoveInboxItem(reloaded);

        Assert.Empty(vault.CurrentSnapshot.InboxItems);
        var nextTask = Assert.Single(vault.CurrentSnapshot.AllTasks);
        Assert.Equal("Compare pricing tiers\nCheck SLA clauses", nextTask.Details);

        // Update PARA project inline details without clobbering tasks
        var area = vault.CreateArea("Engineering");
        var proj = vault.CreateProject("Ship v2", firstNextAction: "Tag release @computer");
        vault.UpdateParaItemDetails(
            proj,
            newStatus: "on-hold",
            newAreaSlug: area.Slug,
            newDueDate: new DateOnly(2027, 1, 15),
            updateDueDate: true,
            newOutcomeOrFocus: "v2.0 live with passing tests and release notes.");

        var updatedProj = Assert.Single(vault.CurrentSnapshot.Projects);
        Assert.Equal("on-hold", updatedProj.Status);
        Assert.Equal(area.Slug, updatedProj.AreaSlug);
        Assert.Equal(new DateOnly(2027, 1, 15), updatedProj.DueDate);
        Assert.Equal("v2.0 live with passing tests and release notes.", updatedProj.Outcome);
        Assert.Single(updatedProj.Tasks);

        // Rename Area -> renames folder, updates frontmatter, and updates linked Project's area slug!
        var renamedArea = vault.RenameParaItem(area, "Knowledge Lead");
        Assert.NotNull(renamedArea);
        Assert.Equal("Knowledge Lead", renamedArea!.Title);
        Assert.Equal("knowledge-lead", renamedArea.Slug);
        Assert.True(Directory.Exists(renamedArea.FolderPath));
        Assert.Equal("knowledge-lead", vault.CurrentSnapshot.Projects.Single().AreaSlug);
    }

    [Fact]
    public void HtmlToMarkdownConverter_ConvertsRichLinksAndLists()
    {
        var cfHtml = """
        Version:0.9
        <html><body><!--StartFragment-->
        <p>Please check the <a href="https://portal.azure.com/rg?a=1&amp;b=2"><b>Azure Portal</b></a> before Friday.</p>
        <ul><li>Review <a href="https://github.com/pulls">Open PRs</a></li><li>Confirm SLA</li></ul>
        <!--EndFragment--></body></html>
        """;

        var md = HtmlToMarkdownConverter.TryConvertClipboardHtml(cfHtml);
        Assert.NotNull(md);
        Assert.Contains("[Azure Portal](https://portal.azure.com/rg?a=1&b=2)", md);
        Assert.Contains("- Review [Open PRs](https://github.com/pulls)", md);
        Assert.Contains("- Confirm SLA", md);

        // Plain HTML without links or lists should return null (leave normal plain-text paste alone)
        Assert.Null(HtmlToMarkdownConverter.TryConvertClipboardHtml("<html><body><!--StartFragment--><p>Just plain text</p><!--EndFragment--></body></html>"));
    }

    [Fact]
    public void VaultService_UndoLastAction_RestoresDeletedTaskAndProject()
    {
        var settingsPath = Path.Combine(_tempRoot, "settings-undo.json");
        var vaultPath = Path.Combine(_tempRoot, "UndoVault");
        using var vault = new VaultService(new VaultEventBus(), settingsPath);
        vault.AddVault("Work", vaultPath);

        var proj = vault.CreateProject("Alpha Launch", firstNextAction: "Prepare checklist @computer");
        Assert.Single(vault.CurrentSnapshot.Projects);

        // Delete the task, then undo
        var task = Assert.Single(proj.Tasks);
        vault.DeleteTask(task);
        Assert.Empty(vault.CurrentSnapshot.Projects.Single().Tasks);
        Assert.True(vault.CanUndo);

        Assert.True(vault.UndoLastAction());
        Assert.Single(vault.CurrentSnapshot.Projects.Single().Tasks);

        // Delete the whole project, then undo
        vault.DeleteItem(vault.CurrentSnapshot.Projects.Single());
        Assert.Empty(vault.CurrentSnapshot.Projects);
        Assert.True(vault.UndoLastAction());
        Assert.Single(vault.CurrentSnapshot.Projects);
        Assert.Equal("Alpha Launch", vault.CurrentSnapshot.Projects.Single().Title);

        // Move a standalone Next Action into an Area, then Undo
        var area = vault.CreateArea("Knowledge Lead");
        vault.AddTaskToList(GtdListKind.NextAction, new GtdTask { Title = "Audit stale wiki docs", Context = "@work" });
        var standalone = vault.CurrentSnapshot.AllTasks.Single(t => t.Title == "Audit stale wiki docs");
        vault.MoveTaskToFile(standalone, area.FilePath, "Next Actions");
        Assert.Single(vault.CurrentSnapshot.Areas.Single().Tasks, t => t.Title == "Audit stale wiki docs");

        Assert.True(vault.UndoLastAction());
        Assert.Empty(vault.CurrentSnapshot.Areas.Single().Tasks);

        // Delete a .mmap file with Undo
        var mapPath = Path.Combine(area.FolderPath, "brainstorm.mmap");
        File.WriteAllText(mapPath, "{}");
        vault.RefreshIndex();
        Assert.Single(vault.CurrentSnapshot.MindMapFiles);
        vault.DeleteFileWithUndo(mapPath, "brainstorm.mmap");
        Assert.Empty(vault.CurrentSnapshot.MindMapFiles);
        Assert.True(vault.UndoLastAction());
        Assert.Single(vault.CurrentSnapshot.MindMapFiles);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }
}
