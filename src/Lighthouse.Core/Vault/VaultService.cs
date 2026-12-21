using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;

namespace Lighthouse.Core.Vault;

public sealed class VaultService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _settingsPath;
    private readonly IVaultEventBus _eventBus;
    private readonly object _syncLock = new();
    private readonly LinkedList<VaultUndoEntry> _undoStack = new();
    private const int MaxUndoDepth = 25;
    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;
    private bool _suppressWatcher;
    private Mutex? _activeVaultMutex;
    private string? _lockedVaultPath;

    private sealed class VaultUndoEntry
    {
        public string Description { get; set; } = string.Empty;
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
        // FilePath -> original bytes (null means the file did not exist before the action)
        public Dictionary<string, byte[]?> FileSnapshots { get; } = new(StringComparer.OrdinalIgnoreCase);
        // Optional directories to remove on undo if they were newly created
        public List<string> DirectoriesToRemoveOnUndo { get; } = new();
    }

    public AppSettings Settings { get; private set; } = new();
    public VaultEntry ActiveVault { get; private set; } = new();
    public VaultSnapshot CurrentSnapshot { get; private set; } = new();
    public bool CanUndo => _undoStack.Count > 0;
    public string? LastUndoDescription => _undoStack.Last?.Value.Description;

    public VaultService(IVaultEventBus eventBus, string? settingsPathOverride = null)
    {
        _eventBus = eventBus;
        _settingsPath = settingsPathOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Lighthouse",
            "settings.json");
    }

    public void Initialize() => InitializeWithLockCheck(null);

    public bool InitializeWithLockCheck(Func<VaultEntry, VaultEntry?>? onVaultLocked)
    {
        LoadSettings();
        if (Settings.Vaults.Count == 0)
        {
            var baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Lighthouse");

            var work = new VaultEntry
            {
                Name = "Work",
                RootPath = Path.Combine(baseDir, "Work"),
                AccentHex = "#4F46E5"
            };

            Settings.Vaults.Add(work);
            Settings.ActiveVaultId = work.Id;
            SaveSettings();

            EnsureVaultScaffold(work, seedStarterContent: true);
        }

        var active = Settings.Vaults.FirstOrDefault(v => v.Id == Settings.ActiveVaultId) ?? Settings.Vaults[0];
        if (!TrySwitchVault(active.Id))
        {
            var replacement = onVaultLocked?.Invoke(active);
            if (replacement == null) return false;
            if (!TrySwitchVault(replacement.Id)) return false;
        }
        return true;
    }

    public VaultEntry AddVault(string name, string rootPath, string accentHex = "#4F46E5")
    {
        var entry = new VaultEntry
        {
            Name = name.Trim(),
            RootPath = rootPath.Trim(),
            AccentHex = accentHex
        };
        Settings.Vaults.Add(entry);
        SaveSettings();
        EnsureVaultScaffold(entry, seedStarterContent: false);
        SwitchVault(entry.Id);
        return entry;
    }

    public void SwitchVault(string vaultId) => TrySwitchVault(vaultId);

    public bool TrySwitchVault(string vaultId)
    {
        var target = Settings.Vaults.FirstOrDefault(v => v.Id == vaultId);
        if (target == null) return false;

        if (!TryAcquireVaultLock(target.RootPath))
            return false;

        _undoStack.Clear();
        ActiveVault = target;
        Settings.ActiveVaultId = target.Id;
        SaveSettings();

        EnsureVaultScaffold(target, seedStarterContent: false);
        StartWatcher(target.RootPath);
        RefreshIndex();
        _eventBus.PublishActiveVaultSwitched(target);
        return true;
    }

    private static string NormalizeVaultPath(string rootPath) =>
        Path.GetFullPath(rootPath.Trim()).TrimEnd('\\', '/').ToLowerInvariant();

    private static string GetVaultMutexName(string rootPath)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(NormalizeVaultPath(rootPath)));
        return "Local\\Lighthouse.Vault." + Convert.ToHexString(bytes)[..16];
    }

    public bool IsVaultLockedByAnotherInstance(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath)) return false;
        var norm = NormalizeVaultPath(rootPath);
        if (_lockedVaultPath != null && string.Equals(norm, _lockedVaultPath, StringComparison.Ordinal))
            return false;

        try
        {
            using var probe = new Mutex(false, GetVaultMutexName(rootPath));
            bool acquired;
            try { acquired = probe.WaitOne(0, false); }
            catch (AbandonedMutexException) { acquired = true; }

            if (acquired)
            {
                probe.ReleaseMutex();
                return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool TryAcquireVaultLock(string rootPath)
    {
        var norm = NormalizeVaultPath(rootPath);
        if (_lockedVaultPath != null && string.Equals(norm, _lockedVaultPath, StringComparison.Ordinal))
            return true;

        Mutex? nextMutex = null;
        try
        {
            nextMutex = new Mutex(false, GetVaultMutexName(rootPath));
            bool acquired;
            try { acquired = nextMutex.WaitOne(0, false); }
            catch (AbandonedMutexException) { acquired = true; }

            if (!acquired)
            {
                nextMutex.Dispose();
                return false;
            }

            ReleaseVaultLock();
            _activeVaultMutex = nextMutex;
            _lockedVaultPath = norm;
            return true;
        }
        catch
        {
            nextMutex?.Dispose();
            return true;
        }
    }

    private void ReleaseVaultLock()
    {
        if (_activeVaultMutex != null)
        {
            try { _activeVaultMutex.ReleaseMutex(); } catch { /* ignore */ }
            _activeVaultMutex.Dispose();
            _activeVaultMutex = null;
        }
        _lockedVaultPath = null;
    }

    public void RenameVault(string vaultId, string newName)
    {
        var trimmed = newName.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        var target = Settings.Vaults.FirstOrDefault(v => v.Id == vaultId);
        if (target == null) return;

        target.Name = trimmed;
        SaveSettings();

        // Keep .lighthouse/vault.json in sync
        var cfgPath = Path.Combine(target.RootPath, ".lighthouse", "vault.json");
        if (Directory.Exists(Path.GetDirectoryName(cfgPath)))
        {
            WithSuppressedWatcher(() =>
            {
                var cfg = LoadVaultConfig(target.RootPath);
                cfg.Name = trimmed;
                File.WriteAllText(cfgPath, JsonSerializer.Serialize(cfg, JsonOptions));
            });
        }

        if (ActiveVault.Id == target.Id)
        {
            RefreshIndex();
            _eventBus.PublishActiveVaultSwitched(target);
        }
        _eventBus.PublishToast($"Renamed vault to: {trimmed}");
    }

    public bool IsPluginEnabled(string pluginId) =>
        !Settings.DisabledPluginIds.Contains(pluginId, StringComparer.OrdinalIgnoreCase);

    public void SetPluginEnabled(string pluginId, bool enabled)
    {
        Settings.DisabledPluginIds.RemoveAll(id => id.Equals(pluginId, StringComparison.OrdinalIgnoreCase));
        if (!enabled)
            Settings.DisabledPluginIds.Add(pluginId);
        SaveSettings();
    }

    public void SetTheme(string theme)
    {
        Settings.Theme = theme;
        SaveSettings();
    }

    public void UpdateVaultContexts(IEnumerable<string> contexts)
    {
        var cleaned = contexts
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c =>
            {
                var trimmed = c.Trim();
                return trimmed.StartsWith('@') ? trimmed : "@" + trimmed;
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var cfgPath = Path.Combine(ActiveVault.RootPath, ".lighthouse", "vault.json");
        WithSuppressedWatcher(() =>
        {
            var cfg = LoadVaultConfig(ActiveVault.RootPath);
            cfg.Contexts = cleaned;
            var dir = Path.GetDirectoryName(cfgPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(cfgPath, JsonSerializer.Serialize(cfg, JsonOptions));
        });
        RefreshIndex();
        _eventBus.PublishToast($"Saved {cleaned.Count} vault @context(s)");
    }

    public VaultSnapshot RefreshIndex()
    {
        VaultSnapshot snap;
        lock (_syncLock)
        {
            var root = ActiveVault.RootPath;
            var config = LoadVaultConfig(root);
            snap = new VaultSnapshot
            {
                Vault = ActiveVault,
                Config = config,
                IndexedAt = DateTime.Now
            };

            // 1. Inbox
            var inboxFile = GetInboxFilePath(root);
            if (File.Exists(inboxFile))
            {
                snap.InboxItems = MarkdownParser.ParseInboxItems(inboxFile, File.ReadAllText(inboxFile));
            }

            // 2. Projects
            var projectsDir = Path.Combine(root, "10_Projects");
            if (Directory.Exists(projectsDir))
            {
                foreach (var dir in Directory.GetDirectories(projectsDir))
                {
                    var item = ParseParaFolder(dir, ParaCategory.Projects, null);
                    if (item != null)
                    {
                        snap.Projects.Add(item);
                        snap.AllTasks.AddRange(item.Tasks);
                        snap.MindMapFiles.AddRange(item.MindMapPaths);
                    }
                }
            }

            // 3. Areas
            var areasDir = Path.Combine(root, "20_Areas");
            if (Directory.Exists(areasDir))
            {
                foreach (var dir in Directory.GetDirectories(areasDir))
                {
                    var item = ParseParaFolder(dir, ParaCategory.Areas, null);
                    if (item != null)
                    {
                        snap.Areas.Add(item);
                        snap.AllTasks.AddRange(item.Tasks);
                        snap.MindMapFiles.AddRange(item.MindMapPaths);
                    }
                }
            }

            // 4. Resources
            var resourcesDir = Path.Combine(root, "30_Resources");
            if (Directory.Exists(resourcesDir))
            {
                foreach (var file in Directory.GetFiles(resourcesDir, "*.md", SearchOption.AllDirectories))
                {
                    var relFile = Path.GetRelativePath(resourcesDir, file);
                    if (relFile.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        .Any(seg => seg.StartsWith('.') || seg.Equals("_attachments", StringComparison.OrdinalIgnoreCase)))
                        continue;

                    var item = ParseResourceFile(file, ParaCategory.Resources, null, resourcesDir);
                    snap.Resources.Add(item);
                }
                snap.MindMapFiles.AddRange(Directory.GetFiles(resourcesDir, "*.mmap", SearchOption.AllDirectories));
            }

            // 5. Archives
            var archivesDir = Path.Combine(root, "40_Archives");
            if (Directory.Exists(archivesDir))
            {
                var archProj = Path.Combine(archivesDir, "Projects");
                if (Directory.Exists(archProj))
                {
                    foreach (var dir in Directory.GetDirectories(archProj))
                    {
                        var item = ParseParaFolder(dir, ParaCategory.Archives, ParaCategory.Projects);
                        if (item != null) snap.Archives.Add(item);
                    }
                }
                var archAreas = Path.Combine(archivesDir, "Areas");
                if (Directory.Exists(archAreas))
                {
                    foreach (var dir in Directory.GetDirectories(archAreas))
                    {
                        var item = ParseParaFolder(dir, ParaCategory.Archives, ParaCategory.Areas);
                        if (item != null) snap.Archives.Add(item);
                    }
                }
                var archRes = Path.Combine(archivesDir, "Resources");
                if (Directory.Exists(archRes))
                {
                    foreach (var file in Directory.GetFiles(archRes, "*.md", SearchOption.AllDirectories))
                        snap.Archives.Add(ParseResourceFile(file, ParaCategory.Archives, ParaCategory.Resources));
                }
            }

            // 6. Standalone GTD lists
            ParseListFile(Path.Combine(root, "_lists", "next-actions.md"), GtdListKind.NextAction, snap);
            ParseListFile(Path.Combine(root, "_lists", "waiting-for.md"), GtdListKind.WaitingFor, snap);
            ParseListFile(Path.Combine(root, "_lists", "someday-maybe.md"), GtdListKind.SomedayMaybe, snap);
            ParseListFile(Path.Combine(root, "_lists", "calendar.md"), GtdListKind.Calendar, snap);

            // Also pick up any standalone mind maps in _mindmaps
            var mmDir = Path.Combine(root, "_mindmaps");
            if (Directory.Exists(mmDir))
                snap.MindMapFiles.AddRange(Directory.GetFiles(mmDir, "*.mmap", SearchOption.AllDirectories));

            snap.MindMapFiles = snap.MindMapFiles.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f).ToList();
            snap.Projects = snap.Projects.OrderBy(p => p.DueDate ?? DateOnly.MaxValue).ThenBy(p => p.Title).ToList();
            snap.Areas = snap.Areas.OrderBy(a => a.Title).ToList();
            snap.Resources = snap.Resources.OrderByDescending(r => r.LastModified).ToList();
            snap.Archives = snap.Archives.OrderByDescending(a => a.LastModified).ToList();

            CurrentSnapshot = snap;
        }

        // Publish OUTSIDE _syncLock so UI handlers can never deadlock with background FileSystemWatcher refreshes
        _eventBus.PublishVaultChanged(snap);
        return snap;
    }

    public void EnsureVaultScaffold(VaultEntry vault, bool seedStarterContent, bool forceSeed = false)
    {
        var root = vault.RootPath;
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, ".lighthouse"));
        Directory.CreateDirectory(Path.Combine(root, "00_Inbox"));
        Directory.CreateDirectory(Path.Combine(root, "10_Projects"));
        Directory.CreateDirectory(Path.Combine(root, "20_Areas"));
        Directory.CreateDirectory(Path.Combine(root, "30_Resources"));
        Directory.CreateDirectory(Path.Combine(root, "40_Archives", "Projects"));
        Directory.CreateDirectory(Path.Combine(root, "40_Archives", "Areas"));
        Directory.CreateDirectory(Path.Combine(root, "40_Archives", "Resources"));
        Directory.CreateDirectory(Path.Combine(root, "_lists"));
        Directory.CreateDirectory(Path.Combine(root, "_mindmaps"));

        var cfgPath = Path.Combine(root, ".lighthouse", "vault.json");
        if (!File.Exists(cfgPath))
        {
            var cfg = new VaultConfig { Name = vault.Name };
            File.WriteAllText(cfgPath, JsonSerializer.Serialize(cfg, JsonOptions));
        }

        EnsureFile(GetInboxFilePath(root), "# Inbox\n\n> Capture everything that has your attention. Clarify into GTD & PARA during review.\n\n");
        EnsureFile(Path.Combine(root, "_lists", "next-actions.md"), "# Next Actions\n\n## Next Actions\n\n");
        EnsureFile(Path.Combine(root, "_lists", "waiting-for.md"), "# Waiting For\n\n## Waiting For\n\n");
        EnsureFile(Path.Combine(root, "_lists", "someday-maybe.md"), "# Someday / Maybe\n\n## Someday / Maybe\n\n");
        EnsureFile(Path.Combine(root, "_lists", "calendar.md"), "# Calendar\n\n## Calendar\n\n");

        if (seedStarterContent && (forceSeed || Directory.GetDirectories(Path.Combine(root, "10_Projects")).Length == 0))
        {
            var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var nextWeek = DateOnly.FromDateTime(DateTime.Today.AddDays(7)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var inboxPath = GetInboxFilePath(root);
            var existingInbox = File.Exists(inboxPath) ? File.ReadAllText(inboxPath) : string.Empty;
            var starterInbox1 = $"- [ ] Brainstorm my top 3 active projects for this quarter captured:{today}";
            var starterInbox2 = $"- [ ] Link key ongoing email threads to their PARA projects captured:{today}";
            if (!existingInbox.Contains("Brainstorm my top 3 active projects", StringComparison.OrdinalIgnoreCase))
                File.AppendAllText(inboxPath, (existingInbox.EndsWith('\n') || existingInbox.Length == 0 ? "" : "\n") + starterInbox1 + "\n");
            if (!existingInbox.Contains("Link key ongoing email threads", StringComparison.OrdinalIgnoreCase))
                File.AppendAllText(inboxPath, starterInbox2 + "\n");

            var starterArea = Path.Combine(root, "20_Areas", "core-responsibilities");
            var areaFile = Path.Combine(starterArea, "_area.md");
            if (!File.Exists(areaFile))
            {
                Directory.CreateDirectory(starterArea);
                File.WriteAllText(areaFile,
                    $"---\ntitle: Core Responsibilities\ntype: area\nstatus: active\ncreated: {today}\ntags: [work, focus]\n---\n\n" +
                    "## Standards & Focus\nKeep active commitments visible, reviewed weekly, and backed by clear next actions.\n\n" +
                    "## Recurring Rituals\n" +
                    "- [ ] Run GTD Weekly Review @computer time:30m energy:med every:weekly\n");
            }

            var starterProj = Path.Combine(root, "10_Projects", "setup-lighthouse-workflow");
            var projFile = Path.Combine(starterProj, "_project.md");
            if (!File.Exists(projFile))
            {
                Directory.CreateDirectory(starterProj);
                File.WriteAllText(projFile,
                    $"---\ntitle: Set Up Lighthouse Workflow\ntype: project\nstatus: active\narea: core-responsibilities\ndue: {nextWeek}\ncreated: {today}\ntags: [gtd, para]\n---\n\n" +
                    "## Outcome Vision\nHave my current projects, inbox, and weekly review running smoothly in Markdown.\n\n" +
                    "## Next Actions\n" +
                    $"- [ ] Clarify the items sitting in Inbox @computer time:10m energy:low due:{today}\n" +
                    "- [ ] Add my real active projects (aim for 10-15 max) @work time:15m energy:med\n\n" +
                    "## Waiting For\n\n" +
                    "## Notes & Links\n");
            }
        }
    }

    public void SeedStarterContentIntoActiveVault()
    {
        WithSuppressedWatcher(() => EnsureVaultScaffold(ActiveVault, seedStarterContent: true, forceSeed: true));
        RefreshIndex();
        _eventBus.PublishToast("Starter example items seeded!");
    }

    public bool UndoLastAction()
    {
        if (_undoStack.Last == null) return false;
        var entry = _undoStack.Last.Value;
        _undoStack.RemoveLast();

        WithSuppressedWatcher(() =>
        {
            foreach (var (filePath, originalBytes) in entry.FileSnapshots)
            {
                if (originalBytes == null)
                {
                    if (File.Exists(filePath)) File.Delete(filePath);
                }
                else
                {
                    var dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllBytes(filePath, originalBytes);
                }
            }

            foreach (var dir in entry.DirectoriesToRemoveOnUndo)
            {
                try
                {
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
                catch { }
            }
        });

        RefreshIndex();
        _eventBus.PublishToast($"Undid: {entry.Description}");
        return true;
    }

    private VaultUndoEntry BeginUndoCapture(string description, params string[] filePathsToSnapshot)
    {
        var now = DateTime.UtcNow;
        VaultUndoEntry entry;
        // Coalesce rapid multi-file operations (e.g., Clarify = AddTask + RemoveInboxItem) into one Undo step
        if (_undoStack.Last != null && (now - _undoStack.Last.Value.TimestampUtc).TotalMilliseconds < 200)
        {
            entry = _undoStack.Last.Value;
            entry.Description = description;
        }
        else
        {
            entry = new VaultUndoEntry { Description = description, TimestampUtc = now };
            _undoStack.AddLast(entry);
            while (_undoStack.Count > MaxUndoDepth)
                _undoStack.RemoveFirst();
        }

        foreach (var path in filePathsToSnapshot)
        {
            if (string.IsNullOrWhiteSpace(path) || entry.FileSnapshots.ContainsKey(path))
                continue;
            entry.FileSnapshots[path] = File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        return entry;
    }

    private void SnapshotFolderForUndo(VaultUndoEntry entry, string folderPath)
    {
        if (!Directory.Exists(folderPath)) return;
        foreach (var f in Directory.GetFiles(folderPath, "*", SearchOption.AllDirectories))
        {
            if (!entry.FileSnapshots.ContainsKey(f))
                entry.FileSnapshots[f] = File.ReadAllBytes(f);
        }
    }

    public void QuickCapture(string text, IEnumerable<LinkRef>? links = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var linkText = links == null
            ? string.Empty
            : string.Concat(links.Where(l => !string.IsNullOrWhiteSpace(l.Target))
                .Select(l => $" [{(string.IsNullOrWhiteSpace(l.Label) ? l.Target : l.Label)}]({l.Target})"));

        var line = $"- [ ] {text.Trim()}{linkText} captured:{today}";
        var inboxPath = GetInboxFilePath(ActiveVault.RootPath);
        BeginUndoCapture("Quick Capture", inboxPath);
        WithSuppressedWatcher(() =>
        {
            var existing = File.Exists(inboxPath) ? File.ReadAllText(inboxPath) : "# Inbox\n\n";
            if (!existing.EndsWith('\n')) existing += "\n";
            File.WriteAllText(inboxPath, existing + line + "\n");
        });
        RefreshIndex();
        _eventBus.PublishToast("Captured to Inbox");
    }

    public void RemoveInboxItem(InboxItem item)
    {
        BeginUndoCapture($"Remove Inbox item \"{item.Text}\"", item.FilePath);
        WithSuppressedWatcher(() => DeleteBlockFromFile(item.FilePath, item.LineIndex, 1 + item.DetailsLineCount));
        RefreshIndex();
    }

    public void UpdateInboxItem(InboxItem item)
    {
        BeginUndoCapture($"Edit Inbox item \"{item.Text}\"", item.FilePath);
        var block = MarkdownParser.FormatInboxBlock(item);
        WithSuppressedWatcher(() => ReplaceBlockInFile(item.FilePath, item.LineIndex, 1 + item.DetailsLineCount, block));
        RefreshIndex();
        _eventBus.PublishToast("Saved Inbox item");
    }

    public void ToggleTask(GtdTask task)
    {
        BeginUndoCapture(task.IsCompleted ? $"Reopen \"{task.Title}\"" : $"Complete \"{task.Title}\"", task.FilePath);
        task.IsCompleted = !task.IsCompleted;
        task.DoneDate = task.IsCompleted ? DateOnly.FromDateTime(DateTime.Today) : null;

        WithSuppressedWatcher(() =>
        {
            ReplaceLineInFile(task.FilePath, task.LineIndex, MarkdownParser.FormatTaskLine(task));

            // If recurring and just completed, append a fresh unchecked copy right below
            if (task.IsCompleted && !string.IsNullOrWhiteSpace(task.Recurrence))
            {
                var next = new GtdTask
                {
                    Title = task.Title,
                    Details = task.Details,
                    IsCompleted = false,
                    Context = task.Context,
                    TimeEstimate = task.TimeEstimate,
                    Energy = task.Energy,
                    Recurrence = task.Recurrence,
                    DueDate = ComputeNextRecurrenceDate(task.DueDate ?? DateOnly.FromDateTime(DateTime.Today), task.Recurrence),
                    Tags = new List<string>(task.Tags),
                    Links = new List<LinkRef>(task.Links)
                };
                InsertLinesAfter(task.FilePath, task.LineIndex + task.DetailsLineCount, MarkdownParser.FormatTaskBlock(next));
            }
        });
        RefreshIndex();
        _eventBus.PublishTaskToggled(task);
    }

    public void UpdateTask(GtdTask task)
    {
        BeginUndoCapture($"Edit task \"{task.Title}\"", task.FilePath);
        WithSuppressedWatcher(() => ReplaceBlockInFile(task.FilePath, task.LineIndex, 1 + task.DetailsLineCount, MarkdownParser.FormatTaskBlock(task)));
        RefreshIndex();
    }

    public void DeleteTask(GtdTask task)
    {
        BeginUndoCapture($"Delete task \"{task.Title}\"", task.FilePath);
        WithSuppressedWatcher(() => DeleteBlockFromFile(task.FilePath, task.LineIndex, 1 + task.DetailsLineCount));
        RefreshIndex();
    }

    public void MoveTaskToFile(GtdTask updatedTask, string targetFilePath, string targetSectionHeading)
    {
        if (updatedTask.FilePath.Equals(targetFilePath, StringComparison.OrdinalIgnoreCase))
        {
            UpdateTask(updatedTask);
            return;
        }

        BeginUndoCapture($"Move task \"{updatedTask.Title}\"", updatedTask.FilePath, targetFilePath);
        var block = MarkdownParser.FormatTaskBlock(updatedTask);
        WithSuppressedWatcher(() =>
        {
            DeleteBlockFromFile(updatedTask.FilePath, updatedTask.LineIndex, 1 + updatedTask.DetailsLineCount);
            AppendLinesUnderHeading(targetFilePath, targetSectionHeading, block);
        });
        RefreshIndex();
    }

    public void DeleteFileWithUndo(string filePath, string? displayLabel = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        var label = displayLabel ?? Path.GetFileName(filePath);
        BeginUndoCapture($"Delete {label}", filePath);
        WithSuppressedWatcher(() => SafeDeleteFile(filePath));
        RefreshIndex();
        _eventBus.PublishToast($"Deleted: {label}");
    }

    public void AddTaskToList(GtdListKind listKind, GtdTask task)
    {
        var (file, heading) = listKind switch
        {
            GtdListKind.WaitingFor => (Path.Combine(ActiveVault.RootPath, "_lists", "waiting-for.md"), "Waiting For"),
            GtdListKind.SomedayMaybe => (Path.Combine(ActiveVault.RootPath, "_lists", "someday-maybe.md"), "Someday / Maybe"),
            GtdListKind.Calendar => (Path.Combine(ActiveVault.RootPath, "_lists", "calendar.md"), "Calendar"),
            _ => (Path.Combine(ActiveVault.RootPath, "_lists", "next-actions.md"), "Next Actions")
        };

        AddTaskToFile(file, heading, task);
    }

    public void AddTaskToFile(string filePath, string sectionHeading, GtdTask task)
    {
        if (!task.CreatedDate.HasValue)
            task.CreatedDate = DateOnly.FromDateTime(DateTime.Today);
        BeginUndoCapture($"Add task \"{task.Title}\"", filePath);
        var block = MarkdownParser.FormatTaskBlock(task);
        WithSuppressedWatcher(() => AppendLinesUnderHeading(filePath, sectionHeading, block));
        RefreshIndex();
    }

    public ParaItem CreateProject(
        string title,
        string? areaSlug = null,
        DateOnly? dueDate = null,
        string? outcome = null,
        string? firstNextAction = null,
        string? overview = null)
    {
        var slug = EnsureUniqueFolderSlug(Path.Combine(ActiveVault.RootPath, "10_Projects"), MarkdownParser.Slugify(title));
        var folder = Path.Combine(ActiveVault.RootPath, "10_Projects", slug);
        var file = Path.Combine(folder, "_project.md");
        var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var fm = new Dictionary<string, string>
        {
            ["title"] = title.Trim(),
            ["type"] = "project",
            ["status"] = "active",
            ["created"] = today
        };
        if (!string.IsNullOrWhiteSpace(areaSlug)) fm["area"] = areaSlug;
        if (dueDate.HasValue) fm["due"] = dueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var nextActionLine = string.IsNullOrWhiteSpace(firstNextAction)
            ? ""
            : $"- [ ] {firstNextAction.Trim()}\n";

        var body =
            $"## Overview & Purpose\n{(string.IsNullOrWhiteSpace(overview) ? "" : overview.Trim() + "\n")}\n" +
            $"## Outcome Vision\n{(string.IsNullOrWhiteSpace(outcome) ? "" : outcome.Trim() + "\n")}\n" +
            "## Status Updates\n\n" +
            $"## Next Actions\n{nextActionLine}\n" +
            "## Waiting For\n\n" +
            "## Notes & Links\n";

        WithSuppressedWatcher(() =>
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, MarkdownParser.WriteFrontmatter(fm, null, body));
        });

        var snap = RefreshIndex();
        _eventBus.PublishToast($"Created project: {title.Trim()}");
        return snap.Projects.First(p => p.Slug == slug);
    }

    public ParaItem PromoteTaskToProject(
        GtdTask task,
        string projectTitle,
        string? overview = null,
        string? outcome = null,
        string? areaSlug = null,
        DateOnly? dueDate = null,
        string? firstNextAction = null)
    {
        var created = CreateProject(
            projectTitle,
            areaSlug: areaSlug,
            dueDate: dueDate,
            outcome: outcome,
            firstNextAction: firstNextAction,
            overview: overview);

        foreach (var link in task.Links.Where(l => !string.IsNullOrWhiteSpace(l.Target)))
            AppendNoteLink(created.FilePath, link);

        DeleteTask(task);
        var snap = RefreshIndex();
        _eventBus.PublishToast($"Promoted to project: {created.Title}");
        return snap.Projects.FirstOrDefault(p => p.Slug == created.Slug) ?? created;
    }

    public ParaItem CreateArea(string title, string? standards = null)
    {
        var slug = EnsureUniqueFolderSlug(Path.Combine(ActiveVault.RootPath, "20_Areas"), MarkdownParser.Slugify(title));
        var folder = Path.Combine(ActiveVault.RootPath, "20_Areas", slug);
        var file = Path.Combine(folder, "_area.md");
        var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var fm = new Dictionary<string, string>
        {
            ["title"] = title.Trim(),
            ["type"] = "area",
            ["status"] = "active",
            ["created"] = today
        };

        var body =
            $"## Standards & Focus\n{(string.IsNullOrWhiteSpace(standards) ? "" : standards.Trim() + "\n")}\n" +
            "## Recurring Rituals\n\n" +
            "## Notes & Links\n";

        WithSuppressedWatcher(() =>
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, MarkdownParser.WriteFrontmatter(fm, null, body));
        });

        var snap = RefreshIndex();
        _eventBus.PublishToast($"Created area: {title.Trim()}");
        return snap.Areas.First(a => a.Slug == slug);
    }

    public ParaItem CreateResource(string title, string? content = null, IEnumerable<string>? tags = null, string? topicSubfolder = null)
    {
        var cleanTitle = title.Trim();
        var topic = topicSubfolder;
        if (string.IsNullOrWhiteSpace(topic) && cleanTitle.Contains('/'))
        {
            var parts = cleanTitle.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 2)
            {
                topic = string.Join("/", parts[..^1]);
                cleanTitle = parts[^1];
            }
        }

        var dir = Path.Combine(ActiveVault.RootPath, "30_Resources");
        if (!string.IsNullOrWhiteSpace(topic))
        {
            var segments = topic.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(SanitizeTopicSegment)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();
            if (segments.Length > 0)
                dir = Path.Combine(new[] { dir }.Concat(segments).ToArray());
        }

        Directory.CreateDirectory(dir);
        var slug = EnsureUniqueFileSlug(dir, MarkdownParser.Slugify(cleanTitle), ".md");
        var file = Path.Combine(dir, slug + ".md");
        var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var fm = new Dictionary<string, string>
        {
            ["title"] = cleanTitle,
            ["type"] = "resource",
            ["created"] = today
        };

        var body = string.IsNullOrWhiteSpace(content) ? $"# {cleanTitle}\n\n" : content.Trim() + "\n";

        WithSuppressedWatcher(() => File.WriteAllText(file, MarkdownParser.WriteFrontmatter(fm, tags, body)));
        var snap = RefreshIndex();
        _eventBus.PublishToast($"Saved resource: {cleanTitle}");
        return snap.Resources.First(r => r.FilePath.Equals(file, StringComparison.OrdinalIgnoreCase));
    }

    public ParaItem? MoveResourceToTopic(ParaItem item, string? topicSubfolder)
    {
        if (item.Category != ParaCategory.Resources || !File.Exists(item.FilePath)) return null;

        var destDir = Path.Combine(ActiveVault.RootPath, "30_Resources");
        if (!string.IsNullOrWhiteSpace(topicSubfolder))
        {
            var segments = topicSubfolder.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(SanitizeTopicSegment)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();
            if (segments.Length > 0)
                destDir = Path.Combine(new[] { destDir }.Concat(segments).ToArray());
        }

        var currentDir = Path.GetFullPath(Path.GetDirectoryName(item.FilePath)!).TrimEnd('\\', '/');
        var targetDirFull = Path.GetFullPath(destDir).TrimEnd('\\', '/');
        if (string.Equals(currentDir, targetDirFull, StringComparison.OrdinalIgnoreCase))
            return item;

        Directory.CreateDirectory(destDir);
        var destSlug = EnsureUniqueFileSlug(destDir, Path.GetFileNameWithoutExtension(item.FilePath), ".md");
        var destFile = Path.Combine(destDir, destSlug + ".md");

        var undo = BeginUndoCapture($"Move \"{item.Title}\"");
        undo.FileSnapshots[item.FilePath] = File.ReadAllBytes(item.FilePath);
        undo.FileSnapshots[destFile] = null;

        WithSuppressedWatcher(() => File.Move(item.FilePath, destFile));
        var snap = RefreshIndex();
        var topicLabel = string.IsNullOrWhiteSpace(topicSubfolder) ? "Root" : topicSubfolder.Trim();
        _eventBus.PublishToast($"Moved \"{item.Title}\" → {topicLabel}");
        return snap.Resources.FirstOrDefault(r => r.FilePath.Equals(destFile, StringComparison.OrdinalIgnoreCase));
    }

    private static string SanitizeTopicSegment(string segment)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(segment.Trim().Select(c => invalid.Contains(c) ? '-' : c).ToArray());
    }

    public void ArchiveItem(ParaItem item)
    {
        if (item.Category == ParaCategory.Archives) return;
        var entry = BeginUndoCapture($"Archive \"{item.Title}\"");
        WithSuppressedWatcher(() =>
        {
            if (item.Category is ParaCategory.Projects or ParaCategory.Areas)
            {
                var sub = item.Category == ParaCategory.Projects ? "Projects" : "Areas";
                var destParent = Path.Combine(ActiveVault.RootPath, "40_Archives", sub);
                Directory.CreateDirectory(destParent);
                var destSlug = EnsureUniqueFolderSlug(destParent, item.Slug);
                var destFolder = Path.Combine(destParent, destSlug);
                SnapshotFolderForUndo(entry, item.FolderPath);
                entry.DirectoriesToRemoveOnUndo.Add(destFolder);
                UpdateStatusInFrontmatter(item.FilePath, "archived");
                SafeMoveDirectory(item.FolderPath, destFolder);
            }
            else if (item.Category == ParaCategory.Resources)
            {
                var destParent = Path.Combine(ActiveVault.RootPath, "40_Archives", "Resources");
                Directory.CreateDirectory(destParent);
                var destSlug = EnsureUniqueFileSlug(destParent, item.Slug, ".md");
                var destFile = Path.Combine(destParent, destSlug + ".md");
                entry.FileSnapshots[item.FilePath] = File.ReadAllBytes(item.FilePath);
                entry.FileSnapshots[destFile] = null;
                File.Move(item.FilePath, destFile);
            }
        });
        RefreshIndex();
        _eventBus.PublishToast($"Archived: {item.Title}");
    }

    public void RestoreItem(ParaItem item)
    {
        if (item.Category != ParaCategory.Archives || item.ArchivedFrom == null) return;
        var entry = BeginUndoCapture($"Restore \"{item.Title}\"");
        WithSuppressedWatcher(() =>
        {
            if (item.ArchivedFrom is ParaCategory.Projects or ParaCategory.Areas)
            {
                var destParent = Path.Combine(
                    ActiveVault.RootPath,
                    item.ArchivedFrom == ParaCategory.Projects ? "10_Projects" : "20_Areas");
                Directory.CreateDirectory(destParent);
                var destSlug = EnsureUniqueFolderSlug(destParent, item.Slug);
                var destFolder = Path.Combine(destParent, destSlug);
                SnapshotFolderForUndo(entry, item.FolderPath);
                entry.DirectoriesToRemoveOnUndo.Add(destFolder);
                UpdateStatusInFrontmatter(item.FilePath, "active");
                SafeMoveDirectory(item.FolderPath, destFolder);
            }
            else if (item.ArchivedFrom == ParaCategory.Resources)
            {
                var destParent = Path.Combine(ActiveVault.RootPath, "30_Resources");
                Directory.CreateDirectory(destParent);
                var destSlug = EnsureUniqueFileSlug(destParent, item.Slug, ".md");
                var destFile = Path.Combine(destParent, destSlug + ".md");
                entry.FileSnapshots[item.FilePath] = File.ReadAllBytes(item.FilePath);
                entry.FileSnapshots[destFile] = null;
                File.Move(item.FilePath, destFile);
            }
        });
        RefreshIndex();
        _eventBus.PublishToast($"Restored: {item.Title}");
    }

    public void DeleteItem(ParaItem item)
    {
        var entry = BeginUndoCapture($"Delete \"{item.Title}\"");
        WithSuppressedWatcher(() =>
        {
            var isFolderBacked =
                item.Category is ParaCategory.Projects or ParaCategory.Areas ||
                (item.Category == ParaCategory.Archives && item.ArchivedFrom is ParaCategory.Projects or ParaCategory.Areas);

            if (isFolderBacked && !string.IsNullOrWhiteSpace(item.FolderPath) && Directory.Exists(item.FolderPath))
            {
                SnapshotFolderForUndo(entry, item.FolderPath);
                SafeDeleteDirectory(item.FolderPath);
            }
            else if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
            {
                entry.FileSnapshots[item.FilePath] = File.ReadAllBytes(item.FilePath);
                SafeDeleteFile(item.FilePath);
            }
        });
        RefreshIndex();
        _eventBus.PublishToast($"Deleted: {item.Title}");
    }

    public ParaItem? RenameParaItem(ParaItem item, string newTitle)
    {
        var trimmed = newTitle.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return null;

        var oldSlug = item.Slug;
        var newBaseSlug = MarkdownParser.Slugify(trimmed);
        string updatedFilePath = item.FilePath;

        WithSuppressedWatcher(() =>
        {
            // 1. Update title in frontmatter
            if (File.Exists(item.FilePath))
            {
                var doc = MarkdownParser.ParseFrontmatter(File.ReadAllText(item.FilePath));
                doc.Frontmatter["title"] = trimmed;
                File.WriteAllText(item.FilePath, MarkdownParser.WriteFrontmatter(doc.Frontmatter, doc.Tags, doc.Body));
            }

            var isFolderBacked =
                item.Category is ParaCategory.Projects or ParaCategory.Areas ||
                (item.Category == ParaCategory.Archives && item.ArchivedFrom is ParaCategory.Projects or ParaCategory.Areas);

            if (isFolderBacked && !string.IsNullOrWhiteSpace(item.FolderPath) && Directory.Exists(item.FolderPath))
            {
                var parentDir = Path.GetDirectoryName(item.FolderPath);
                if (!string.IsNullOrEmpty(parentDir) && !newBaseSlug.Equals(oldSlug, StringComparison.OrdinalIgnoreCase))
                {
                    var destSlug = EnsureUniqueFolderSlug(parentDir, newBaseSlug);
                    var destFolder = Path.Combine(parentDir, destSlug);
                    SafeMoveDirectory(item.FolderPath, destFolder);
                    updatedFilePath = Path.Combine(destFolder, Path.GetFileName(item.FilePath));

                    // If an active Area was renamed, update area: <slug> references in all Projects
                    if (item.Category == ParaCategory.Areas)
                    {
                        var projectsRoot = Path.Combine(ActiveVault.RootPath, "10_Projects");
                        if (Directory.Exists(projectsRoot))
                        {
                            foreach (var pDir in Directory.GetDirectories(projectsRoot))
                            {
                                var pFile = Path.Combine(pDir, "_project.md");
                                if (!File.Exists(pFile)) continue;
                                var pDoc = MarkdownParser.ParseFrontmatter(File.ReadAllText(pFile));
                                if (pDoc.Frontmatter.TryGetValue("area", out var refSlug) &&
                                    refSlug.Equals(oldSlug, StringComparison.OrdinalIgnoreCase))
                                {
                                    pDoc.Frontmatter["area"] = destSlug;
                                    File.WriteAllText(pFile, MarkdownParser.WriteFrontmatter(pDoc.Frontmatter, pDoc.Tags, pDoc.Body));
                                }
                            }
                        }
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
            {
                var parentDir = Path.GetDirectoryName(item.FilePath);
                if (!string.IsNullOrEmpty(parentDir) && !newBaseSlug.Equals(oldSlug, StringComparison.OrdinalIgnoreCase))
                {
                    var destSlug = EnsureUniqueFileSlug(parentDir, newBaseSlug, ".md");
                    var destFile = Path.Combine(parentDir, destSlug + ".md");
                    File.Move(item.FilePath, destFile);
                    updatedFilePath = destFile;
                }
            }
        });

        var snap = RefreshIndex();
        _eventBus.PublishToast($"Renamed to: {trimmed}");
        return snap.Projects.Concat(snap.Areas).Concat(snap.Resources).Concat(snap.Archives)
            .FirstOrDefault(i => i.FilePath.Equals(updatedFilePath, StringComparison.OrdinalIgnoreCase));
    }

    public LinkRef AttachFileToFolder(string targetFolder, string sourceFilePath)
    {
        var attachDir = Path.Combine(targetFolder, "_attachments");
        Directory.CreateDirectory(attachDir);
        var fileName = Path.GetFileName(sourceFilePath);
        var destPath = Path.Combine(attachDir, fileName);
        if (File.Exists(destPath))
        {
            var stem = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            destPath = Path.Combine(attachDir, $"{stem}-{DateTime.Now:yyyyMMddHHmmss}{ext}");
        }
        WithSuppressedWatcher(() => File.Copy(sourceFilePath, destPath));
        RefreshIndex();
        var rel = "./_attachments/" + Path.GetFileName(destPath);
        return new LinkRef
        {
            Label = Path.GetFileName(destPath),
            Target = rel,
            Kind = MarkdownParser.ClassifyLink(rel)
        };
    }

    public void AppendNoteLink(string markdownFilePath, LinkRef link)
    {
        var line = $"- [{link.Label}]({link.Target})";
        WithSuppressedWatcher(() => AppendUnderHeading(markdownFilePath, "Notes & Links", line));
        RefreshIndex();
    }

    /// <summary>
    /// Renames the display label of a tracked note link (e.g. under "## Notes & Links") without moving its target file.
    /// Returns true if a matching link line was found and updated.
    /// </summary>
    public bool RenameNoteLink(string parentFilePath, string linkTarget, string newLabel)
    {
        if (!File.Exists(parentFilePath)) return false;
        var changed = false;
        WithSuppressedWatcher(() =>
        {
            var lines = File.ReadAllLines(parentFilePath);
            for (var i = 0; i < lines.Length; i++)
            {
                var updated = MarkdownParser.ReplaceLinkLabelInLine(lines[i], linkTarget, newLabel);
                if (!string.Equals(updated, lines[i], StringComparison.Ordinal))
                {
                    lines[i] = updated;
                    changed = true;
                    break;
                }
            }
            if (changed)
                File.WriteAllLines(parentFilePath, lines);
        });
        if (changed) RefreshIndex();
        return changed;
    }

    /// <summary>
    /// Renames a standalone note Markdown file on disk to match a new title, avoiding filename collisions.
    /// Used for note attachments that aren't tracked via a "Notes & Links" entry (their display label comes from the filename).
    /// </summary>
    public string RenameNoteFile(string filePath, string newTitle)
    {
        var slug = MarkdownParser.Slugify(newTitle);
        if (string.IsNullOrWhiteSpace(slug)) slug = "note";
        var dir = Path.GetDirectoryName(filePath)!;
        var newPath = Path.Combine(dir, $"{slug}.md");
        if (string.Equals(newPath, filePath, StringComparison.OrdinalIgnoreCase))
            return filePath;
        if (File.Exists(newPath))
            newPath = Path.Combine(dir, $"{slug}-{DateTime.Now:yyyyMMddHHmmss}.md");

        WithSuppressedWatcher(() => File.Move(filePath, newPath));
        RefreshIndex();
        return newPath;
    }

    public void SaveMarkdownFile(string filePath, string content)
    {
        BeginUndoCapture($"Save {Path.GetFileName(filePath)}", filePath);
        WithSuppressedWatcher(() => File.WriteAllText(filePath, content));
        RefreshIndex();
    }

    public void UpdateParaItemDetails(
        ParaItem item,
        string? newTitle = null,
        string? newStatus = null,
        string? newAreaSlug = null,
        DateOnly? newDueDate = null,
        bool updateDueDate = false,
        string? newOutcomeOrFocus = null,
        string? newResourceBody = null,
        string? newOverview = null,
        string? newStatusNotes = null,
        DateOnly? newCreatedDate = null,
        bool updateCreatedDate = false)
    {
        if (!File.Exists(item.FilePath)) return;
        BeginUndoCapture($"Update \"{item.Title}\"", item.FilePath);

        WithSuppressedWatcher(() =>
        {
            var raw = File.ReadAllText(item.FilePath);
            var doc = MarkdownParser.ParseFrontmatter(raw);

            if (!string.IsNullOrWhiteSpace(newTitle))
                doc.Frontmatter["title"] = newTitle.Trim();
            if (!string.IsNullOrWhiteSpace(newStatus))
                doc.Frontmatter["status"] = newStatus.Trim();
            if (newAreaSlug != null)
            {
                if (string.IsNullOrWhiteSpace(newAreaSlug)) doc.Frontmatter.Remove("area");
                else doc.Frontmatter["area"] = newAreaSlug.Trim();
            }
            if (updateDueDate)
            {
                if (newDueDate.HasValue)
                    doc.Frontmatter["due"] = newDueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                else
                    doc.Frontmatter.Remove("due");
            }
            if (updateCreatedDate)
            {
                if (newCreatedDate.HasValue)
                    doc.Frontmatter["created"] = newCreatedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                else
                    doc.Frontmatter.Remove("created");
            }

            var body = doc.Body;
            if (item.Category == ParaCategory.Resources || item.ArchivedFrom == ParaCategory.Resources)
            {
                if (newResourceBody != null)
                    body = newResourceBody;
            }
            else
            {
                if (newOutcomeOrFocus != null)
                {
                    var heading = (item.Category == ParaCategory.Areas || item.ArchivedFrom == ParaCategory.Areas)
                        ? "Standards & Focus"
                        : "Outcome Vision";
                    body = ReplaceSectionBody(body, heading, newOutcomeOrFocus.Trim());
                }

                if (newOverview != null && (item.Category == ParaCategory.Projects || item.ArchivedFrom == ParaCategory.Projects))
                {
                    var trimmedOverview = newOverview.Trim();
                    if (!string.IsNullOrEmpty(trimmedOverview) ||
                        body.Contains("## Overview & Purpose", StringComparison.OrdinalIgnoreCase))
                    {
                        body = ReplaceSectionBody(body, "Overview & Purpose", trimmedOverview);
                    }
                }

                if (newStatusNotes != null && (item.Category == ParaCategory.Projects || item.ArchivedFrom == ParaCategory.Projects))
                {
                    var trimmedStatusNotes = newStatusNotes.Trim();
                    if (!string.IsNullOrEmpty(trimmedStatusNotes) ||
                        body.Contains("## Status Updates", StringComparison.OrdinalIgnoreCase))
                    {
                        body = ReplaceSectionBody(body, "Status Updates", trimmedStatusNotes, insertBeforeHeading: "Next Actions");
                    }
                }
            }

            File.WriteAllText(item.FilePath, MarkdownParser.WriteFrontmatter(doc.Frontmatter, doc.Tags, body));
        });

        RefreshIndex();
        _eventBus.PublishToast($"Saved {item.Title}");
    }

    private static string ReplaceSectionBody(string body, string headingTitle, string newSectionContent, string? insertBeforeHeading = null)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n').ToList();
        var startIdx = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("## ", StringComparison.Ordinal) &&
                string.Equals(lines[i][3..].Trim(), headingTitle, StringComparison.OrdinalIgnoreCase))
            {
                startIdx = i;
                break;
            }
        }

        var contentLines = string.IsNullOrWhiteSpace(newSectionContent)
            ? new List<string>()
            : newSectionContent.Replace("\r\n", "\n").Split('\n').ToList();

        if (startIdx < 0)
        {
            var newBlock = new List<string> { $"## {headingTitle}" };
            newBlock.AddRange(contentLines);
            newBlock.Add(string.Empty);

            if (!string.IsNullOrWhiteSpace(insertBeforeHeading))
            {
                var insertIdx = lines.FindIndex(l =>
                    l.StartsWith("## ", StringComparison.Ordinal) &&
                    string.Equals(l[3..].Trim(), insertBeforeHeading, StringComparison.OrdinalIgnoreCase));
                if (insertIdx >= 0)
                {
                    lines.InsertRange(insertIdx, newBlock);
                    return string.Join("\n", lines);
                }
            }

            newBlock.AddRange(lines);
            return string.Join("\n", newBlock);
        }

        var endIdx = startIdx + 1;
        while (endIdx < lines.Count && !lines[endIdx].StartsWith("## ", StringComparison.Ordinal))
            endIdx++;

        lines.RemoveRange(startIdx + 1, endIdx - (startIdx + 1));
        var insert = new List<string>(contentLines) { string.Empty };
        lines.InsertRange(startIdx + 1, insert);
        return string.Join("\n", lines);
    }

    public void RecordWeeklyReviewCompleted(string notes)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        WithSuppressedWatcher(() =>
        {
            var cfg = LoadVaultConfig(ActiveVault.RootPath);
            cfg.LastWeeklyReview = today;
            File.WriteAllText(Path.Combine(ActiveVault.RootPath, ".lighthouse", "vault.json"), JsonSerializer.Serialize(cfg, JsonOptions));

            var logPath = Path.Combine(ActiveVault.RootPath, "30_Resources", "weekly-review-log.md");
            if (!File.Exists(logPath))
            {
                File.WriteAllText(logPath,
                    "---\ntitle: Weekly Review Log\ntype: resource\ntags: [gtd, review]\n---\n\n# Weekly Review Log\n\n");
            }
            var completedThisWeek = CurrentSnapshot.AllTasks
                .Count(t => t.IsCompleted && t.DoneDate.HasValue && t.DoneDate.Value >= today.AddDays(-7));
            var entry =
                $"## {today:yyyy-MM-dd}\n" +
                $"- Active Projects: {CurrentSnapshot.Projects.Count(p => p.Status == "active")}\n" +
                $"- Tasks Completed (last 7 days): {completedThisWeek}\n" +
                (string.IsNullOrWhiteSpace(notes) ? "" : $"- Reflection: {notes.Trim()}\n") + "\n";
            File.AppendAllText(logPath, entry);
        });
        RefreshIndex();
        _eventBus.PublishToast("Weekly Review logged!");
    }

    public string GetInboxFilePath(string root) => Path.Combine(root, "00_Inbox", "inbox.md");

    private ParaItem? ParseParaFolder(string dir, ParaCategory category, ParaCategory? archivedFrom)
    {
        var primaryFile = category == ParaCategory.Areas || archivedFrom == ParaCategory.Areas
            ? Path.Combine(dir, "_area.md")
            : Path.Combine(dir, "_project.md");

        if (!File.Exists(primaryFile))
        {
            primaryFile = Directory.GetFiles(dir, "*.md").FirstOrDefault() ?? primaryFile;
            if (!File.Exists(primaryFile)) return null;
        }

        var raw = File.ReadAllText(primaryFile);
        var fmDoc = MarkdownParser.ParseFrontmatter(raw);
        var slug = Path.GetFileName(dir);
        var title = fmDoc.Frontmatter.TryGetValue("title", out var t) && !string.IsNullOrWhiteSpace(t)
            ? t
            : slug.Replace('-', ' ');

        var item = new ParaItem
        {
            Slug = slug,
            Title = title,
            Category = category,
            ArchivedFrom = archivedFrom,
            Status = fmDoc.Frontmatter.TryGetValue("status", out var s) ? s : "active",
            AreaSlug = fmDoc.Frontmatter.TryGetValue("area", out var a) ? a : null,
            Tags = fmDoc.Tags,
            Overview = MarkdownParser.ExtractSectionText(fmDoc.Body, "Overview & Purpose"),
            Outcome = MarkdownParser.ExtractSectionText(fmDoc.Body, "Outcome Vision"),
            StatusNotes = MarkdownParser.ExtractSectionText(fmDoc.Body, "Status Updates"),
            FilePath = primaryFile,
            FolderPath = dir,
            LastModified = File.GetLastWriteTime(primaryFile)
        };

        if (string.IsNullOrWhiteSpace(item.Outcome))
            item.Outcome = MarkdownParser.ExtractSectionText(fmDoc.Body, "Standards & Focus");

        if (fmDoc.Frontmatter.TryGetValue("due", out var dueStr) &&
            DateOnly.TryParseExact(dueStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due))
            item.DueDate = due;

        if (fmDoc.Frontmatter.TryGetValue("created", out var crStr) &&
            DateOnly.TryParseExact(crStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cr))
            item.CreatedDate = cr;

        var defaultKind = category == ParaCategory.Areas || archivedFrom == ParaCategory.Areas
            ? GtdListKind.AreaRitual
            : GtdListKind.ProjectTask;

        foreach (var mdFile in Directory.GetFiles(dir, "*.md", SearchOption.TopDirectoryOnly))
        {
            var text = mdFile.Equals(primaryFile, StringComparison.OrdinalIgnoreCase) ? raw : File.ReadAllText(mdFile);
            item.Tasks.AddRange(MarkdownParser.ParseTasks(
                mdFile,
                text,
                defaultKind,
                projectSlug: category == ParaCategory.Projects ? slug : null,
                projectTitle: category == ParaCategory.Projects ? title : null,
                areaSlug: category == ParaCategory.Areas ? slug : item.AreaSlug));
        }

        var attachDir = Path.Combine(dir, "_attachments");
        if (Directory.Exists(attachDir))
            item.AttachmentPaths = Directory.GetFiles(attachDir).OrderBy(f => f).ToList();

        item.MindMapPaths = Directory.GetFiles(dir, "*.mmap", SearchOption.AllDirectories).OrderBy(f => f).ToList();
        return item;
    }

    private static ParaItem ParseResourceFile(string filePath, ParaCategory category, ParaCategory? archivedFrom, string? resourcesRootDir = null)
    {
        var raw = File.ReadAllText(filePath);
        var fmDoc = MarkdownParser.ParseFrontmatter(raw);
        var slug = Path.GetFileNameWithoutExtension(filePath);
        var title = fmDoc.Frontmatter.TryGetValue("title", out var t) && !string.IsNullOrWhiteSpace(t)
            ? t
            : slug.Replace('-', ' ');

        string? topicPath = null;
        var parentDir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(resourcesRootDir) && !string.IsNullOrWhiteSpace(parentDir))
        {
            var rel = Path.GetRelativePath(resourcesRootDir, parentDir);
            if (rel != "." && !rel.StartsWith("..", StringComparison.Ordinal))
                topicPath = rel.Replace('\\', '/');
        }

        DateOnly? parsedCreated = null;
        if (fmDoc.Frontmatter.TryGetValue("created", out var crStr) &&
            DateOnly.TryParseExact(crStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cr))
            parsedCreated = cr;

        return new ParaItem
        {
            Slug = slug,
            Title = title,
            Category = category,
            ArchivedFrom = archivedFrom,
            TopicPath = topicPath,
            CreatedDate = parsedCreated,
            Status = category == ParaCategory.Archives ? "archived" : "active",
            Tags = fmDoc.Tags,
            FilePath = filePath,
            FolderPath = Path.GetDirectoryName(filePath) ?? string.Empty,
            LastModified = File.GetLastWriteTime(filePath)
        };
    }

    private static void ParseListFile(string filePath, GtdListKind kind, VaultSnapshot snap)
    {
        if (!File.Exists(filePath)) return;
        snap.AllTasks.AddRange(MarkdownParser.ParseTasks(filePath, File.ReadAllText(filePath), kind));
    }

    private void LoadSettings()
    {
        if (!File.Exists(_settingsPath)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), JsonOptions);
            if (loaded != null) Settings = loaded;
        }
        catch { /* Fallback to defaults */ }
    }

    public void SaveNoteDialogSize(double width, double height)
    {
        if (width < 320 || height < 240) return;
        Settings.NoteDialogWidth = Math.Round(width);
        Settings.NoteDialogHeight = Math.Round(height);
        SaveSettings();
    }

    private void SaveSettings()
    {
        var dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(Settings, JsonOptions));
    }

    private static VaultConfig LoadVaultConfig(string root)
    {
        var cfgPath = Path.Combine(root, ".lighthouse", "vault.json");
        if (File.Exists(cfgPath))
        {
            try
            {
                var cfg = JsonSerializer.Deserialize<VaultConfig>(File.ReadAllText(cfgPath), JsonOptions);
                if (cfg != null) return cfg;
            }
            catch { }
        }
        return new VaultConfig { Name = Path.GetFileName(root) };
    }

    private void StartWatcher(string rootPath)
    {
        _watcher?.Dispose();
        _debounceTimer?.Dispose();
        _watcher = new FileSystemWatcher(rootPath)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName,
            EnableRaisingEvents = true
        };
        FileSystemEventHandler handler = (_, e) =>
        {
            if (_suppressWatcher) return;
            if (e.FullPath.Contains("\\.git\\", StringComparison.OrdinalIgnoreCase)) return;
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ => { try { RefreshIndex(); } catch { } }, null, 350, Timeout.Infinite);
        };
        _watcher.Changed += handler;
        _watcher.Created += handler;
        _watcher.Deleted += handler;
        _watcher.Renamed += (s, e) => handler(s, e);
    }

    private void WithSuppressedWatcher(Action action)
    {
        _suppressWatcher = true;
        var prevRaising = _watcher?.EnableRaisingEvents ?? false;
        if (_watcher != null) _watcher.EnableRaisingEvents = false;
        try { action(); }
        finally
        {
            if (_watcher != null) _watcher.EnableRaisingEvents = prevRaising;
            _suppressWatcher = false;
        }
    }

    /// <summary>
    /// OneDrive / Windows Defender / Explorer can hold transient handles on directories right after file deletes.
    /// Clears read-only attributes and retries briefly without crashing the app.
    /// </summary>
    private static void SafeDeleteDirectory(string path)
    {
        if (!Directory.Exists(path)) return;

        foreach (var file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            SafeDeleteFile(file);

        int[] delaysMs = { 40, 80, 150, 250, 400 };
        for (var attempt = 0; attempt <= delaysMs.Length; attempt++)
        {
            try
            {
                if (!Directory.Exists(path)) return;
                File.SetAttributes(path, FileAttributes.Normal);
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == delaysMs.Length) return;
                Thread.Sleep(delaysMs[attempt]);
            }
        }
    }

    private static void SafeDeleteFile(string path)
    {
        if (!File.Exists(path)) return;
        int[] delaysMs = { 30, 75, 150 };
        for (var attempt = 0; attempt <= delaysMs.Length; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return;
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == delaysMs.Length) return;
                Thread.Sleep(delaysMs[attempt]);
            }
        }
    }

    private static void SafeMoveDirectory(string source, string destination)
    {
        int[] delaysMs = { 40, 100, 200, 350 };
        for (var attempt = 0; attempt <= delaysMs.Length; attempt++)
        {
            try
            {
                Directory.Move(source, destination);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == delaysMs.Length)
                {
                    // Fallback: copy files to destination then best-effort remove source
                    CopyDirectoryRecursive(source, destination);
                    SafeDeleteDirectory(source);
                    return;
                }
                Thread.Sleep(delaysMs[attempt]);
            }
        }
    }

    private static void CopyDirectoryRecursive(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (var dir in Directory.GetDirectories(source))
            CopyDirectoryRecursive(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    private static void EnsureFile(string path, string defaultContent)
    {
        if (!File.Exists(path))
            File.WriteAllText(path, defaultContent);
    }

    private static void ReplaceLineInFile(string filePath, int lineIndex, string newLine)
    {
        var lines = File.ReadAllLines(filePath).ToList();
        if (lineIndex < 0 || lineIndex >= lines.Count) return;
        lines[lineIndex] = newLine;
        File.WriteAllLines(filePath, lines);
    }

    private static void ReplaceBlockInFile(string filePath, int startLineIndex, int existingLineCount, List<string> newLines)
    {
        var lines = File.ReadAllLines(filePath).ToList();
        if (startLineIndex < 0 || startLineIndex >= lines.Count) return;
        var count = Math.Clamp(existingLineCount, 1, lines.Count - startLineIndex);
        lines.RemoveRange(startLineIndex, count);
        lines.InsertRange(startLineIndex, newLines);
        File.WriteAllLines(filePath, lines);
    }

    private static void InsertLinesAfter(string filePath, int lineIndex, List<string> newLines)
    {
        var lines = File.ReadAllLines(filePath).ToList();
        var insertAt = Math.Clamp(lineIndex + 1, 0, lines.Count);
        lines.InsertRange(insertAt, newLines);
        File.WriteAllLines(filePath, lines);
    }

    private static void DeleteBlockFromFile(string filePath, int startLineIndex, int lineCount)
    {
        var lines = File.ReadAllLines(filePath).ToList();
        if (startLineIndex < 0 || startLineIndex >= lines.Count) return;
        var count = Math.Clamp(lineCount, 1, lines.Count - startLineIndex);
        lines.RemoveRange(startLineIndex, count);
        File.WriteAllLines(filePath, lines);
    }

    private static void AppendUnderHeading(string filePath, string headingTitle, string lineToInsert) =>
        AppendLinesUnderHeading(filePath, headingTitle, new List<string> { lineToInsert });

    private static void AppendLinesUnderHeading(string filePath, string headingTitle, List<string> linesToInsert)
    {
        if (!File.Exists(filePath))
        {
            var initial = new List<string> { $"# {headingTitle}", string.Empty, $"## {headingTitle}" };
            initial.AddRange(linesToInsert);
            File.WriteAllLines(filePath, initial);
            return;
        }

        var lines = File.ReadAllLines(filePath).ToList();
        var headingIdx = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("## ", StringComparison.Ordinal) &&
                string.Equals(lines[i][3..].Trim(), headingTitle, StringComparison.OrdinalIgnoreCase))
            {
                headingIdx = i;
                break;
            }
        }

        if (headingIdx < 0)
        {
            if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
                lines.Add(string.Empty);
            lines.Add($"## {headingTitle}");
            lines.AddRange(linesToInsert);
        }
        else
        {
            var insertAt = headingIdx + 1;
            while (insertAt < lines.Count && !lines[insertAt].StartsWith("## ", StringComparison.Ordinal))
                insertAt++;
            while (insertAt > headingIdx + 1 && string.IsNullOrWhiteSpace(lines[insertAt - 1]))
                insertAt--;
            lines.InsertRange(insertAt, linesToInsert);
        }

        File.WriteAllLines(filePath, lines);
    }

    private static void UpdateStatusInFrontmatter(string filePath, string newStatus)
    {
        if (!File.Exists(filePath)) return;
        var doc = MarkdownParser.ParseFrontmatter(File.ReadAllText(filePath));
        doc.Frontmatter["status"] = newStatus;
        File.WriteAllText(filePath, MarkdownParser.WriteFrontmatter(doc.Frontmatter, doc.Tags, doc.Body));
    }

    private static string EnsureUniqueFolderSlug(string parent, string baseSlug)
    {
        var candidate = baseSlug;
        var n = 2;
        while (Directory.Exists(Path.Combine(parent, candidate)))
            candidate = $"{baseSlug}-{n++}";
        return candidate;
    }

    private static string EnsureUniqueFileSlug(string parent, string baseSlug, string ext)
    {
        var candidate = baseSlug;
        var n = 2;
        while (File.Exists(Path.Combine(parent, candidate + ext)))
            candidate = $"{baseSlug}-{n++}";
        return candidate;
    }

    private static DateOnly ComputeNextRecurrenceDate(DateOnly current, string recurrence) =>
        recurrence.ToLowerInvariant() switch
        {
            "daily" or "day" => current.AddDays(1),
            "weekly" or "week" => current.AddDays(7),
            "biweekly" => current.AddDays(14),
            "monthly" or "month" => current.AddMonths(1),
            "quarterly" or "quarter" => current.AddMonths(3),
            "yearly" or "year" => current.AddYears(1),
            _ => current.AddDays(7)
        };

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounceTimer?.Dispose();
        ReleaseVaultLock();
    }
}
