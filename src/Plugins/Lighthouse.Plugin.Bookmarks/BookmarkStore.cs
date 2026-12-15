using System.IO;
using System.Text.RegularExpressions;
using Lighthouse.Core.Markdown;

namespace Lighthouse.Plugin.Bookmarks;

public sealed class BookmarkItem
{
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public int LineIndex { get; set; }
    public string FolderRelativePath { get; set; } = string.Empty;

    public string Domain
    {
        get
        {
            if (Uri.TryCreate(Url, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
                return uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase);
            return "link";
        }
    }
}

public sealed class BookmarkFolder
{
    public string Name { get; set; } = "Bookmarks";
    public string FullPath { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string? BorderColorHex { get; set; }
    public string ViewMode { get; set; } = "grid"; // "grid" | "list"
    public string GlobalViewMode { get; set; } = "auto"; // "auto" | "grid" | "list" (stored on root _links.md)
    public int ColumnSpan { get; set; } = 1;       // 1..3 board columns
    public int InnerColumns { get; set; } = 0;     // 0 = Auto, 1..8 explicit inner columns
    public int BoardColumns { get; set; } = 0;     // 0 = Auto (stored on root _links.md)
    public bool IsCollapsed { get; set; }
    public int SortOrder { get; set; } = int.MaxValue;
    public List<BookmarkItem> Links { get; set; } = new();
    public List<BookmarkFolder> Subfolders { get; set; } = new();

    public int TotalLinkCount => Links.Count + Subfolders.Sum(s => s.TotalLinkCount);

    public IEnumerable<BookmarkItem> EnumerateAllLinks()
    {
        foreach (var l in Links) yield return l;
        foreach (var sub in Subfolders)
            foreach (var l in sub.EnumerateAllLinks())
                yield return l;
    }

    public IEnumerable<BookmarkFolder> EnumerateAllFolders()
    {
        yield return this;
        foreach (var sub in Subfolders)
            foreach (var f in sub.EnumerateAllFolders())
                yield return f;
    }
}

public static partial class BookmarkStore
{
    public const string DefaultLinksFileName = "_links.md";

    // Matches: - [Name](url) — Description   (also supports -, :, | or plain space before description)
    [GeneratedRegex(@"^\s*[-*]\s+\[([^\]]+)\]\(([^)]+)\)(?:\s*(?:—|--|-|:|\|)\s*(.*))?$")]
    private static partial Regex BookmarkLineRegex();

    public static string GetBookmarksRoot(string vaultRoot)
    {
        var dir = Path.Combine(vaultRoot, "_bookmarks");
        Directory.CreateDirectory(dir);
        var rootFile = Path.Combine(dir, DefaultLinksFileName);
        if (!File.Exists(rootFile))
            File.WriteAllText(rootFile, "# Bookmarks\n\n> Nested folders mirror your bookmark hierarchy. Format: `- [Name](https://...) — Description`\n\n");
        return dir;
    }

    public static BookmarkFolder LoadTree(string vaultRoot)
    {
        var rootDir = GetBookmarksRoot(vaultRoot);
        return LoadFolder(rootDir, rootDir, "Bookmarks");
    }

