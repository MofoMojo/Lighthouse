using System.IO;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MindMapper.Models;

namespace MindMapper.Services;

public sealed class WorkspaceSettings
{
    public string WorkspaceFolder { get; set; } = string.Empty;
    public List<string> FavoritePaths { get; set; } = new();
    public RelationshipStyleDefaults? DefaultRelationshipStyle { get; set; }
    public bool DarkAppTheme { get; set; }
}

public sealed class DiagramCardInfo
{
    public string FilePath { get; init; } = string.Empty;
    public string Title { get; init; } = "Untitled";
    public string ThemeName { get; init; } = "Mindomo Classic";
    public LayoutMode Layout { get; init; } = LayoutMode.MindomoBalanced;
    public int TopicCount { get; init; }
    public DateTime LastModified { get; init; }
    public bool IsFavorite { get; set; }
    public string PreviewBackground { get; init; } = "#B5B0A1";
    public string PreviewRootColor { get; init; } = "#5F8E9B";
    public string PreviewBranchColor { get; init; } = "#82987E";
    public MindMapDocument? Document { get; init; }
}

public static class WorkspaceService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MindMapper", "settings.json");

    public static string DefaultWorkspaceFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MindMapper");

    public static WorkspaceSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var s = JsonSerializer.Deserialize<WorkspaceSettings>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                if (s != null)
                {
                    if (string.IsNullOrWhiteSpace(s.WorkspaceFolder)) s.WorkspaceFolder = DefaultWorkspaceFolder;
                    Directory.CreateDirectory(s.WorkspaceFolder);
                    return s;
                }
            }
        }
        catch
        {
            // Fall through to defaults
        }

        var defaults = new WorkspaceSettings { WorkspaceFolder = DefaultWorkspaceFolder };
        Directory.CreateDirectory(defaults.WorkspaceFolder);
        return defaults;
    }

    public static void SaveSettings(WorkspaceSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOptions), Encoding.UTF8);
        }
        catch
        {
            // Non-fatal
        }
    }

    public static string CreateUniqueFilePath(string title, string? folder = null)
    {
        var dir = string.IsNullOrWhiteSpace(folder) ? LoadSettings().WorkspaceFolder : folder!;
        Directory.CreateDirectory(dir);

        var invalid = Path.GetInvalidFileNameChars();
        var baseName = new string((title ?? "Mind Map").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "Mind Map";

        var candidate = Path.Combine(dir, baseName + ".mmap");
        var counter = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(dir, $"{baseName} ({counter}).mmap");
            counter++;
        }
        return candidate;
    }

    public static List<DiagramCardInfo> ListDiagrams(WorkspaceSettings settings)
    {
        var favSet = settings.FavoritePaths
            .Select(p => Path.GetFullPath(p))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(settings.WorkspaceFolder))
        {
            foreach (var f in Directory.EnumerateFiles(settings.WorkspaceFolder, "*.mmap", SearchOption.TopDirectoryOnly))
                paths.Add(Path.GetFullPath(f));
        }

        foreach (var recent in DocumentService.GetRecentFiles())
        {
            if (File.Exists(recent)) paths.Add(Path.GetFullPath(recent));
        }

        var cards = new List<DiagramCardInfo>();
        foreach (var path in paths)
        {
            try
            {
                var fi = new FileInfo(path);
                var doc = JsonSerializer.Deserialize<MindMapDocument>(File.ReadAllText(path, Encoding.UTF8));
                if (doc?.Root == null) continue;

                var theme = MindMapTheme.GetByName(doc.ThemeName);
                var bg = !string.IsNullOrWhiteSpace(doc.CustomBackgroundColor)
                    ? doc.CustomBackgroundColor!
                    : theme.CanvasBackground;

                cards.Add(new DiagramCardInfo
                {
                    FilePath = path,
                    Title = string.IsNullOrWhiteSpace(doc.Title) ? Path.GetFileNameWithoutExtension(path) : doc.Title,
                    ThemeName = theme.Name,
                    Layout = doc.Layout,
                    TopicCount = 1 + doc.Root.CountDescendants(),
                    LastModified = fi.LastWriteTime,
                    IsFavorite = favSet.Contains(path),
                    PreviewBackground = bg,
                    PreviewRootColor = theme.RootFillStart,
                    PreviewBranchColor = theme.MainBranchFillStart,
                    Document = doc
                });
            }
            catch
            {
                // Skip unreadable/non-MindMapper files
            }
        }

        return cards.OrderByDescending(c => c.LastModified).ToList();
    }

    public static bool ToggleFavorite(WorkspaceSettings settings, string filePath)
    {
        var full = Path.GetFullPath(filePath);
        var removed = settings.FavoritePaths.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase)) > 0;
        if (!removed) settings.FavoritePaths.Add(full);
        SaveSettings(settings);
        return !removed;
    }

    public static MindMapDocument ImportFromMarkdown(string filePath)
    {
        var lines = File.ReadAllLines(filePath, Encoding.UTF8);
        var title = Path.GetFileNameWithoutExtension(filePath);
        var root = new TopicNode { Text = title };

        var stack = new Stack<(int Indent, TopicNode Node)>();
        stack.Push((-1, root));

        foreach (var raw in lines)
        {
            var trimmed = raw.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;

            if (trimmed.StartsWith("# "))
            {
                title = trimmed[2..].Trim();
                root.Text = title;
                continue;
            }

            if (trimmed.StartsWith("> "))
            {
                var top = stack.Peek().Node;
                top.Notes = string.IsNullOrEmpty(top.Notes) ? trimmed[2..] : top.Notes + "\n" + trimmed[2..];
                continue;
            }

            // Bullet item (- or *)
            var leadingSpaces = 0;
            while (leadingSpaces < raw.Length && (raw[leadingSpaces] == ' ' || raw[leadingSpaces] == '\t'))
            {
                leadingSpaces += raw[leadingSpaces] == '\t' ? 2 : 1;
            }

            var content = raw.TrimStart();
            if (content.StartsWith("- ") || content.StartsWith("* "))
            {
                content = content[2..].Trim();
                var isTask = false;
                var isDone = false;
                if (content.StartsWith("[ ] ")) { isTask = true; content = content[4..].Trim(); }
                else if (content.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase)) { isTask = true; isDone = true; content = content[4..].Trim(); }

                var node = new TopicNode { Text = content, IsTask = isTask, IsCompleted = isDone };
                while (stack.Count > 1 && stack.Peek().Indent >= leadingSpaces)
                {
                    stack.Pop();
                }
                stack.Peek().Node.Children.Add(node);
                stack.Push((leadingSpaces, node));
            }
        }

        return new MindMapDocument
        {
            Title = title,
            ThemeName = "Mindomo Classic",
            Layout = LayoutMode.MindomoBalanced,
            Root = root
        };
    }

    public static MindMapDocument ImportFromFreeMindMm(string filePath)
    {
        var xdoc = XDocument.Load(filePath);
        var rootEl = xdoc.Root?.Element("node") ?? throw new InvalidDataException("No root <node> found in .mm file.");

        TopicNode ParseNode(XElement el, bool isRoot)
        {
            var text = (string?)el.Attribute("TEXT") ?? "Topic";
            var pos = (string?)el.Attribute("POSITION");
            var side = isRoot ? BranchSide.Auto :
                string.Equals(pos, "left", StringComparison.OrdinalIgnoreCase) ? BranchSide.Left :
                string.Equals(pos, "right", StringComparison.OrdinalIgnoreCase) ? BranchSide.Right :
                BranchSide.Auto;

            var node = new TopicNode
            {
                Text = text,
                Side = side,
                IsCollapsed = string.Equals((string?)el.Attribute("FOLDED"), "true", StringComparison.OrdinalIgnoreCase),
                Hyperlink = (string?)el.Attribute("LINK") ?? string.Empty
            };

            foreach (var childEl in el.Elements("node"))
            {
                node.Children.Add(ParseNode(childEl, false));
            }
            return node;
        }

        var root = ParseNode(rootEl, true);
        return new MindMapDocument
        {
            Title = root.Text.Replace("\n", " "),
            ThemeName = "Mindomo Classic",
            Layout = LayoutMode.MindomoBalanced,
            Root = root
        };
    }

    public static MindMapDocument CreateFromTemplate(string templateKey)
    {
        return templateKey switch
        {
            "RightTree" => new MindMapDocument
            {
                Title = "Logic Tree",
                ThemeName = "Clean Light",
                Layout = LayoutMode.RightTree,
                Root = new TopicNode
                {
                    Text = "Main Topic",
                    Children =
                    {
                        new TopicNode { Text = "Branch 1", Children = { new TopicNode { Text = "Detail A" }, new TopicNode { Text = "Detail B" } } },
                        new TopicNode { Text = "Branch 2", Children = { new TopicNode { Text = "Detail C" } } }
                    }
                }
            },
            "OrgChart" => new MindMapDocument
            {
                Title = "Organization Chart",
                ThemeName = "Nordic Sage",
                Layout = LayoutMode.OrgChart,
                Root = new TopicNode
                {
                    Text = "Team Lead",
                    Children =
                    {
                        new TopicNode { Text = "Engineering", Children = { new TopicNode { Text = "Backend" }, new TopicNode { Text = "Frontend" } } },
                        new TopicNode { Text = "Operations", Children = { new TopicNode { Text = "SRE" } } }
                    }
                }
            },
            "Blank" => new MindMapDocument
            {
                Title = "Untitled Mind Map",
                ThemeName = "Mindomo Classic",
                Layout = LayoutMode.MindomoBalanced,
                Root = new TopicNode { Text = "Central Topic" }
            },
            "ProjectPlan" => new MindMapDocument
            {
                Title = "Project Plan",
                ThemeName = "XMind Dawn",
                ColoredBranches = true,
                Layout = LayoutMode.MindomoBalanced,
                Root = new TopicNode
                {
                    Text = "Project Name",
                    Children =
                    {
                        new TopicNode { Text = "Phase 1: Discovery", Side = BranchSide.Right, Children = { new TopicNode { Text = "Define scope & goals", IsTask = true }, new TopicNode { Text = "Stakeholder alignment", IsTask = true } } },
                        new TopicNode { Text = "Phase 2: Execution", Side = BranchSide.Right, Children = { new TopicNode { Text = "Build core deliverables", IsTask = true }, new TopicNode { Text = "Integration testing", IsTask = true } } },
                        new TopicNode { Text = "Milestones", Side = BranchSide.Left, Icons = { "🎯" }, Children = { new TopicNode { Text = "M1: Prototype ready" }, new TopicNode { Text = "M2: Release candidate" } } },
                        new TopicNode { Text = "Risks & Mitigations", Side = BranchSide.Left, Icons = { "⚠️" }, Children = { new TopicNode { Text = "Dependencies" }, new TopicNode { Text = "Contingency plan" } } }
                    }
                }
            },
            "Swot" => CreateSwotTemplate(),
            "Meeting" => new MindMapDocument
            {
                Title = "Meeting Notes",
                ThemeName = "Ocean Breeze",
                ColoredBranches = true,
                Layout = LayoutMode.RightTree,
                Root = new TopicNode
                {
                    Text = "Meeting Title",
                    Children =
                    {
                        new TopicNode { Text = "Attendees", Icons = { "👥" }, Children = { new TopicNode { Text = "Owner / Host" }, new TopicNode { Text = "Participants" } } },
                        new TopicNode { Text = "Agenda", Icons = { "📌" }, Children = { new TopicNode { Text = "Topic 1" }, new TopicNode { Text = "Topic 2" } } },
                        new TopicNode { Text = "Key Decisions", Icons = { "✅" }, Children = { new TopicNode { Text = "Decision 1" } } },
                        new TopicNode { Text = "Action Items", Icons = { "⚡" }, Children = { new TopicNode { Text = "Follow-up task 1", IsTask = true }, new TopicNode { Text = "Follow-up task 2", IsTask = true } } }
                    }
                }
            },
            "DebugTriage" => new MindMapDocument
            {
                Title = "Debug & Root Cause Triage",
                ThemeName = "Mindomo Classic",
                Layout = LayoutMode.MindomoBalanced,
                Root = new TopicNode
                {
                    Text = "Incident / Bug Title",
                    Callout = "Severity / Impact",
                    Children =
                    {
                        new TopicNode { Text = "Symptoms & Scope", Side = BranchSide.Right, Icons = { "🐞" }, Children = { new TopicNode { Text = "Affected components" }, new TopicNode { Text = "Timeline & first seen" } } },
                        new TopicNode { Text = "Logs & Repro", Side = BranchSide.Right, Icons = { "📎" }, Children = { new TopicNode { Text = "Repro steps" }, new TopicNode { Text = "Traces / Dump files" } } },
                        new TopicNode { Text = "Hypotheses", Side = BranchSide.Left, Icons = { "💡" }, Children = { new TopicNode { Text = "Hypothesis A" }, new TopicNode { Text = "Hypothesis B" } } },
                        new TopicNode { Text = "Mitigation & Fix", Side = BranchSide.Left, Icons = { "🛠️" }, Children = { new TopicNode { Text = "Immediate workaround", IsTask = true }, new TopicNode { Text = "Permanent fix & backports", IsTask = true } } }
                    }
                }
            },
            "UserGuide" => CreateUserGuideDocument(),
            _ => DocumentService.CreateStarterDocument()
        };
    }

    public static MindMapDocument CreateUserGuideDocument()
    {
        var topicsBranch = new TopicNode
        {
            Text = "Topics & Rebalancing",
            Side = BranchSide.Right,
            Icons = { "⚡" },
            Children =
            {
                new TopicNode { Text = "Tab / Insert — Add child subtopic" },
                new TopicNode { Text = "Enter / Shift+Enter — Sibling below / above" },
                new TopicNode { Text = "Ctrl+Shift+Enter — Insert parent wrapper" },
                new TopicNode { Text = "Alt+Enter — Sibling with same style" },
                new TopicNode { Text = "Drag between topics — Reorder or rebalance left/right" },
                new TopicNode { Text = "Ctrl+Double-Click canvas — Floating topic" }
            }
        };

        var visualsBranch = new TopicNode
        {
            Text = "Multi-Select, Groups & Relationships",
            Side = BranchSide.Right,
            Icons = { "🎯" },
            Children =
            {
                new TopicNode { Text = "Ctrl+Drag or Ctrl+Click — Multi-select (context-aware toolbar & menus)" },
                new TopicNode { Text = "Alt+Shift+B — Boundary (Rounded, Rect, Wave, Cloud, Zigzag)" },
                new TopicNode { Text = "Alt+Shift+S — Multiline Summary bracket" },
                new TopicNode
                {
                    Text = "Ctrl+L — Relationship (instant when 2 topics selected!)",
                    Notes = "Smart anchors pick Bottom↔Top or outer Right→Right / Left→Left. Customize Pill/Rect/Square/Circle label shapes, outline thickness, arrow endings, or drag handles on canvas. Your last style is remembered automatically!"
                }
            }
        };

        var enrichBranch = new TopicNode
        {
            Text = "Themes, Markers & Media",
            Side = BranchSide.Left,
            Icons = { "💡" },
            Children =
            {
                new TopicNode { Text = "⊞ Theme Browser — 13 themes + Procedural Color-Theory Generator" },
                new TopicNode { Text = "☺ Colorized Vector Markers — Priority, Task Pies, Flags, Stars & Custom Tints" },
                new TopicNode { Text = "Shift+F2 — Notes & Callout bubble", Notes = "Notes and callouts are saved locally inside your .mmap JSON file." },
                new TopicNode { Text = "Shift+F3 — Hyperlink, Embedded Local Image & File Attachments" },
                new TopicNode { Text = "🎨 Format & Right-Click Canvas — Colored Branches, Patterns & App Dark Mode" }
            }
        };

        var filesBranch = new TopicNode
        {
            Text = "100% Local Files & Import/Export",
            Side = BranchSide.Left,
            Icons = { "🔒" },
            Children =
            {
                new TopicNode { Text = "Native format: local .mmap JSON", IsTask = true, IsCompleted = true },
                new TopicNode { Text = "Import: .xmind (XML & JSON), .mm, .md, .mmap" },
                new TopicNode { Text = "Export: PNG (2×), Markdown, XMind, Mermaid (Flowchart & Mindmap)" },
                new TopicNode { Text = "☰ → Back to Dashboard (prompts to save or discard unsaved changes)" }
            }
        };

        var doc = new MindMapDocument
        {
            Title = "MindMapper User Guide",
            ThemeName = "Mindomo Classic",
            Layout = LayoutMode.MindomoBalanced,
            Root = new TopicNode
            {
                Text = "MindMapper Guide",
                Callout = "Click around or press F1 anytime!",
                Children = { topicsBranch, visualsBranch, enrichBranch, filesBranch }
            },
            Boundaries =
            {
                new TopicBoundary
                {
                    NodeIds = { visualsBranch.Children[1].Id, visualsBranch.Children[2].Id },
                    Label = "Click border to style",
                    Shape = BoundaryShape.RoundedRect,
                    BorderColor = "#4F6358",
                    FillColor = "#22FFFFFF"
                }
            },
            Summaries =
            {
                new TopicSummary
                {
                    NodeIds = { filesBranch.Children[1].Id, filesBranch.Children[2].Id },
                    Text = "Interoperable",
                    BracketShape = SummaryBracketShape.Brace,
                    Color = "#3F545E"
                }
            },
            Relationships =
            {
                new TopicRelationship
                {
                    SourceId = visualsBranch.Children[0].Id,
                    TargetId = visualsBranch.Children[1].Id,
                    Label = "drag handles!",
                    Color = "#C94A38",
                    EndEnding = LineEnding.FilledArrow
                }
            }
        };

        return doc;
    }

    private static MindMapDocument CreateSwotTemplate()
    {
        var s = new TopicNode { Text = "Strengths", Side = BranchSide.Right, Icons = { "⭐" }, Children = { new TopicNode { Text = "Core advantage 1" }, new TopicNode { Text = "Core advantage 2" } } };
        var w = new TopicNode { Text = "Weaknesses", Side = BranchSide.Left, Icons = { "⚠️" }, Children = { new TopicNode { Text = "Gap / constraint 1" }, new TopicNode { Text = "Gap / constraint 2" } } };
        var o = new TopicNode { Text = "Opportunities", Side = BranchSide.Right, Icons = { "🚀" }, Children = { new TopicNode { Text = "Growth area 1" }, new TopicNode { Text = "Growth area 2" } } };
        var t = new TopicNode { Text = "Threats", Side = BranchSide.Left, Icons = { "🔥" }, Children = { new TopicNode { Text = "External risk 1" }, new TopicNode { Text = "External risk 2" } } };

        return new MindMapDocument
        {
            Title = "SWOT Analysis",
            ThemeName = "XMind Dawn",
            ColoredBranches = true,
            Layout = LayoutMode.MindomoBalanced,
            Root = new TopicNode { Text = "SWOT Analysis", Children = { s, o, w, t } },
            Boundaries =
            {
                new TopicBoundary { NodeIds = { s.Id }, Label = "Internal +", BorderColor = "#2E9E5B", FillColor = "#1C2E9E5B" },
                new TopicBoundary { NodeIds = { w.Id }, Label = "Internal −", BorderColor = "#D9A441", FillColor = "#1CD9A441" },
                new TopicBoundary { NodeIds = { o.Id }, Label = "External +", BorderColor = "#1A8CFF", FillColor = "#1C1A8CFF" },
                new TopicBoundary { NodeIds = { t.Id }, Label = "External −", BorderColor = "#C94A38", FillColor = "#1CC94A38" }
            }
        };
    }
}
