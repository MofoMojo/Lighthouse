using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lighthouse.Plugin.Bookmarks;

public sealed record DetectedBrowserSource(string BrowserName, string ProfileName, string FilePath);

public sealed class ImportedFolderNode
{
    public string Name { get; set; } = string.Empty;
    public List<(string Name, string Url)> Links { get; set; } = new();
    public List<ImportedFolderNode> Subfolders { get; set; } = new();

    public int TotalLinks => Links.Count + Subfolders.Sum(s => s.TotalLinks);
    public int TotalFolders => Subfolders.Count + Subfolders.Sum(s => s.TotalFolders);
}

public static partial class BrowserBookmarkImporter
{
    [GeneratedRegex(@"<H3[^>]*>(.*?)</H3>|<A\s+[^>]*HREF=""([^""]+)""[^>]*>(.*?)</A>|</DL>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HtmlTokenRegex();

    public static List<DetectedBrowserSource> DetectInstalledBrowsers()
    {
        var results = new List<DetectedBrowserSource>();
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var candidates = new (string Browser, string UserDataRoot)[]
        {
            ("Microsoft Edge", Path.Combine(localApp, "Microsoft", "Edge", "User Data")),
            ("Google Chrome", Path.Combine(localApp, "Google", "Chrome", "User Data")),
            ("Brave", Path.Combine(localApp, "BraveSoftware", "Brave-Browser", "User Data")),
            ("Vivaldi", Path.Combine(localApp, "Vivaldi", "User Data"))
        };

        foreach (var (browser, root) in candidates)
        {
            if (!Directory.Exists(root)) continue;

            foreach (var profileDir in Directory.GetDirectories(root))
            {
                var profileName = Path.GetFileName(profileDir);
                if (!profileName.Equals("Default", StringComparison.OrdinalIgnoreCase) &&
                    !profileName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                    continue;

                var bmFile = Path.Combine(profileDir, "Bookmarks");
                if (File.Exists(bmFile))
                    results.Add(new DetectedBrowserSource(browser, profileName, bmFile));
            }
        }

        var operaFile = Path.Combine(roamingApp, "Opera Software", "Opera Stable", "Bookmarks");
        if (File.Exists(operaFile))
            results.Add(new DetectedBrowserSource("Opera", "Stable", operaFile));

        return results;
    }

    public static ImportedFolderNode ParseFile(string filePath)
    {
        var raw = File.ReadAllText(filePath);
        var trimmed = raw.TrimStart();
        if (trimmed.StartsWith('{'))
            return ParseChromiumJson(raw);
        return ParseNetscapeHtml(raw);
    }

    public static ImportedFolderNode ParseChromiumJson(string json)
    {
        var root = new ImportedFolderNode { Name = "Imported" };
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("roots", out var roots))
            return root;

        foreach (var prop in roots.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object) continue;
            var node = ParseChromiumNode(prop.Value);
            if (node != null && (node.Links.Count > 0 || node.Subfolders.Count > 0))
            {
                if (prop.Name.Equals("bookmark_bar", StringComparison.OrdinalIgnoreCase))
                {
                    // Place bookmark bar items directly into top level + subfolders
                    root.Links.AddRange(node.Links);
                    root.Subfolders.AddRange(node.Subfolders);
                }
                else
                {
                    root.Subfolders.Add(node);
                }
            }
        }
        return root;
    }

    private static ImportedFolderNode? ParseChromiumNode(JsonElement el)
    {
        if (!el.TryGetProperty("type", out var typeEl)) return null;
        var type = typeEl.GetString();
        if (!string.Equals(type, "folder", StringComparison.OrdinalIgnoreCase)) return null;

        var name = el.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "Folder" : "Folder";
        var folder = new ImportedFolderNode { Name = name };

        if (el.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
            {
                if (!child.TryGetProperty("type", out var ct)) continue;
                var cType = ct.GetString();
                if (string.Equals(cType, "url", StringComparison.OrdinalIgnoreCase))
                {
                    var title = child.TryGetProperty("name", out var cn) ? cn.GetString() ?? "" : "";
                    var url = child.TryGetProperty("url", out var cu) ? cu.GetString() ?? "" : "";
                    if (!string.IsNullOrWhiteSpace(url))
                        folder.Links.Add((string.IsNullOrWhiteSpace(title) ? url : title, url));
                }
                else if (string.Equals(cType, "folder", StringComparison.OrdinalIgnoreCase))
                {
                    var sub = ParseChromiumNode(child);
                    if (sub != null && (sub.Links.Count > 0 || sub.Subfolders.Count > 0))
                        folder.Subfolders.Add(sub);
                }
            }
        }
        return folder;
    }

    public static ImportedFolderNode ParseNetscapeHtml(string html)
    {
        var root = new ImportedFolderNode { Name = "Imported" };
        var stack = new Stack<ImportedFolderNode>();
        stack.Push(root);

        foreach (Match m in HtmlTokenRegex().Matches(html))
        {
            if (m.Value.StartsWith("</DL", StringComparison.OrdinalIgnoreCase))
            {
                if (stack.Count > 1) stack.Pop();
            }
            else if (m.Groups[1].Success)
            {
                var fName = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                var sub = new ImportedFolderNode { Name = string.IsNullOrWhiteSpace(fName) ? "Folder" : fName };
                stack.Peek().Subfolders.Add(sub);
                stack.Push(sub);
            }
            else if (m.Groups[2].Success)
            {
                var url = WebUtility.HtmlDecode(m.Groups[2].Value).Trim();
                var title = WebUtility.HtmlDecode(m.Groups[3].Value).Trim();
                if (!string.IsNullOrWhiteSpace(url))
                    stack.Peek().Links.Add((string.IsNullOrWhiteSpace(title) ? url : title, url));
            }
        }

        return root;
    }

    public static int WriteIntoVault(ImportedFolderNode source, string targetFolderPath)
    {
        var added = 0;
        Directory.CreateDirectory(targetFolderPath);

        // Deduplicate against existing URLs in this folder
        var existingUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var defaultFile = Path.Combine(targetFolderPath, BookmarkStore.DefaultLinksFileName);
        if (File.Exists(defaultFile))
        {
            foreach (var line in File.ReadAllLines(defaultFile))
            {
                var start = line.IndexOf("](", StringComparison.Ordinal);
                var end = start >= 0 ? line.IndexOf(')', start + 2) : -1;
                if (start >= 0 && end > start + 2)
                    existingUrls.Add(line[(start + 2)..end].Trim());
            }
        }

        foreach (var (name, url) in source.Links)
        {
            if (existingUrls.Add(url.Trim()))
            {
                BookmarkStore.AddBookmark(targetFolderPath, name, url, description: null);
                added++;
            }
        }

        foreach (var sub in source.Subfolders)
        {
            var subPath = BookmarkStore.CreateSubfolder(targetFolderPath, sub.Name);
            added += WriteIntoVault(sub, subPath);
        }

        return added;
    }

    // ==================== EXPORT TO BROWSERS ====================

    public static string ExportToNetscapeHtml(BookmarkFolder root)
    {
        var sb = new System.Text.StringBuilder();
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        sb.AppendLine("<!DOCTYPE NETSCAPE-Bookmark-file-1>");
        sb.AppendLine("<!-- Exported by Lighthouse Bookmarks -->");
        sb.AppendLine("<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">");
        sb.AppendLine("<TITLE>Bookmarks</TITLE>");
        sb.AppendLine("<H1>Bookmarks</H1>");
        sb.AppendLine("<DL><p>");
        sb.AppendLine($"    <DT><H3 ADD_DATE=\"{nowUnix}\" LAST_MODIFIED=\"{nowUnix}\" PERSONAL_TOOLBAR_FOLDER=\"true\">Bookmarks bar</H3>");
        sb.AppendLine("    <DL><p>");

        WriteHtmlFolderContents(sb, root, indent: 8, nowUnix);

        sb.AppendLine("    </DL><p>");
        sb.AppendLine("</DL><p>");
        return sb.ToString();
    }

    private static void WriteHtmlFolderContents(System.Text.StringBuilder sb, BookmarkFolder folder, int indent, long nowUnix)
    {
        var pad = new string(' ', indent);
        foreach (var link in folder.Links)
        {
            var url = WebUtility.HtmlEncode(link.Url);
            var name = WebUtility.HtmlEncode(link.Name);
            sb.AppendLine($"{pad}<DT><A HREF=\"{url}\" ADD_DATE=\"{nowUnix}\">{name}</A>");
        }

        foreach (var sub in folder.Subfolders)
        {
            var fName = WebUtility.HtmlEncode(sub.Name);
            sb.AppendLine($"{pad}<DT><H3 ADD_DATE=\"{nowUnix}\" LAST_MODIFIED=\"{nowUnix}\">{fName}</H3>");
            sb.AppendLine($"{pad}<DL><p>");
            WriteHtmlFolderContents(sb, sub, indent + 4, nowUnix);
            sb.AppendLine($"{pad}</DL><p>");
        }
    }

    public static string ExportToChromiumJson(BookmarkFolder root)
    {
        var nextId = 1;
        var chromeEpoch = ToChromeTimestamp(DateTimeOffset.UtcNow);

        object BuildNode(BookmarkFolder folder, string nameOverride)
        {
            var id = (nextId++).ToString();
            var children = new List<object>();

            foreach (var link in folder.Links)
            {
                children.Add(new Dictionary<string, object>
                {
                    ["date_added"] = chromeEpoch,
                    ["guid"] = Guid.NewGuid().ToString(),
                    ["id"] = (nextId++).ToString(),
                    ["name"] = link.Name,
                    ["type"] = "url",
                    ["url"] = link.Url
                });
            }

            foreach (var sub in folder.Subfolders)
                children.Add(BuildNode(sub, sub.Name));

            return new Dictionary<string, object>
            {
                ["children"] = children,
                ["date_added"] = chromeEpoch,
                ["date_modified"] = chromeEpoch,
                ["guid"] = Guid.NewGuid().ToString(),
                ["id"] = id,
                ["name"] = nameOverride,
                ["type"] = "folder"
            };
        }

        var payload = new Dictionary<string, object>
        {
            ["checksum"] = "",
            ["roots"] = new Dictionary<string, object>
            {
                ["bookmark_bar"] = BuildNode(root, "Bookmarks bar"),
                ["other"] = new Dictionary<string, object>
                {
                    ["children"] = Array.Empty<object>(),
                    ["date_added"] = chromeEpoch,
                    ["date_modified"] = "0",
                    ["guid"] = Guid.NewGuid().ToString(),
                    ["id"] = (nextId++).ToString(),
                    ["name"] = "Other bookmarks",
                    ["type"] = "folder"
                },
                ["synced"] = new Dictionary<string, object>
                {
                    ["children"] = Array.Empty<object>(),
                    ["date_added"] = chromeEpoch,
                    ["date_modified"] = "0",
                    ["guid"] = Guid.NewGuid().ToString(),
                    ["id"] = (nextId++).ToString(),
                    ["name"] = "Mobile bookmarks",
                    ["type"] = "folder"
                }
            },
            ["version"] = 1
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    public static string? WriteChromiumJsonWithBackup(BookmarkFolder root, string targetBookmarksFile)
    {
        string? backupPath = null;
        if (File.Exists(targetBookmarksFile))
        {
            backupPath = $"{targetBookmarksFile}.lighthouse-backup-{DateTime.Now:yyyyMMdd-HHmmss}.bak";
            File.Copy(targetBookmarksFile, backupPath, overwrite: true);
        }

        var dir = Path.GetDirectoryName(targetBookmarksFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(targetBookmarksFile, ExportToChromiumJson(root));
        return backupPath;
    }

    private static string ToChromeTimestamp(DateTimeOffset utc)
    {
        var chromeOrigin = new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var microseconds = (long)(utc - chromeOrigin).TotalMilliseconds * 1000L;
        return microseconds.ToString();
    }
}
