using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Lighthouse.Core.Markdown;

namespace Lighthouse.Plugin.Launcher;

public sealed class LauncherItem
{
    public string Name { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public int LineIndex { get; set; }

    public bool IsWebUrl =>
        Target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        Target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
        Target.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase);

    public bool IsDirectory => !IsWebUrl && Directory.Exists(Target);
}

public sealed class LauncherGroup
{
    public string Name { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string? BorderColorHex { get; set; }
    public string ViewMode { get; set; } = "grid";
    public string GlobalViewMode { get; set; } = "auto";
    public int BoardColumns { get; set; }
    public int ColumnSpan { get; set; } = 1;
    public int InnerColumns { get; set; }
    public bool IsCollapsed { get; set; }
    public int SortOrder { get; set; } = int.MaxValue;
    public List<LauncherItem> Items { get; set; } = new();
    public List<LauncherGroup> Subgroups { get; set; } = new();

    public int TotalItemCount => Items.Count + Subgroups.Sum(s => s.TotalItemCount);

    public IEnumerable<LauncherGroup> EnumerateAllGroups()
    {
        yield return this;
        foreach (var sub in Subgroups)
        {
            foreach (var d in sub.EnumerateAllGroups())
                yield return d;
        }
    }
}

public static partial class LauncherStore
{
    public const string RootFolderName = "_launcher";
    public const string AppsFileName = "_apps.md";

    [GeneratedRegex(@"^\s*-\s+\[([^\]]+)\]\(([^)]+)\)(.*)$")]
    private static partial Regex ItemLineRegex();

    [GeneratedRegex(@"(?<!\S)args:""([^""]*)""")]
    private static partial Regex ArgsRegex();

    [GeneratedRegex(@"(?<!\S)dir:""([^""]*)""")]
    private static partial Regex DirRegex();

    public static string GetLauncherRoot(string vaultRoot) => Path.Combine(vaultRoot, RootFolderName);

    public static LauncherGroup LoadTree(string vaultRoot)
    {
        var rootDir = GetLauncherRoot(vaultRoot);
        if (!Directory.Exists(rootDir))
            return new LauncherGroup { Name = "Quick Launch", RelativePath = string.Empty, FullPath = rootDir };

        return LoadGroupRecursive(rootDir, rootDir, "Quick Launch");
    }

    private static LauncherGroup LoadGroupRecursive(string rootDir, string dir, string displayName)
    {
        var rel = Path.GetRelativePath(rootDir, dir);
        if (rel == ".") rel = string.Empty;

        var group = new LauncherGroup
        {
            Name = displayName,
            RelativePath = rel,
            FullPath = dir
        };

        var file = Path.Combine(dir, AppsFileName);
        if (File.Exists(file))
        {
            var raw = File.ReadAllText(file);
            var doc = MarkdownParser.ParseFrontmatter(raw);

            if (doc.Frontmatter.TryGetValue("color", out var c) && !string.IsNullOrWhiteSpace(c))
                group.BorderColorHex = c.Trim();
            if (doc.Frontmatter.TryGetValue("view", out var v) && v.Equals("list", StringComparison.OrdinalIgnoreCase))
                group.ViewMode = "list";
            if (doc.Frontmatter.TryGetValue("global_view", out var gv) && gv is "grid" or "list" or "auto")
                group.GlobalViewMode = gv;
            if (doc.Frontmatter.TryGetValue("board_columns", out var bc) && int.TryParse(bc, out var bCols))
                group.BoardColumns = Math.Clamp(bCols, 0, 6);
            if (doc.Frontmatter.TryGetValue("span", out var sp) && int.TryParse(sp, out var spanVal))
                group.ColumnSpan = Math.Clamp(spanVal, 1, 3);
            if (doc.Frontmatter.TryGetValue("inner_cols", out var ic) && int.TryParse(ic, out var innerVal))
                group.InnerColumns = innerVal <= 0 ? 0 : Math.Clamp(innerVal, 2, 6);
            if (doc.Frontmatter.TryGetValue("collapsed", out var col) && col.Equals("true", StringComparison.OrdinalIgnoreCase))
                group.IsCollapsed = true;
            if (doc.Frontmatter.TryGetValue("order", out var ord) && int.TryParse(ord, out var orderVal))
                group.SortOrder = orderVal;

            var lines = raw.Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var m = ItemLineRegex().Match(lines[i]);
                if (!m.Success) continue;

                var tail = m.Groups[3].Value.Trim();
                var args = string.Empty;
                var workDir = string.Empty;
                var desc = string.Empty;

                var am = ArgsRegex().Match(tail);
                if (am.Success)
                {
                    args = am.Groups[1].Value;
                    tail = ArgsRegex().Replace(tail, "").Trim();
                }
                var dm = DirRegex().Match(tail);
                if (dm.Success)
                {
                    workDir = dm.Groups[1].Value;
                    tail = DirRegex().Replace(tail, "").Trim();
                }

                var parts = tail.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length > 0)
                    desc = string.Join(" | ", parts);

                group.Items.Add(new LauncherItem
                {
                    Name = m.Groups[1].Value.Trim(),
                    Target = m.Groups[2].Value.Trim(),
                    Arguments = args,
                    WorkingDirectory = workDir,
                    Description = desc,
                    FilePath = file,
                    LineIndex = i
                });
            }
        }

