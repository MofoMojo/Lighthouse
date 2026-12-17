using System.IO;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using MindMapper.Models;
using MindMapper.Services;

namespace lighthouse.plugin.MindMapper;

public sealed class MindMapperPlugin : ILighthousePlugin
{
    public string Id => "lighthouse.plugin.mindmapper";
    public string Name => "MindMapper";
    public string Version => "1.0.2";
    public string Description => "Local-first vector mind mapping studio with .mmap/.xmind/.md support, PARA project integration, and GTD Next Action promotion.";

    public void Initialize(IPluginHost host)
    {
        host.RegisterView(new PluginViewDescriptor
        {
            Id = "tools.mindmapper",
            Title = "MindMapper",
            Icon = "🧠",
            Section = NavSection.Tools,
            Order = 10,
            BadgeProvider = s => s.MindMapFiles.Count > 0 ? s.MindMapFiles.Count.ToString() : null,
            CreateView = param => new MindMapperPluginView(host, param as string)
        });

        host.RegisterFileHandler(new PluginFileHandler
        {
            Extensions = new[] { ".mmap" },
            DisplayName = "MindMapper Diagram",
            OpenFile = path => host.NavigateTo("tools.mindmapper", path)
        });

        // Cross-plugin action: contributes "New Mind Map" onto PARA Projects & Areas with zero plugin coupling!
        Action<object> createMapForParaItem = obj =>
        {
            if (obj is not ParaItem item || string.IsNullOrWhiteSpace(item.FolderPath)) return;
            var mapPath = Path.Combine(item.FolderPath, "brainstorm.mmap");
            if (File.Exists(mapPath))
                mapPath = Path.Combine(item.FolderPath, $"brainstorm-{DateTime.Now:yyyyMMdd-HHmm}.mmap");

            var doc = new MindMapDocument
            {
                Title = item.Title,
                Root = new TopicNode { Text = item.Title }
            };
            if (!string.IsNullOrWhiteSpace(item.Outcome))
                TreeOperations.InsertChild(doc.Root, "Outcome: " + item.Outcome);
            TreeOperations.InsertChild(doc.Root, "Ideas / Brainstorm");
            TreeOperations.InsertChild(doc.Root, "Next Actions");

            DocumentService.Save(doc, mapPath);
            host.Vault.RefreshIndex();
            host.NavigateTo("tools.mindmapper", mapPath);
            host.ShowToast($"Created mind map for {item.Title}");
        };

        host.RegisterItemAction(new PluginItemAction
        {
            Id = "mindmapper.new-for-project",
            TargetKind = "project",
            Label = "New Mind Map",
            Icon = "🧠",
            Execute = createMapForParaItem
        });

        host.RegisterItemAction(new PluginItemAction
        {
            Id = "mindmapper.new-for-area",
            TargetKind = "area",
            Label = "New Mind Map",
            Icon = "🧠",
            Execute = createMapForParaItem
        });

        host.RegisterCommand(new PluginCommand
        {
            Id = "mindmapper.open",
            Title = "MindMapper: Open Mind Mapping Studio",
            Category = "Tools",
            Execute = () => host.NavigateTo("tools.mindmapper")
        });

        host.RegisterSearchProvider(new PluginSearchProvider
        {
            Id = "mindmapper.search",
            DisplayName = "MindMapper",
            Search = (query, snap) =>
            {
                var results = new List<PluginSearchResult>();
                foreach (var path in snap.MindMapFiles)
                {
                    var fileName = Path.GetFileNameWithoutExtension(path);
                    var nameMatch = fileName.Contains(query, StringComparison.OrdinalIgnoreCase);
                    string? snippet = null;
                    if (!nameMatch && File.Exists(path))
                    {
                        try
                        {
                            snippet = PluginSearchResult.BuildSnippet(File.ReadAllText(path), query);
                        }
                        catch { /* ignore */ }
                    }
                    if (!nameMatch && snippet == null) continue;

                    var mapPath = path;
                    results.Add(new PluginSearchResult
                    {
                        Title = fileName,
                        Category = "Mind Map",
                        Icon = "🧠",
                        Subtitle = "Mind Map · " + (Path.GetFileName(Path.GetDirectoryName(path)) ?? ""),
                        Snippet = snippet,
                        Score = nameMatch ? 80 : 50,
                        Navigate = () => host.OpenFile(mapPath)
                    });
                }
                return results;
            }
        });
    }
}
