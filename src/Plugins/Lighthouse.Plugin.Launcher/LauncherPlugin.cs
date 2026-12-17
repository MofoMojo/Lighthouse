using Lighthouse.Core.Plugins;

namespace Lighthouse.Plugin.Launcher;

public sealed class LauncherPlugin : ILighthousePlugin
{
    public const string PluginId = "lighthouse.plugin.launcher";

    public string Id => PluginId;
    public string Name => "App Launcher";
    public string Version => "0.1.0";
    public string Description => "Quick-launch board for applications, Windows shortcuts (.lnk), folders, and URLs — with Explorer drag-and-drop and Markdown storage (_launcher/**/_apps.md).";

    public void Initialize(IPluginHost host)
    {
        host.RegisterView(new PluginViewDescriptor
        {
            Id = "tools.launcher",
            Title = "App Launcher",
            Icon = "🚀",
            Section = NavSection.Tools,
            Order = 16,
            BadgeProvider = snap =>
            {
                var root = snap.Vault.RootPath;
                if (string.IsNullOrWhiteSpace(root)) return null;
                var count = LauncherStore.LoadTree(root).TotalItemCount;
                return count > 0 ? count.ToString() : null;
            },
            CreateView = _ => new LauncherView(host)
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "launcher.open",
            Title = "Launcher: Open App Launcher",
            Category = "Tools",
            Execute = () => host.NavigateTo("tools.launcher")
        });

        host.RegisterSearchProvider(new PluginSearchProvider
        {
            Id = "launcher.search",
            DisplayName = "App Launcher",
            Search = (query, snap) =>
            {
                var root = snap.Vault.RootPath;
                if (string.IsNullOrWhiteSpace(root)) return Array.Empty<PluginSearchResult>();

                var results = new List<PluginSearchResult>();
                foreach (var grp in LauncherStore.LoadTree(root).EnumerateAllGroups())
                {
                    var grpLabel = string.IsNullOrEmpty(grp.RelativePath) ? "Quick Launch" : grp.Name;
                    foreach (var app in grp.Items)
                    {
                        var titleMatch = app.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                        var targetMatch = app.Target.Contains(query, StringComparison.OrdinalIgnoreCase);
                        var descSnip = PluginSearchResult.BuildSnippet(app.Description, query);
                        if (!titleMatch && !targetMatch && descSnip == null && !grpLabel.Contains(query, StringComparison.OrdinalIgnoreCase))
                            continue;

                        results.Add(new PluginSearchResult
                        {
                            Title = app.Name,
                            Category = "App Launcher",
                            Icon = "🚀",
                            Subtitle = $"App Launcher · {grpLabel}",
                            Snippet = descSnip ?? (targetMatch ? app.Target : null),
                            Score = titleMatch ? 85 : 55,
                            Navigate = () => host.NavigateTo("tools.launcher")
                        });
                    }
                }
                return results;
            }
        });
    }
}