    private static BookmarkFolder LoadFolder(string rootDir, string currentDir, string displayName)
    {
        var rel = Path.GetRelativePath(rootDir, currentDir);
        if (rel == ".") rel = string.Empty;

        var folder = new BookmarkFolder
        {
            Name = displayName,
            FullPath = currentDir,
            RelativePath = rel
        };

        var mdFiles = Directory.GetFiles(currentDir, "*.md", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => Path.GetFileName(f).Equals(DefaultLinksFileName, StringComparison.OrdinalIgnoreCase))
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Read optional YAML frontmatter (color, view, span, inner_columns, board_columns) from _links.md
        var defaultFile = Path.Combine(currentDir, DefaultLinksFileName);
        if (File.Exists(defaultFile))
        {
            var fm = MarkdownParser.ParseFrontmatter(File.ReadAllText(defaultFile));
            if (fm.Frontmatter.TryGetValue("color", out var col) && !string.IsNullOrWhiteSpace(col))
                folder.BorderColorHex = col;
            if (fm.Frontmatter.TryGetValue("view", out var vm) && !string.IsNullOrWhiteSpace(vm))
                folder.ViewMode = vm.Equals("list", StringComparison.OrdinalIgnoreCase) ? "list" : "grid";
            if (fm.Frontmatter.TryGetValue("global_view", out var gv) && !string.IsNullOrWhiteSpace(gv))
            {
                var gvl = gv.ToLowerInvariant();
                folder.GlobalViewMode = gvl is "grid" or "list" ? gvl : "auto";
            }
            if (fm.Frontmatter.TryGetValue("span", out var spStr) && int.TryParse(spStr, out var spVal))
                folder.ColumnSpan = Math.Clamp(spVal, 1, 4);
            if (fm.Frontmatter.TryGetValue("inner_columns", out var icStr) && int.TryParse(icStr, out var icVal))
                folder.InnerColumns = Math.Clamp(icVal, 0, 8);
            if (fm.Frontmatter.TryGetValue("board_columns", out var bcStr) && int.TryParse(bcStr, out var bcVal))
                folder.BoardColumns = Math.Clamp(bcVal, 0, 6);
            if (fm.Frontmatter.TryGetValue("collapsed", out var colStr))
                folder.IsCollapsed = colStr.Equals("true", StringComparison.OrdinalIgnoreCase);
            if (fm.Frontmatter.TryGetValue("order", out var ordStr) && int.TryParse(ordStr, out var ordVal))
                folder.SortOrder = ordVal;
        }

        foreach (var file in mdFiles)
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var m = BookmarkLineRegex().Match(lines[i]);
                if (!m.Success) continue;

                folder.Links.Add(new BookmarkItem
                {
                    Name = m.Groups[1].Value.Trim(),
                    Url = m.Groups[2].Value.Trim(),
                    Description = m.Groups[3].Success ? m.Groups[3].Value.Trim() : string.Empty,
                    FilePath = file,
                    LineIndex = i,
                    FolderRelativePath = rel
                });
            }
        }

        foreach (var subDir in Directory.GetDirectories(currentDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var subName = Path.GetFileName(subDir);
            if (subName.StartsWith('.')) continue;
            folder.Subfolders.Add(LoadFolder(rootDir, subDir, subName));
        }

        folder.Subfolders = folder.Subfolders
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return folder;
    }

    public static string CreateSubfolder(string parentFolderPath, string folderName)
    {
        var clean = SanitizeFolderName(folderName);
        var path = Path.Combine(parentFolderPath, clean);
        Directory.CreateDirectory(path);
        var linksFile = Path.Combine(path, DefaultLinksFileName);
        if (!File.Exists(linksFile))
            File.WriteAllText(linksFile, $"# {clean}\n\n");
        return path;
    }

    public static string RenameFolder(string folderPath, string newName)
    {
        var parent = Path.GetDirectoryName(folderPath);
        if (string.IsNullOrEmpty(parent)) return folderPath;
        var clean = SanitizeFolderName(newName);
        var dest = Path.Combine(parent, clean);
        if (dest.Equals(folderPath, StringComparison.OrdinalIgnoreCase)) return folderPath;
        Directory.Move(folderPath, dest);
        return dest;
    }

