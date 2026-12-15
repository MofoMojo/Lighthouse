using System.IO;
using System.Text;
using System.Text.Json;
using MindMapper.Models;

namespace MindMapper.Services;

public static class DocumentService
{
    private static readonly JsonSerializerOptions SaveOptions = new()
    {
        WriteIndented = true
    };

    private static string RecentFilesPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MindMapper", "recent.json");

    public static void Save(MindMapDocument doc, string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(doc, SaveOptions);
        File.WriteAllText(filePath, json, Encoding.UTF8);
        AddRecentFile(filePath);
    }

    public static MindMapDocument Load(string filePath)
    {
        var json = File.ReadAllText(filePath, Encoding.UTF8);
        var doc = JsonSerializer.Deserialize<MindMapDocument>(json, SaveOptions)
                  ?? throw new InvalidDataException("Invalid MindMapper file.");
        if (doc.Root == null)
        {
            doc.Root = new TopicNode { Text = doc.Title };
        }
        AddRecentFile(filePath);
        return doc;
    }

    public static List<string> GetRecentFiles()
    {
        try
        {
            if (!File.Exists(RecentFilesPath)) return new List<string>();
            var json = File.ReadAllText(RecentFilesPath, Encoding.UTF8);
            var list = JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
            return list.Where(File.Exists).Take(10).ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    public static void AddRecentFile(string filePath)
    {
        try
        {
            var full = Path.GetFullPath(filePath);
            var list = GetRecentFiles();
            list.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, full);
            if (list.Count > 10) list = list.Take(10).ToList();

            var dir = Path.GetDirectoryName(RecentFilesPath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(RecentFilesPath, JsonSerializer.Serialize(list, SaveOptions), Encoding.UTF8);
        }
        catch
        {
            // Non-fatal
        }
    }

    public static string ExportToMarkdown(MindMapDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {doc.Root.Text.Replace("\n", " ")}");
        AppendMetadata(sb, doc.Root, string.Empty);
        sb.AppendLine();

        foreach (var child in doc.Root.Children)
        {
            WriteMarkdownNode(sb, child, 0);
        }

        if (doc.FloatingTopics.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Floating Topics");
            foreach (var floating in doc.FloatingTopics)
            {
                WriteMarkdownNode(sb, floating, 0);
            }
        }

        if (doc.Relationships.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Relationships");
            foreach (var rel in doc.Relationships)
            {
                var src = TreeOperations.FindNode(doc, rel.SourceId)?.Text.Replace("\n", " ") ?? rel.SourceId;
                var dst = TreeOperations.FindNode(doc, rel.TargetId)?.Text.Replace("\n", " ") ?? rel.TargetId;
                var lbl = string.IsNullOrWhiteSpace(rel.Label) ? "→" : $"— *{rel.Label}* →";
                sb.AppendLine($"- {src} {lbl} {dst}");
            }
        }

        return sb.ToString();
    }

    private static void WriteMarkdownNode(StringBuilder sb, TopicNode node, int indent)
    {
        var prefix = new string(' ', indent * 2);
        var checkbox = node.IsTask ? (node.IsCompleted ? "[x] " : "[ ] ") : string.Empty;
        var icons = node.Icons.Count > 0 ? string.Join("", node.Icons) + " " : string.Empty;
        var text = node.Text.Replace("\r\n", " ").Replace("\n", " ");
        var link = !string.IsNullOrWhiteSpace(node.Hyperlink) ? $" ([link]({node.Hyperlink}))" : string.Empty;

        sb.AppendLine($"{prefix}- {checkbox}{icons}{text}{link}");
        AppendMetadata(sb, node, prefix + "  ");

        foreach (var child in node.Children)
        {
            WriteMarkdownNode(sb, child, indent + 1);
        }
    }

    private static void AppendMetadata(StringBuilder sb, TopicNode node, string indent)
    {
        if (!string.IsNullOrWhiteSpace(node.Notes))
        {
            foreach (var line in node.Notes.Replace("\r\n", "\n").Split('\n'))
            {
                sb.AppendLine($"{indent}> {line}");
            }
        }
    }

    // ==================== MERMAID EXPORT ====================

    public static string ExportToMermaidMindmap(MindMapDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine("mindmap");
        WriteMermaidMindmapNode(sb, doc.Root, depth: 1, isRoot: true);
        return sb.ToString();
    }

    private static void WriteMermaidMindmapNode(StringBuilder sb, TopicNode node, int depth, bool isRoot)
    {
        var indent = new string(' ', depth * 2);
        var label = EscapeMermaidText(FormatNodeDisplayLabel(node));
        if (isRoot)
        {
            sb.AppendLine($"{indent}root((\"{label}\"))");
        }
        else if (depth == 2)
        {
            sb.AppendLine($"{indent}(\"{label}\")");
        }
        else
        {
            sb.AppendLine($"{indent}[\"{label}\"]");
        }

        foreach (var child in node.Children)
        {
            WriteMermaidMindmapNode(sb, child, depth + 1, isRoot: false);
        }
    }

    public static string ExportToMermaidFlowchart(MindMapDocument doc)
    {
        var sb = new StringBuilder();
        var direction = doc.Layout == LayoutMode.OrgChart ? "TD" : "LR";
        sb.AppendLine($"flowchart {direction}");

        var theme = MindMapTheme.GetByName(doc.ThemeName);
        var idMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var counter = 0;

        string GetMermaidId(string nodeId)
        {
            if (!idMap.TryGetValue(nodeId, out var mid))
            {
                mid = $"n{counter++}";
                idMap[nodeId] = mid;
            }
            return mid;
        }

        // Assign IDs to all nodes first
        foreach (var n in TreeOperations.EnumerateAllNodes(doc))
        {
            GetMermaidId(n.Id);
        }

        // Emit node declarations (with shapes)
        void EmitNodes(TopicNode node, int depth)
        {
            var mid = GetMermaidId(node.Id);
            var label = EscapeMermaidText(FormatNodeDisplayLabel(node));
            var shape = node.Style.Shape != TopicShape.Auto
                ? node.Style.Shape
                : depth == 0 ? TopicShape.RoundedRect : depth == 1 ? TopicShape.Pill : TopicShape.Underline;

            var decl = shape switch
            {
                TopicShape.Pill => $"{mid}([\"{label}\"])",
                TopicShape.Ellipse => $"{mid}((\"{label}\"))",
                TopicShape.RoundedRect => $"{mid}(\"{label}\")",
                _ => $"{mid}[\"{label}\"]"
            };
            sb.AppendLine($"  {decl}");

            foreach (var c in node.Children) EmitNodes(c, depth + 1);
        }

        EmitNodes(doc.Root, 0);
        foreach (var f in doc.FloatingTopics) EmitNodes(f, 1);

        sb.AppendLine();

        // Emit tree edges
        var edgeIndex = 0;
        void EmitEdges(TopicNode parent)
        {
            var pMid = GetMermaidId(parent.Id);
            foreach (var child in parent.Children)
            {
                var cMid = GetMermaidId(child.Id);
                sb.AppendLine($"  {pMid} --- {cMid}");
                edgeIndex++;
                EmitEdges(child);
            }
        }

        EmitEdges(doc.Root);
        foreach (var f in doc.FloatingTopics) EmitEdges(f);

        // Emit Boundaries as labeled subgraphs
        if (doc.Boundaries.Count > 0)
        {
            sb.AppendLine();
            for (var i = 0; i < doc.Boundaries.Count; i++)
            {
                var b = doc.Boundaries[i];
                var validIds = b.NodeIds.Where(idMap.ContainsKey).ToList();
                if (validIds.Count == 0) continue;
                var bTitle = string.IsNullOrWhiteSpace(b.Label) ? $"Group {i + 1}" : EscapeMermaidText(b.Label);
                sb.AppendLine($"  subgraph b{i}[\"{bTitle}\"]");
                foreach (var nid in validIds)
                {
                    sb.AppendLine($"    {idMap[nid]}");
                }
                sb.AppendLine("  end");
                if (!string.IsNullOrWhiteSpace(b.BorderColor))
                {
                    sb.AppendLine($"  style b{i} stroke:{b.BorderColor},stroke-dasharray:5 4");
                }
            }
        }

        // Emit Summaries as summary nodes linked from grouped topics
        if (doc.Summaries.Count > 0)
        {
            sb.AppendLine();
            for (var i = 0; i < doc.Summaries.Count; i++)
            {
                var s = doc.Summaries[i];
                var validIds = s.NodeIds.Where(idMap.ContainsKey).ToList();
                if (validIds.Count == 0) continue;
                var sId = $"sum{i}";
                var sLabel = EscapeMermaidText(s.Text);
                sb.AppendLine($"  {sId}[\"{sLabel}\"]");
                foreach (var nid in validIds)
                {
                    sb.AppendLine($"  {idMap[nid]} -.-> {sId}");
                    edgeIndex++;
                }
                sb.AppendLine($"  style {sId} fill:{s.Color},color:#FFFFFF,stroke:{s.Color}");
            }
        }

        // Emit Cross-topic Relationships with labels, line style & color
        var linkStyles = new List<(int Index, string Color, double Width)>();
        if (doc.Relationships.Count > 0)
        {
            sb.AppendLine();
            foreach (var rel in doc.Relationships)
            {
                if (!idMap.TryGetValue(rel.SourceId, out var sMid) || !idMap.TryGetValue(rel.TargetId, out var tMid))
                    continue;

                var dashed = rel.LineStyle != LinePattern.Solid;
                var hasStart = rel.StartEnding != LineEnding.None;
                var hasEnd = rel.EndEnding != LineEnding.None;

                var startTok = rel.StartEnding switch
                {
                    LineEnding.Circle => "o",
                    LineEnding.None => "",
                    _ => "<"
                };
                var endTok = rel.EndEnding switch
                {
                    LineEnding.Circle => "o",
                    LineEnding.None => "",
                    _ => ">"
                };

                string arrow;
                if (string.IsNullOrWhiteSpace(rel.Label))
                {
                    arrow = dashed
                        ? $"{startTok}-.-{endTok}"
                        : $"{startTok}---{endTok}";
                    if (!hasStart && !hasEnd) arrow = dashed ? "-.-" : "---";
                    else if (!hasStart && hasEnd) arrow = dashed ? $"-.-{endTok}" : $"--{endTok}";
                    sb.AppendLine($"  {sMid} {arrow} {tMid}");
                }
                else
                {
                    var lbl = EscapeMermaidText(rel.Label);
                    arrow = dashed
                        ? (hasStart ? $"{startTok}-. \"{lbl}\" .-{endTok}" : $"-. \"{lbl}\" .-{endTok}")
                        : (hasStart ? $"{startTok}-- \"{lbl}\" --{endTok}" : $"-- \"{lbl}\" --{endTok}");
                    sb.AppendLine($"  {sMid} {arrow} {tMid}");
                }

                linkStyles.Add((edgeIndex, rel.Color, rel.Thickness));
                edgeIndex++;
            }
        }

        // Emit node colors & clickable links
        sb.AppendLine();
        sb.AppendLine($"  style {GetMermaidId(doc.Root.Id)} fill:{theme.RootFillStart},stroke:{theme.RootBorder},color:{theme.RootText}");
        for (var i = 0; i < doc.Root.Children.Count; i++)
        {
            var branch = doc.Root.Children[i];
            var bFill = branch.Style.FillColor
                        ?? (doc.ColoredBranches && theme.BranchPalette.Length > 0
                            ? theme.BranchPalette[i % theme.BranchPalette.Length]
                            : theme.MainBranchFillStart);
            var bText = branch.Style.TextColor ?? theme.MainBranchText;
            sb.AppendLine($"  style {GetMermaidId(branch.Id)} fill:{bFill},stroke:{bFill},color:{bText}");
        }

        foreach (var n in TreeOperations.EnumerateAllNodes(doc))
        {
            if (n.Id != doc.Root.Id && !doc.Root.Children.Contains(n) && !string.IsNullOrWhiteSpace(n.Style.FillColor))
            {
                var tc = n.Style.TextColor ?? theme.SubtopicText;
                sb.AppendLine($"  style {GetMermaidId(n.Id)} fill:{n.Style.FillColor},color:{tc}");
            }
            if (!string.IsNullOrWhiteSpace(n.Hyperlink) &&
                (n.Hyperlink.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 n.Hyperlink.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                sb.AppendLine($"  click {GetMermaidId(n.Id)} \"{n.Hyperlink}\" _blank");
            }
        }

        foreach (var (idx, color, width) in linkStyles)
        {
            sb.AppendLine($"  linkStyle {idx} stroke:{color},stroke-width:{width:0.0}px");
        }

        return sb.ToString();
    }

    private static string FormatNodeDisplayLabel(TopicNode node)
    {
        var prefix = node.IsTask ? (node.IsCompleted ? "[x] " : "[ ] ") : string.Empty;
        var text = string.IsNullOrWhiteSpace(node.Text) ? "Topic" : node.Text;
        if (node.Labels.Count > 0)
        {
            text += " [" + string.Join(", ", node.Labels) + "]";
        }
        return prefix + text;
    }

    private static string EscapeMermaidText(string raw)
    {
        return raw
            .Replace("\r\n", "\n")
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "#quot;")
            .Replace("\n", "<br/>");
    }

    public static MindMapDocument CreateStarterDocument()
    {
        var doc = new MindMapDocument
        {
            Title = "New Mind Map",
            ThemeName = "Mindomo Classic",
            Layout = LayoutMode.MindomoBalanced,
            Root = new TopicNode { Text = "Central Topic" }
        };

        var mainRight1 = new TopicNode
        {
            Text = "Key Goals",
            Side = BranchSide.Right,
            Children =
            {
                new TopicNode
                {
                    Text = "Planning",
                    Children =
                    {
                        new TopicNode { Text = "Press Tab to add a subtopic" },
                        new TopicNode { Text = "Press Enter to add a sibling" }
                    }
                },
                new TopicNode
                {
                    Text = "Execution",
                    IsTask = true,
                    Children =
                    {
                        new TopicNode { Text = "Press F2 or start typing to edit", IsTask = true },
                        new TopicNode { Text = "Press Space to collapse / expand" }
                    }
                }
            }
        };

        var mainRight2 = new TopicNode
        {
            Text = "Resources",
            Side = BranchSide.Right,
            Children =
            {
                new TopicNode { Text = "Notes (Shift+F2)", Notes = "Attach detailed notes to any topic.\nThey are saved locally in your .mmap file." },
                new TopicNode { Text = "Hyperlinks (Shift+F3)", Hyperlink = "https://github.com" }
            }
        };

        var mainLeft1 = new TopicNode
        {
            Text = "Shortcuts",
            Side = BranchSide.Left,
            Children =
            {
                new TopicNode { Text = "Ctrl+1/2/3/4 — Fold levels" },
                new TopicNode { Text = "Alt+Shift+D — Toggle boundary" },
                new TopicNode { Text = "Ctrl+L — Draw relationship" }
            }
        };

        var mainLeft2 = new TopicNode
        {
            Text = "Local First",
            Side = BranchSide.Left,
            Children =
            {
                new TopicNode { Text = "Saved as local .mmap JSON" },
                new TopicNode { Text = "Export to PNG or Markdown" }
            }
        };

        doc.Root.Children.Add(mainRight1);
        doc.Root.Children.Add(mainRight2);
        doc.Root.Children.Add(mainLeft1);
        doc.Root.Children.Add(mainLeft2);

        return doc;
    }
}
