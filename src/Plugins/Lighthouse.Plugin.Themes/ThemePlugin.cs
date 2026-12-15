using Lighthouse.Core.Plugins;
using Lighthouse.Core.Themes;

namespace Lighthouse.Plugin.Themes;

public sealed class ThemePlugin : ILighthousePlugin
{
    public const string PluginId = "lighthouse.plugin.themes";

    public string Id => PluginId;
    public string Name => "Theme Studio";
    public string Version => "0.1.0";
    public string Description => "Consistent app-wide theming with 8 curated palettes, a 60-30-10 Color Theory Harmony generator (Monochromatic, Analogous, Complementary, Split, Triadic, Tetradic), and saved custom themes.";

    public void Initialize(IPluginHost host)
    {
        host.RegisterView(new PluginViewDescriptor
        {
            Id = "tools.themes",
            Title = "Themes",
            Icon = "🎨",
            Section = NavSection.Tools,
            Order = 20,
            CreateView = _ => new ThemeStudioView(host)
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "themes.open",
            Title = "Themes: Open Theme Studio",
            Category = "Appearance",
            Execute = () => host.NavigateTo("tools.themes")
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "themes.surprise",
            Title = "Themes: Generate Random Color-Theory Theme",
            Category = "Appearance",
            Execute = () =>
            {
                var svc = host.GetService<IThemeService>();
                if (svc == null) return;
                var generated = ColorTheoryEngine.Generate(ColorHarmony.Random, darkMode: svc.ActiveTheme.IsDark);
                svc.ApplyTheme(generated, persist: false);
                host.ShowToast($"Previewing {generated.Name} (open Themes to save)");
            }
        });
    }
}
