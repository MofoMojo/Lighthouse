using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.Plugin.Para.Views;

namespace Lighthouse.Plugin.Para;

public sealed class ParaPlugin : ILighthousePlugin
{
    public const string PluginId = "lighthouse.plugin.para";

    public string Id => PluginId;
    public string Name => "P.A.R.A. Method";
    public string Version => "0.1.0";
    public string Description => "Tiago Forte's PARA vault explorer: Projects (with 10-15 active target), Areas, Resources, Archives, drag-and-drop email/file attachments, and Markdown editing.";

    public void Initialize(IPluginHost host)
    {
        host.RegisterView(new PluginViewDescriptor
        {
            Id = "para.areas",
            Title = "Areas",
            Icon = "🌱",
            Section = NavSection.Para,
            Order = 10,
            BadgeProvider = s => s.Areas.Count > 0 ? s.Areas.Count.ToString() : null,
            CreateView = _ => new ParaExplorerView(host, ParaCategory.Areas)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "para.projects",
            Title = "Projects",
            Icon = "📁",
            Section = NavSection.Para,
            Order = 20,
            BadgeProvider = s => s.Projects.Count > 0 ? s.Projects.Count.ToString() : null,
            CreateView = param =>
            {
                var view = new ParaExplorerView(host, ParaCategory.Projects);
                if (param is string path) view.SelectFile(path);
                return view;
            }
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "para.resources",
            Title = "Resources",
            Icon = "📚",
            Section = NavSection.Para,
            Order = 30,
            CreateView = _ => new ParaExplorerView(host, ParaCategory.Resources)
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "para.archives",
            Title = "Archives",
            Icon = "🗄",
            Section = NavSection.Para,
            Order = 40,
            CreateView = _ => new ParaExplorerView(host, ParaCategory.Archives)
        });

        host.RegisterFileHandler(new PluginFileHandler
        {
            Extensions = new[] { ".md" },
            DisplayName = "PARA Markdown Note",
            OpenFile = path => host.NavigateTo("para.projects", path)
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "para.go-projects",
            Title = "PARA: Open Projects",
            Category = "PARA",
            Execute = () => host.NavigateTo("para.projects")
        });
        host.RegisterCommand(new PluginCommand
        {
            Id = "para.go-areas",
            Title = "PARA: Open Areas",
            Category = "PARA",
            Execute = () => host.NavigateTo("para.areas")
        });
    }
}
