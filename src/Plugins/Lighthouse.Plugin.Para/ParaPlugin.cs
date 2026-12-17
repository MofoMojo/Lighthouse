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
            CreateView = param =>
            {
                var view = new ParaExplorerView(host, ParaCategory.Areas);
                if (param is string path) view.SelectFile(path);
                return view;
            }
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
            CreateView = param =>
            {
                var view = new ParaExplorerView(host, ParaCategory.Resources);
                if (param is string path) view.SelectFile(path);
                return view;
            }
        });

        host.RegisterView(new PluginViewDescriptor
        {
            Id = "para.archives",
            Title = "Archives",
            Icon = "🗄",
            Section = NavSection.Para,
            Order = 40,
            CreateView = param =>
            {
                var view = new ParaExplorerView(host, ParaCategory.Archives);
                if (param is string path) view.SelectFile(path);
                return view;
            }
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

        host.RegisterSearchProvider(new PluginSearchProvider
        {
            Id = "para.search",
            DisplayName = "PARA (Projects, Areas, Resources, Archives)",
            Search = (query, snap) =>
            {
                var results = new List<PluginSearchResult>();
                var all = snap.Projects
                    .Concat(snap.Areas)
                    .Concat(snap.Resources)
                    .Concat(snap.Archives);

                foreach (var item in all)
                {
                    var titleMatch = item.Title.Contains(query, StringComparison.OrdinalIgnoreCase);
                    var snippet = PluginSearchResult.BuildSnippet(item.Overview, query)
                                  ?? PluginSearchResult.BuildSnippet(item.Outcome, query)
                                  ?? PluginSearchResult.BuildSnippet(item.StatusNotes, query);

                    if (!titleMatch && snippet == null && System.IO.File.Exists(item.FilePath))
                    {
                        try
                        {
                            var body = System.IO.File.ReadAllText(item.FilePath);
                            snippet = PluginSearchResult.BuildSnippet(body, query);
                        }
                        catch { /* ignore transient read lock */ }
                    }

                    // Also search attached Markdown notes (.md in _attachments)
                    if (!titleMatch && snippet == null)
                    {
                        foreach (var att in item.AttachmentPaths.Where(a => a.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
                        {
                            try
                            {
                                var noteText = System.IO.File.ReadAllText(att);
                                var noteSnip = PluginSearchResult.BuildSnippet(noteText, query);
                                if (noteSnip != null)
                                {
                                    snippet = $"[{System.IO.Path.GetFileNameWithoutExtension(att)}] {noteSnip}";
                                    break;
                                }
                            }
                            catch { /* ignore */ }
                        }
                    }

                    var metaMatch = (!string.IsNullOrWhiteSpace(item.TopicPath) && item.TopicPath.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                                    (!string.IsNullOrWhiteSpace(item.AreaSlug) && item.AreaSlug.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                                    item.Tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase));

                    if (!titleMatch && snippet == null && !metaMatch) continue;

                    var (catName, icon, viewId) = item.Category switch
                    {
                        ParaCategory.Areas => ("Area", "🌱", "para.areas"),
                        ParaCategory.Resources => ("Resource", "📚", "para.resources"),
                        ParaCategory.Archives => ("Archive", "🗄", "para.archives"),
                        _ => ("Project", "📁", "para.projects")
                    };

                    var sub = item.Category switch
                    {
                        ParaCategory.Resources when !string.IsNullOrWhiteSpace(item.TopicPath) => $"Resource · {item.TopicPath}",
                        ParaCategory.Projects when !string.IsNullOrWhiteSpace(item.AreaSlug) => $"Project · {item.AreaSlug}",
                        ParaCategory.Archives when item.ArchivedFrom.HasValue => $"Archived {item.ArchivedFrom.Value}",
                        _ => catName
                    };

                    var targetPath = item.FilePath;
                    results.Add(new PluginSearchResult
                    {
                        Title = item.Title,
                        Category = catName,
                        Icon = icon,
                        Subtitle = sub,
                        Snippet = snippet,
                        Score = titleMatch ? 100 : (item.Category == ParaCategory.Archives ? 45 : 70),
                        Navigate = () => host.NavigateTo(viewId, targetPath)
                    });
                }

                return results;
            }
        });
    }
}
