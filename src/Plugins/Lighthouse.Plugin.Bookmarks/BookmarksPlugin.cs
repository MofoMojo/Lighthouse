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
    }
}