    public static string? MoveFolder(string sourceFolderPath, string targetParentFolderPath)
    {
        if (string.IsNullOrWhiteSpace(sourceFolderPath) || string.IsNullOrWhiteSpace(targetParentFolderPath))
            return null;

        var srcFull = Path.GetFullPath(sourceFolderPath).TrimEnd('\\', '/');
        var dstParentFull = Path.GetFullPath(targetParentFolderPath).TrimEnd('\\', '/');

        // Cycle guard: cannot move a folder into itself, its current parent, or one of its own descendants
        if (srcFull.Equals(dstParentFull, StringComparison.OrdinalIgnoreCase)) return null;
        if (dstParentFull.StartsWith(srcFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
        var currentParent = Path.GetDirectoryName(srcFull)?.TrimEnd('\\', '/');
        if (string.Equals(currentParent, dstParentFull, StringComparison.OrdinalIgnoreCase)) return null;

        var folderName = Path.GetFileName(srcFull);
        var destPath = Path.Combine(dstParentFull, folderName);
        var n = 2;
        while (Directory.Exists(destPath))
            destPath = Path.Combine(dstParentFull, $"{folderName}-{n++}");

        int[] delaysMs = { 40, 100, 200, 350 };
        for (var i = 0; i <= delaysMs.Length; i++)
        {
            try
            {
                Directory.Move(srcFull, destPath);
                return destPath;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i == delaysMs.Length) return null;
                Thread.Sleep(delaysMs[i]);
            }
        }
        return null;
    }

    public static void SetFolderMetadata(
        string folderPath,
        string? borderColorHex = null,
        string? viewMode = null,
        string? globalViewMode = null,
        int? columnSpan = null,
        int? innerColumns = null,
        int? boardColumns = null,
        bool? isCollapsed = null,
        int? sortOrder = null)
    {
        Directory.CreateDirectory(folderPath);
        var linksFile = Path.Combine(folderPath, DefaultLinksFileName);
        var raw = File.Exists(linksFile) ? File.ReadAllText(linksFile) : $"# {Path.GetFileName(folderPath)}\n\n";
        var doc = MarkdownParser.ParseFrontmatter(raw);

        if (borderColorHex != null)
        {
            if (string.IsNullOrWhiteSpace(borderColorHex))
                doc.Frontmatter.Remove("color");
            else
                doc.Frontmatter["color"] = borderColorHex;
        }
        if (!string.IsNullOrWhiteSpace(viewMode))
            doc.Frontmatter["view"] = viewMode.Equals("list", StringComparison.OrdinalIgnoreCase) ? "list" : "grid";
        if (!string.IsNullOrWhiteSpace(globalViewMode))
        {
            var gvl = globalViewMode.ToLowerInvariant();
            if (gvl is "grid" or "list") doc.Frontmatter["global_view"] = gvl;
            else doc.Frontmatter.Remove("global_view");
        }
        if (columnSpan.HasValue)
            doc.Frontmatter["span"] = Math.Clamp(columnSpan.Value, 1, 4).ToString();
        if (innerColumns.HasValue)
        {
            if (innerColumns.Value <= 0) doc.Frontmatter.Remove("inner_columns");
            else doc.Frontmatter["inner_columns"] = Math.Clamp(innerColumns.Value, 1, 8).ToString();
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

        File.WriteAllText(linksFile, MarkdownParser.WriteFrontmatter(doc.Frontmatter, doc.Tags, doc.Body));
    }

    public static void ReorderCapsules(
        IReadOnlyList<BookmarkFolder> currentOrder,
        string draggedFolderPath,
        string targetFolderPath,
        bool insertAfter = false)
    {
        var list = currentOrder.ToList();
        var srcIdx = list.FindIndex(f => f.FullPath.Equals(draggedFolderPath, StringComparison.OrdinalIgnoreCase));
        var dstIdx = list.FindIndex(f => f.FullPath.Equals(targetFolderPath, StringComparison.OrdinalIgnoreCase));
        if (srcIdx < 0 || dstIdx < 0 || srcIdx == dstIdx) return;

        var moved = list[srcIdx];
        list.RemoveAt(srcIdx);

        // Recompute target index after removal so before/after placement is exact
        var newTargetIdx = list.FindIndex(f => f.FullPath.Equals(targetFolderPath, StringComparison.OrdinalIgnoreCase));
        var insertAt = insertAfter ? newTargetIdx + 1 : newTargetIdx;
        list.Insert(Math.Clamp(insertAt, 0, list.Count), moved);

        for (var i = 0; i < list.Count; i++)
            SetFolderMetadata(list[i].FullPath, sortOrder: i);
    }

    public static void SetAllFoldersCollapsed(BookmarkFolder root, bool collapsed)
    {
        foreach (var folder in root.EnumerateAllFolders())
            SetFolderMetadata(folder.FullPath, isCollapsed: collapsed);
    }

    public static void DeleteFolder(string folderPath)
    {
        if (!Directory.Exists(folderPath)) return;
        foreach (var file in Directory.GetFiles(folderPath, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); } catch { }
        }
        int[] delaysMs = { 40, 80, 150, 250 };
        for (var i = 0; i <= delaysMs.Length; i++)
        {
            try
            {
                if (!Directory.Exists(folderPath)) return;
                File.SetAttributes(folderPath, FileAttributes.Normal);
                Directory.Delete(folderPath, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i == delaysMs.Length) return;
                Thread.Sleep(delaysMs[i]);
            }
        }
    }

    public static void AddBookmark(string folderPath, string name, string url, string? description)
    {
        Directory.CreateDirectory(folderPath);
        var linksFile = Path.Combine(folderPath, DefaultLinksFileName);
        if (!File.Exists(linksFile))
            File.WriteAllText(linksFile, $"# {Path.GetFileName(folderPath)}\n\n");

        var normalizedUrl = NormalizeUrl(url);
        var line = FormatLine(name.Trim(), normalizedUrl, description?.Trim());
        var existing = File.ReadAllText(linksFile);
        if (existing.Length > 0 && !existing.EndsWith('\n')) existing += "\n";
        File.WriteAllText(linksFile, existing + line + "\n");
    }

    public static void UpdateBookmark(BookmarkItem item, string newName, string newUrl, string? newDescription)
    {
        if (!File.Exists(item.FilePath)) return;
        var lines = File.ReadAllLines(item.FilePath).ToList();
        if (item.LineIndex < 0 || item.LineIndex >= lines.Count) return;
        lines[item.LineIndex] = FormatLine(newName.Trim(), NormalizeUrl(newUrl), newDescription?.Trim());
        File.WriteAllLines(item.FilePath, lines);
    }

    public static void DeleteBookmark(BookmarkItem item)
    {
        if (!File.Exists(item.FilePath)) return;
        var lines = File.ReadAllLines(item.FilePath).ToList();
        if (item.LineIndex < 0 || item.LineIndex >= lines.Count) return;
        lines.RemoveAt(item.LineIndex);
        File.WriteAllLines(item.FilePath, lines);
    }

    public static void MoveBookmark(BookmarkItem item, string targetFolderPath)
    {
        AddBookmark(targetFolderPath, item.Name, item.Url, item.Description);
        DeleteBookmark(item);
    }

    public static bool ReorderBookmark(BookmarkItem item, int delta)
    {
        if (!File.Exists(item.FilePath)) return false;
        var lines = File.ReadAllLines(item.FilePath).ToList();
        var linkIndices = new List<int>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (BookmarkLineRegex().IsMatch(lines[i]))
                linkIndices.Add(i);
        }

        var pos = linkIndices.IndexOf(item.LineIndex);
        if (pos < 0) return false;
        var swapPos = pos + delta;
        if (swapPos < 0 || swapPos >= linkIndices.Count) return false;

        var idxA = linkIndices[pos];
        var idxB = linkIndices[swapPos];
        (lines[idxA], lines[idxB]) = (lines[idxB], lines[idxA]);
        File.WriteAllLines(item.FilePath, lines);
        return true;
    }

    public static string FormatLine(string name, string url, string? description)
    {
        return string.IsNullOrWhiteSpace(description)
            ? $"- [{name}]({url})"
            : $"- [{name}]({url}) — {description}";
    }

    private static string NormalizeUrl(string url)
    {
        var trimmed = url.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal) &&
            !trimmed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase))
            return "https://" + trimmed;
        return trimmed;
    }

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Trim().Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "New Folder" : cleaned;
    }
}