        foreach (var subDir in Directory.GetDirectories(dir).OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
        {
            var folderName = Path.GetFileName(subDir);
            if (folderName.StartsWith('.') || folderName.StartsWith('_')) continue;
            group.Subgroups.Add(LoadGroupRecursive(rootDir, subDir, folderName));
        }

        return group;
    }

    public static string EnsureGroupFolder(string parentDir, string groupName)
    {
        var safe = SanitizeFolderName(groupName);
        var dir = Path.Combine(parentDir, safe);
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, AppsFileName);
        if (!File.Exists(file))
            File.WriteAllText(file, $"---\nview: grid\n---\n\n# {safe}\n\n");
        return dir;
    }

    public static void SetGroupMetadata(
        string groupDir,
        string? borderColorHex = null,
        string? viewMode = null,
        string? globalViewMode = null,
        int? columnSpan = null,
        int? innerColumns = null,
        int? boardColumns = null,
        bool? isCollapsed = null,
        int? sortOrder = null)
    {
        Directory.CreateDirectory(groupDir);
        var file = Path.Combine(groupDir, AppsFileName);
        var raw = File.Exists(file) ? File.ReadAllText(file) : $"# {Path.GetFileName(groupDir)}\n\n";
        var doc = MarkdownParser.ParseFrontmatter(raw);

        if (borderColorHex != null)
        {
            if (string.IsNullOrWhiteSpace(borderColorHex)) doc.Frontmatter.Remove("color");
            else doc.Frontmatter["color"] = borderColorHex.Trim();
        }
        if (viewMode != null)
            doc.Frontmatter["view"] = viewMode.Equals("list", StringComparison.OrdinalIgnoreCase) ? "list" : "grid";
        if (globalViewMode != null)
            doc.Frontmatter["global_view"] = globalViewMode;
        if (columnSpan.HasValue)
            doc.Frontmatter["span"] = Math.Clamp(columnSpan.Value, 1, 3).ToString();
        if (innerColumns.HasValue)
        {
            if (innerColumns.Value <= 0) doc.Frontmatter.Remove("inner_cols");
            else doc.Frontmatter["inner_cols"] = Math.Clamp(innerColumns.Value, 2, 6).ToString();
        }
        if (boardColumns.HasValue)
        {
            if (boardColumns.Value <= 0) doc.Frontmatter.Remove("board_columns");
            else doc.Frontmatter["board_columns"] = Math.Clamp(boardColumns.Value, 1, 6).ToString();
        }
        if (isCollapsed.HasValue)
        {
            if (isCollapsed.Value) doc.Frontmatter["collapsed"] = "true";
            else doc.Frontmatter.Remove("collapsed");
        }
        if (sortOrder.HasValue)
            doc.Frontmatter["order"] = sortOrder.Value.ToString();

        File.WriteAllText(file, MarkdownParser.WriteFrontmatter(doc.Frontmatter, doc.Tags, doc.Body));
    }

    public static void SetAllGroupsCollapsed(LauncherGroup rootGroup, bool collapsed)
    {
        foreach (var g in rootGroup.EnumerateAllGroups())
        {
            if (Directory.Exists(g.FullPath))
                SetGroupMetadata(g.FullPath, isCollapsed: collapsed);
        }
    }

    public static void AddItem(string groupDir, LauncherItem item)
    {
        Directory.CreateDirectory(groupDir);
        var file = Path.Combine(groupDir, AppsFileName);
        var line = FormatItemLine(item);
        if (!File.Exists(file))
        {
            var title = Path.GetFileName(groupDir) == RootFolderName ? "Quick Launch" : Path.GetFileName(groupDir);
            File.WriteAllText(file, $"---\nview: grid\n---\n\n# {title}\n\n{line}\n");
            return;
        }
        var existing = File.ReadAllText(file);
        if (!existing.EndsWith('\n')) existing += "\n";
        File.WriteAllText(file, existing + line + "\n");
    }

    public static void UpdateItem(LauncherItem item)
    {
        if (!File.Exists(item.FilePath)) return;
        var lines = File.ReadAllText(item.FilePath).Replace("\r\n", "\n").Split('\n').ToList();
        if (item.LineIndex >= 0 && item.LineIndex < lines.Count)
            lines[item.LineIndex] = FormatItemLine(item);
        File.WriteAllText(item.FilePath, string.Join("\n", lines));
    }

    public static void DeleteItem(LauncherItem item)
    {
        if (!File.Exists(item.FilePath)) return;
        var lines = File.ReadAllText(item.FilePath).Replace("\r\n", "\n").Split('\n').ToList();
        if (item.LineIndex >= 0 && item.LineIndex < lines.Count)
            lines.RemoveAt(item.LineIndex);
        File.WriteAllText(item.FilePath, string.Join("\n", lines));
    }

    public static void MoveItem(LauncherItem item, string destGroupDir)
    {
        DeleteItem(item);
        AddItem(destGroupDir, item);
    }

    public static void RenameGroup(string groupDir, string newName)
    {
        var safe = SanitizeFolderName(newName);
        var parent = Path.GetDirectoryName(groupDir);
        if (string.IsNullOrEmpty(parent)) return;
        var dest = Path.Combine(parent, safe);
        if (dest.Equals(groupDir, StringComparison.OrdinalIgnoreCase)) return;
        if (!Directory.Exists(dest))
            Directory.Move(groupDir, dest);
    }

    public static void DeleteGroup(string groupDir)
    {
        if (!Directory.Exists(groupDir)) return;
        for (var i = 0; i < 4; i++)
        {
            try
            {
                Directory.Delete(groupDir, recursive: true);
                return;
            }
            catch (IOException) { Thread.Sleep(60 * (i + 1)); }
            catch (UnauthorizedAccessException) { Thread.Sleep(60 * (i + 1)); }
        }
        Directory.Delete(groupDir, recursive: true);
    }

    /// <summary>
    /// Resolves a dropped file (.lnk, .url, .exe, folder, or document) into a LauncherItem.
    /// </summary>
    public static LauncherItem? FromDroppedPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var trimmed = path.Trim();
        var ext = Path.GetExtension(trimmed).ToLowerInvariant();

        if (ext == ".url" && File.Exists(trimmed))
        {
            var url = ParseInternetShortcutUrl(trimmed);
            if (!string.IsNullOrWhiteSpace(url))
            {
                return new LauncherItem
                {
                    Name = Path.GetFileNameWithoutExtension(trimmed),
                    Target = url
                };
            }
        }

        if (ext == ".lnk" && File.Exists(trimmed))
        {
            var resolved = ResolveWindowsShortcut(trimmed);
            if (resolved != null)
                return resolved;
        }

        if (Directory.Exists(trimmed))
        {
            return new LauncherItem
            {
                Name = Path.GetFileName(trimmed.TrimEnd('\\', '/')),
                Target = trimmed
            };
        }

        if (File.Exists(trimmed))
        {
            return new LauncherItem
            {
                Name = Path.GetFileNameWithoutExtension(trimmed),
                Target = trimmed,
                WorkingDirectory = Path.GetDirectoryName(trimmed) ?? string.Empty
            };
        }

        return null;
    }

    private static string? ParseInternetShortcutUrl(string urlFilePath)
    {
        try
        {
            foreach (var line in File.ReadLines(urlFilePath))
            {
                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    return line[4..].Trim();
            }
        }
        catch { /* ignore malformed .url */ }
        return null;
    }

    private static LauncherItem? ResolveWindowsShortcut(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            string targetPath = shortcut.TargetPath ?? string.Empty;
            string arguments = shortcut.Arguments ?? string.Empty;
            string workDir = shortcut.WorkingDirectory ?? string.Empty;
            string desc = shortcut.Description ?? string.Empty;

            if (string.IsNullOrWhiteSpace(targetPath))
                targetPath = lnkPath;

            return new LauncherItem
            {
                Name = Path.GetFileNameWithoutExtension(lnkPath),
                Target = targetPath,
                Arguments = arguments,
                WorkingDirectory = workDir,
                Description = desc
            };
        }
        catch
        {
            return new LauncherItem
            {
                Name = Path.GetFileNameWithoutExtension(lnkPath),
                Target = lnkPath
            };
        }
    }

    public static string FormatItemLine(LauncherItem item)
    {
        var sb = new StringBuilder();
        sb.Append($"- [{item.Name.Trim()}]({item.Target.Trim()})");
        if (!string.IsNullOrWhiteSpace(item.Arguments))
            sb.Append($" | args:\"{item.Arguments.Trim().Replace("\"", "'")}\"");
        if (!string.IsNullOrWhiteSpace(item.WorkingDirectory))
            sb.Append($" | dir:\"{item.WorkingDirectory.Trim().Replace("\"", "'")}\"");
        if (!string.IsNullOrWhiteSpace(item.Description))
            sb.Append($" | {item.Description.Trim()}");
        return sb.ToString();
    }

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Trim().Select(c => invalid.Contains(c) ? '-' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "Apps" : cleaned;
    }
}
