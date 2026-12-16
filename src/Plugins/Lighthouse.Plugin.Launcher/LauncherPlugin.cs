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
    }
}
