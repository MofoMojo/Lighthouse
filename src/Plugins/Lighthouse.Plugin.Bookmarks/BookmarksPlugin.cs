using Lighthouse.Core.Plugins;

namespace Lighthouse.Plugin.Bookmarks;

public sealed class BookmarksPlugin : ILighthousePlugin
{
    public const string PluginId = "lighthouse.plugin.bookmarks";

    public string Id => PluginId;
    public string Name => "Bookmarks";
    public string Version => "0.1.0";
    public string Description => "Browser-style favorites with nested folders, names, URLs, and descriptions — stored in plain Markdown (_bookmarks/**/_links.md) for VS Code and AI assistants.";

    public void Initialize(IPluginHost host)
    {
        host.RegisterView(new PluginViewDescriptor
        {
            Id = "tools.bookmarks",
            Title = "Bookmarks",
            Icon = "🔖",
            Section = NavSection.Tools,
            Order = 15,
            BadgeProvider = snap =>
            {
                var root = snap.Vault.RootPath;
                if (string.IsNullOrWhiteSpace(root)) return null;
                var count = BookmarkStore.LoadTree(root).TotalLinkCount;
                return count > 0 ? count.ToString() : null;
            },
            CreateView = _ => new BookmarksView(host)
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "bookmarks.open",
            Title = "Bookmarks: Open Browser Favorites",
            Category = "Tools",
            Execute = () => host.NavigateTo("tools.bookmarks")
        });

        host.RegisterSearchProvider(new PluginSearchProvider
        {
            Id = "bookmarks.search",
            DisplayName = "Bookmarks",
            Search = (query, snap) =>
            {
                var root = snap.Vault.RootPath;
                if (string.IsNullOrWhiteSpace(root)) return Array.Empty<PluginSearchResult>();

                var results = new List<PluginSearchResult>();
                foreach (var folder in BookmarkStore.LoadTree(root).EnumerateAllFolders())
                {
                    var folderLabel = string.IsNullOrEmpty(folder.RelativePath) ? "Bookmarks Bar" : folder.RelativePath.Replace('\\', '/');
                    foreach (var bm in folder.Links)
                    {
                        var titleMatch = bm.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                        var urlMatch = bm.Url.Contains(query, StringComparison.OrdinalIgnoreCase);
                        var descSnip = PluginSearchResult.BuildSnippet(bm.Description, query);
                        var folderMatch = folderLabel.Contains(query, StringComparison.OrdinalIgnoreCase);
                        if (!titleMatch && !urlMatch && descSnip == null && !folderMatch) continue;

                        var url = bm.Url;
                        results.Add(new PluginSearchResult
                        {
                            Title = bm.Name,
                            Category = "Bookmark",
                            Icon = "🔖",
                            Subtitle = $"Bookmark · {folderLabel}",
                            Snippet = descSnip ?? (urlMatch ? bm.Url : null),
                            Score = titleMatch ? 85 : 55,
                            Navigate = () => host.OpenLink(url)
                        });
                    }
                }
                return results;
            }
        });
    }
}
