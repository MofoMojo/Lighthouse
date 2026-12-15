using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MindMapper.Models;

namespace MindMapper.Services;

public static partial class XMindService
{
    private static readonly XNamespace XMapNs = "urn:xmind:xmap:xmlns:content:2.0";
    private static readonly XNamespace XLinkNs = "http://www.w3.org/1999/xlink";
    private static readonly XNamespace SvgNs = "http://www.w3.org/2000/svg";
    private static readonly XNamespace ManifestNs = "urn:xmind:xmap:xmlns:manifest:1.0";
    private static readonly XNamespace MetaNs = "urn:xmind:xmap:xmlns:meta:2.0";

    [GeneratedRegex(@"\((\d+)\s*,\s*(\d+)\)")]
    private static partial Regex RangeRegex();

    public static MindMapDocument Import(string filePath)
    {
        using var zip = ZipFile.OpenRead(filePath);

        var jsonEntry = zip.GetEntry("content.json");
        if (jsonEntry != null)
        {
            using var reader = new StreamReader(jsonEntry.Open(), Encoding.UTF8);
            return ImportFromContentJson(reader.ReadToEnd(), Path.GetFileNameWithoutExtension(filePath));
        }

        var xmlEntry = zip.GetEntry("content.xml");
        if (xmlEntry != null)
        {
            using var stream = xmlEntry.Open();
            var xdoc = XDocument.Load(stream);
            return ImportFromContentXml(xdoc, Path.GetFileNameWithoutExtension(filePath));
        }

        throw new InvalidDataException("Not a valid .xmind archive: neither content.json nor content.xml was found.");
    }

    // ==================== XMIND 8 XML IMPORT ====================

    public static MindMapDocument ImportFromContentXml(XDocument xdoc, string fallbackTitle)
    {
        var sheet = xdoc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "sheet")
                    ?? throw new InvalidDataException("No <sheet> element found in XMind content.xml.");

        var rootEl = sheet.Elements().FirstOrDefault(e => e.Name.LocalName == "topic")
                     ?? throw new InvalidDataException("No root <topic> element found in XMind sheet.");

        var doc = new MindMapDocument
        {
            Title = fallbackTitle,
            ThemeName = "Mindomo Classic",
            Layout = MapStructureClass((string?)rootEl.Attribute("structure-class"))
        };

        var idMap = new Dictionary<string, TopicNode>(StringComparer.Ordinal);
        var summaryTopicTextById = new Dictionary<string, string>(StringComparer.Ordinal);

        // Extract XMind right-number extension so L1 children preserve Left/Right split
        int? rightNumber = null;
        var rightNumEl = rootEl.Descendants().FirstOrDefault(e => e.Name.LocalName == "right-number");
        if (rightNumEl != null && int.TryParse(rightNumEl.Value.Trim(), out var rn))
        {
            rightNumber = rn;
        }

        doc.Root = ParseXmlTopic(rootEl, isRoot: true, rightNumber, doc, idMap, summaryTopicTextById);

        var sheetTitle = sheet.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim();
        var rootTitle = doc.Root.Text.Replace("\r\n", " ").Replace("\n", " ").Trim();
        doc.Title = !string.IsNullOrWhiteSpace(rootTitle) ? rootTitle :
                    !string.IsNullOrWhiteSpace(sheetTitle) ? sheetTitle : fallbackTitle;

        // Parse sheet-level relationships
        var relsEl = sheet.Elements().FirstOrDefault(e => e.Name.LocalName == "relationships");
        if (relsEl != null)
        {
            foreach (var relEl in relsEl.Elements().Where(e => e.Name.LocalName == "relationship"))
            {
                var end1 = (string?)relEl.Attribute("end1");
                var end2 = (string?)relEl.Attribute("end2");
                if (string.IsNullOrEmpty(end1) || string.IsNullOrEmpty(end2)) continue;
                if (!idMap.TryGetValue(end1, out var src) || !idMap.TryGetValue(end2, out var dst)) continue;

                var relTitle = relEl.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim() ?? string.Empty;
                var rel = new TopicRelationship
                {
                    SourceId = src.Id,
                    TargetId = dst.Id,
                    Label = relTitle
                };

                // Optional control point offset from XMind
                var cpEl = relEl.Descendants().FirstOrDefault(e => e.Name.LocalName == "control-point");
                var posEl = cpEl?.Elements().FirstOrDefault(e => e.Name.LocalName == "position");
                if (posEl != null)
                {
                    var xAttr = posEl.Attributes().FirstOrDefault(a => a.Name.LocalName == "x")?.Value;
                    var yAttr = posEl.Attributes().FirstOrDefault(a => a.Name.LocalName == "y")?.Value;
                    if (double.TryParse(xAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var cx) &&
                        double.TryParse(yAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var cy))
                    {
                        rel.ControlOffsetX = cx;
                        rel.ControlOffsetY = cy;
                    }
                }

                doc.Relationships.Add(rel);
            }
        }

        return doc;
    }

    private static TopicNode ParseXmlTopic(
        XElement el,
        bool isRoot,
        int? rightNumber,
        MindMapDocument doc,
        Dictionary<string, TopicNode> idMap,
        Dictionary<string, string> summaryTopicTextById)
    {
        var origId = (string?)el.Attribute("id");
        var title = el.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim();
        var href = el.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value ?? string.Empty;
        var folded = string.Equals((string?)el.Attribute("branch"), "folded", StringComparison.OrdinalIgnoreCase);

        var node = new TopicNode
        {
            Id = string.IsNullOrWhiteSpace(origId) ? Guid.NewGuid().ToString("N") : origId,
            Text = string.IsNullOrWhiteSpace(title) ? "Topic" : title,
            IsCollapsed = folded,
            Hyperlink = href
        };

        if (!string.IsNullOrWhiteSpace(origId))
        {
            idMap[origId] = node;
        }

        // Notes (plain preferred, fallback to stripped html)
        var notesEl = el.Elements().FirstOrDefault(e => e.Name.LocalName == "notes");
        if (notesEl != null)
        {
            var plain = notesEl.Elements().FirstOrDefault(e => e.Name.LocalName == "plain")?.Value;
            if (!string.IsNullOrWhiteSpace(plain))
            {
                node.Notes = plain.Trim();
            }
            else
            {
                var html = notesEl.Elements().FirstOrDefault(e => e.Name.LocalName == "html")?.Value;
                if (!string.IsNullOrWhiteSpace(html)) node.Notes = html.Trim();
            }
        }

        // Labels / Tags
        var labelsEl = el.Elements().FirstOrDefault(e => e.Name.LocalName == "labels");
        if (labelsEl != null)
        {
            foreach (var lbl in labelsEl.Elements().Where(e => e.Name.LocalName == "label"))
            {
                var t = lbl.Value.Trim();
                if (!string.IsNullOrEmpty(t)) node.Labels.Add(t);
            }
        }

        // Markers -> Icons / Tasks
        var markersEl = el.Elements().FirstOrDefault(e => e.Name.LocalName == "marker-refs");
        if (markersEl != null)
        {
            foreach (var m in markersEl.Elements().Where(e => e.Name.LocalName == "marker-ref"))
            {
                ApplyXMindMarker(node, (string?)m.Attribute("marker-id"));
            }
        }

        // Children: attached, detached (floating), summary
        var childrenEl = el.Elements().FirstOrDefault(e => e.Name.LocalName == "children");
        if (childrenEl != null)
        {
            foreach (var topicsGroup in childrenEl.Elements().Where(e => e.Name.LocalName == "topics"))
            {
                var groupType = (string?)topicsGroup.Attribute("type") ?? "attached";
                if (string.Equals(groupType, "attached", StringComparison.OrdinalIgnoreCase))
                {
                    var childIdx = 0;
                    foreach (var childEl in topicsGroup.Elements().Where(e => e.Name.LocalName == "topic"))
                    {
                        var childNode = ParseXmlTopic(childEl, false, null, doc, idMap, summaryTopicTextById);
                        if (isRoot && rightNumber.HasValue)
                        {
                            childNode.Side = childIdx < rightNumber.Value ? BranchSide.Right : BranchSide.Left;
                        }
                        node.Children.Add(childNode);
                        childIdx++;
                    }
                }
                else if (string.Equals(groupType, "detached", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var floatEl in topicsGroup.Elements().Where(e => e.Name.LocalName == "topic"))
                    {
                        var floatNode = ParseXmlTopic(floatEl, false, null, doc, idMap, summaryTopicTextById);
                        var posEl = floatEl.Elements().FirstOrDefault(e => e.Name.LocalName == "position");
                        if (posEl != null)
                        {
                            var xAttr = posEl.Attributes().FirstOrDefault(a => a.Name.LocalName == "x")?.Value;
                            var yAttr = posEl.Attributes().FirstOrDefault(a => a.Name.LocalName == "y")?.Value;
                            if (double.TryParse(xAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var fx)) floatNode.FloatingX = fx;
                            if (double.TryParse(yAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var fy)) floatNode.FloatingY = fy;
                        }
                        doc.FloatingTopics.Add(floatNode);
                    }
                }
                else if (string.Equals(groupType, "summary", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var sumEl in topicsGroup.Elements().Where(e => e.Name.LocalName == "topic"))
                    {
                        var sumId = (string?)sumEl.Attribute("id");
                        var sumTitle = sumEl.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim() ?? "Summary";
                        if (!string.IsNullOrEmpty(sumId))
                        {
                            summaryTopicTextById[sumId] = sumTitle;
                        }
                    }
                }
            }
        }

        // Boundaries on this topic's children
        var boundariesEl = el.Elements().FirstOrDefault(e => e.Name.LocalName == "boundaries");
        if (boundariesEl != null)
        {
            foreach (var bEl in boundariesEl.Elements().Where(e => e.Name.LocalName == "boundary"))
            {
                var range = (string?)bEl.Attribute("range") ?? string.Empty;
                var bTitle = bEl.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value?.Trim() ?? string.Empty;
                var targetIds = ResolveRangeToNodeIds(node, range, doc.Root.Id);
                if (targetIds.Count > 0)
                {
                    doc.Boundaries.Add(new TopicBoundary
                    {
                        NodeIds = targetIds,
                        Label = bTitle
                    });
                }
            }
        }

        // Summaries on this topic's children
        var summariesEl = el.Elements().FirstOrDefault(e => e.Name.LocalName == "summaries");
        if (summariesEl != null)
        {
            foreach (var sEl in summariesEl.Elements().Where(e => e.Name.LocalName == "summary"))
            {
                var range = (string?)sEl.Attribute("range") ?? string.Empty;
                var topicId = (string?)sEl.Attribute("topic-id") ?? string.Empty;
                var targetIds = ResolveRangeToNodeIds(node, range, doc.Root.Id);
                if (targetIds.Count > 0)
                {
                    var sumText = summaryTopicTextById.TryGetValue(topicId, out var t) ? t : "Summary";
                    doc.Summaries.Add(new TopicSummary
                    {
                        NodeIds = targetIds,
                        Text = sumText
                    });
                }
            }
        }

        return node;
    }

    // ==================== MODERN XMIND JSON IMPORT ====================

    public static MindMapDocument ImportFromContentJson(string json, string fallbackTitle)
    {
        using var jdoc = JsonDocument.Parse(json);
        var rootArr = jdoc.RootElement;
        if (rootArr.ValueKind != JsonValueKind.Array || rootArr.GetArrayLength() == 0)
        {
            throw new InvalidDataException("Invalid XMind content.json: expected non-empty array of sheets.");
        }

        var sheet = rootArr[0];
        if (!sheet.TryGetProperty("rootTopic", out var rootTopicEl))
        {
            throw new InvalidDataException("Invalid XMind content.json: missing rootTopic.");
        }

        var doc = new MindMapDocument
        {
            Title = sheet.TryGetProperty("title", out var st) ? (st.GetString() ?? fallbackTitle) : fallbackTitle,
            ThemeName = "Mindomo Classic",
            Layout = rootTopicEl.TryGetProperty("structureClass", out var sc)
                ? MapStructureClass(sc.GetString())
                : LayoutMode.MindomoBalanced
        };

        var idMap = new Dictionary<string, TopicNode>(StringComparer.Ordinal);
        var summaryTexts = new Dictionary<string, string>(StringComparer.Ordinal);

        doc.Root = ParseJsonTopic(rootTopicEl, doc, idMap, summaryTexts);
        if (!string.IsNullOrWhiteSpace(doc.Root.Text))
        {
            doc.Title = doc.Root.Text.Replace("\n", " ").Trim();
        }

        if (sheet.TryGetProperty("relationships", out var rels) && rels.ValueKind == JsonValueKind.Array)
        {
            foreach (var relEl in rels.EnumerateArray())
            {
                var e1 = relEl.TryGetProperty("end1Id", out var p1) ? p1.GetString() : null;
                var e2 = relEl.TryGetProperty("end2Id", out var p2) ? p2.GetString() : null;
                if (e1 == null || e2 == null) continue;
                if (!idMap.TryGetValue(e1, out var src) || !idMap.TryGetValue(e2, out var dst)) continue;

                var label = relEl.TryGetProperty("title", out var lt) ? (lt.GetString() ?? string.Empty) : string.Empty;
                doc.Relationships.Add(new TopicRelationship
                {
                    SourceId = src.Id,
                    TargetId = dst.Id,
                    Label = label
                });
            }
        }

        return doc;
    }

    private static TopicNode ParseJsonTopic(
        JsonElement el,
        MindMapDocument doc,
        Dictionary<string, TopicNode> idMap,
        Dictionary<string, string> summaryTexts)
    {
        var origId = el.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        var title = el.TryGetProperty("title", out var titleProp) ? titleProp.GetString() : "Topic";
        var href = el.TryGetProperty("href", out var hrefProp) ? (hrefProp.GetString() ?? string.Empty) : string.Empty;
        var folded = el.TryGetProperty("branch", out var brProp) && string.Equals(brProp.GetString(), "folded", StringComparison.OrdinalIgnoreCase);

        var node = new TopicNode
        {
            Id = string.IsNullOrWhiteSpace(origId) ? Guid.NewGuid().ToString("N") : origId!,
            Text = string.IsNullOrWhiteSpace(title) ? "Topic" : title!,
            IsCollapsed = folded,
            Hyperlink = href
        };

        if (!string.IsNullOrWhiteSpace(origId)) idMap[origId!] = node;

        if (el.TryGetProperty("notes", out var notesEl) &&
            notesEl.TryGetProperty("plain", out var plainEl) &&
            plainEl.TryGetProperty("content", out var contentEl))
        {
            node.Notes = contentEl.GetString()?.Trim() ?? string.Empty;
        }

        if (el.TryGetProperty("labels", out var labelsEl) && labelsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var l in labelsEl.EnumerateArray())
            {
                var s = l.GetString()?.Trim();
                if (!string.IsNullOrEmpty(s)) node.Labels.Add(s);
            }
        }

        if (el.TryGetProperty("markers", out var markersEl) && markersEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in markersEl.EnumerateArray())
            {
                if (m.TryGetProperty("markerId", out var mid)) ApplyXMindMarker(node, mid.GetString());
            }
        }

        if (el.TryGetProperty("children", out var childrenEl) && childrenEl.ValueKind == JsonValueKind.Object)
        {
            if (childrenEl.TryGetProperty("attached", out var attached) && attached.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in attached.EnumerateArray())
                {
                    node.Children.Add(ParseJsonTopic(c, doc, idMap, summaryTexts));
                }
            }
            if (childrenEl.TryGetProperty("detached", out var detached) && detached.ValueKind == JsonValueKind.Array)
            {
                foreach (var f in detached.EnumerateArray())
                {
                    var fn = ParseJsonTopic(f, doc, idMap, summaryTexts);
                    if (f.TryGetProperty("position", out var pos))
                    {
                        if (pos.TryGetProperty("x", out var px) && px.TryGetDouble(out var x)) fn.FloatingX = x;
                        if (pos.TryGetProperty("y", out var py) && py.TryGetDouble(out var y)) fn.FloatingY = y;
                    }
                    doc.FloatingTopics.Add(fn);
                }
            }
            if (childrenEl.TryGetProperty("summary", out var sums) && sums.ValueKind == JsonValueKind.Array)
            {
                foreach (var s in sums.EnumerateArray())
                {
                    var sid = s.TryGetProperty("id", out var sp) ? sp.GetString() : null;
                    var stitle = s.TryGetProperty("title", out var tp) ? tp.GetString() : "Summary";
                    if (!string.IsNullOrEmpty(sid)) summaryTexts[sid!] = stitle ?? "Summary";
                }
            }
        }

        if (el.TryGetProperty("boundaries", out var bArr) && bArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in bArr.EnumerateArray())
            {
                var range = b.TryGetProperty("range", out var rp) ? (rp.GetString() ?? string.Empty) : string.Empty;
                var bTitle = b.TryGetProperty("title", out var bt) ? (bt.GetString() ?? string.Empty) : string.Empty;
                var targetIds = ResolveRangeToNodeIds(node, range, doc.Root?.Id ?? string.Empty);
                if (targetIds.Count > 0) doc.Boundaries.Add(new TopicBoundary { NodeIds = targetIds, Label = bTitle });
            }
        }

        if (el.TryGetProperty("summaries", out var sArr) && sArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in sArr.EnumerateArray())
            {
                var range = s.TryGetProperty("range", out var rp) ? (rp.GetString() ?? string.Empty) : string.Empty;
                var tid = s.TryGetProperty("topicId", out var tp) ? (tp.GetString() ?? string.Empty) : string.Empty;
                var targetIds = ResolveRangeToNodeIds(node, range, doc.Root?.Id ?? string.Empty);
                if (targetIds.Count > 0)
                {
                    doc.Summaries.Add(new TopicSummary
                    {
                        NodeIds = targetIds,
                        Text = summaryTexts.TryGetValue(tid, out var st) ? st : "Summary"
                    });
                }
            }
        }

        return node;
    }

    // ==================== DUAL-FORMAT XMIND EXPORT (XML + JSON) ====================

    public static void Export(MindMapDocument doc, string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(filePath)) File.Delete(filePath);

        using var zip = ZipFile.Open(filePath, ZipArchiveMode.Create);

        // 1. XMind 8 XML (content.xml + meta.xml + META-INF/manifest.xml)
        WriteEntry(zip, "content.xml", BuildContentXml(doc).ToString());
        WriteEntry(zip, "meta.xml", new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(MetaNs + "meta",
                new XAttribute("version", "2.0"),
                new XElement(MetaNs + "Creator",
                    new XElement(MetaNs + "Name", "MindMapper"),
                    new XElement(MetaNs + "Version", "1.0")))).ToString());
        WriteEntry(zip, "META-INF/manifest.xml", new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(ManifestNs + "manifest",
                new XElement(ManifestNs + "file-entry", new XAttribute("full-path", "content.xml"), new XAttribute("media-type", "text/xml")),
                new XElement(ManifestNs + "file-entry", new XAttribute("full-path", "meta.xml"), new XAttribute("media-type", "text/xml")),
                new XElement(ManifestNs + "file-entry", new XAttribute("full-path", "META-INF/"), new XAttribute("media-type", "")),
                new XElement(ManifestNs + "file-entry", new XAttribute("full-path", "META-INF/manifest.xml"), new XAttribute("media-type", "text/xml")))).ToString());

        // 2. Modern XMind ZEN / 2020+ JSON (content.json + metadata.json + manifest.json)
        WriteEntry(zip, "content.json", BuildContentJson(doc));
        WriteEntry(zip, "metadata.json", JsonSerializer.Serialize(new { creator = new { name = "MindMapper", version = "1.0" } }));
        WriteEntry(zip, "manifest.json", JsonSerializer.Serialize(new
        {
            file_entries = new Dictionary<string, object>
            {
                ["content.json"] = new { },
                ["metadata.json"] = new { }
            }
        }));
    }

    private static XDocument BuildContentXml(MindMapDocument doc)
    {
        var sheetId = Guid.NewGuid().ToString("N");

        // Order root children so Right-side branches come first and record right-number extension
        var orderedRight = doc.Root.Children.Where(c => c.EffectiveSide == BranchSide.Right || c.Side == BranchSide.Right).ToList();
        var orderedLeft = doc.Root.Children.Where(c => !orderedRight.Contains(c)).ToList();
        var orderedRootChildren = orderedRight.Concat(orderedLeft).ToList();

        var rootTopicEl = BuildXmlTopic(doc.Root, isRoot: true, orderedRootChildren, doc);

        if (doc.Layout == LayoutMode.MindomoBalanced && orderedRight.Count > 0)
        {
            rootTopicEl.Add(new XElement(XMapNs + "extensions",
                new XElement(XMapNs + "extension",
                    new XAttribute("provider", "org.xmind.ui.map.unbalanced"),
                    new XElement(XMapNs + "content",
                        new XElement(XMapNs + "right-number", orderedRight.Count.ToString(CultureInfo.InvariantCulture))))));
        }

        var sheetEl = new XElement(XMapNs + "sheet",
            new XAttribute("id", sheetId),
            rootTopicEl,
            new XElement(XMapNs + "title", doc.Title));

        if (doc.Relationships.Count > 0)
        {
            var relsEl = new XElement(XMapNs + "relationships");
            foreach (var rel in doc.Relationships)
            {
                var relEl = new XElement(XMapNs + "relationship",
                    new XAttribute("id", rel.Id),
                    new XAttribute("end1", rel.SourceId),
                    new XAttribute("end2", rel.TargetId));
                if (!string.IsNullOrWhiteSpace(rel.Label))
                {
                    relEl.Add(new XElement(XMapNs + "title", rel.Label));
                }
                if (rel.ControlOffsetX.HasValue && rel.ControlOffsetY.HasValue)
                {
                    relEl.Add(new XElement(XMapNs + "control-points",
                        new XElement(XMapNs + "control-point",
                            new XAttribute("index", "0"),
                            new XElement(XMapNs + "position",
                                new XAttribute(SvgNs + "x", Math.Round(rel.ControlOffsetX.Value, 1).ToString(CultureInfo.InvariantCulture)),
                                new XAttribute(SvgNs + "y", Math.Round(rel.ControlOffsetY.Value, 1).ToString(CultureInfo.InvariantCulture))))));
                }
                relsEl.Add(relEl);
            }
            sheetEl.Add(relsEl);
        }

        return new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(XMapNs + "xmap-content",
                new XAttribute(XNamespace.Xmlns + "xlink", XLinkNs),
                new XAttribute(XNamespace.Xmlns + "svg", SvgNs),
                new XAttribute("version", "2.0"),
                sheetEl));
    }

    private static XElement BuildXmlTopic(TopicNode node, bool isRoot, List<TopicNode>? overrideChildren, MindMapDocument doc)
    {
        var el = new XElement(XMapNs + "topic", new XAttribute("id", node.Id));
        if (isRoot)
        {
            el.Add(new XAttribute("structure-class", ToStructureClass(doc.Layout)));
        }
        if (node.IsCollapsed) el.Add(new XAttribute("branch", "folded"));
        if (!string.IsNullOrWhiteSpace(node.Hyperlink)) el.Add(new XAttribute(XLinkNs + "href", node.Hyperlink));

        el.Add(new XElement(XMapNs + "title", node.Text));

        if (!string.IsNullOrWhiteSpace(node.Notes))
        {
            el.Add(new XElement(XMapNs + "notes", new XElement(XMapNs + "plain", node.Notes)));
        }

        if (node.Labels.Count > 0)
        {
            el.Add(new XElement(XMapNs + "labels", node.Labels.Select(l => new XElement(XMapNs + "label", l))));
        }

        var markers = ToXMindMarkers(node);
        if (markers.Count > 0)
        {
            el.Add(new XElement(XMapNs + "marker-refs",
                markers.Select(m => new XElement(XMapNs + "marker-ref", new XAttribute("marker-id", m)))));
        }

        var children = overrideChildren ?? node.Children;
        var summaryTopicsToEmit = new List<(TopicSummary Summary, string SummaryTopicId, string Range)>();
        var boundariesToEmit = new List<(TopicBoundary Boundary, string Range)>();

        if (children.Count > 0)
        {
            foreach (var b in doc.Boundaries)
            {
                var range = TryBuildChildRange(children, b.NodeIds);
                if (range != null) boundariesToEmit.Add((b, range));
            }
            foreach (var s in doc.Summaries)
            {
                var range = TryBuildChildRange(children, s.NodeIds);
                if (range != null) summaryTopicsToEmit.Add((s, Guid.NewGuid().ToString("N"), range));
            }
        }

        var hasAttached = children.Count > 0;
        var hasDetached = isRoot && doc.FloatingTopics.Count > 0;
        var hasSummary = summaryTopicsToEmit.Count > 0;

        if (hasAttached || hasDetached || hasSummary)
        {
            var childrenEl = new XElement(XMapNs + "children");
            if (hasAttached)
            {
                var attachedEl = new XElement(XMapNs + "topics", new XAttribute("type", "attached"));
                foreach (var c in children) attachedEl.Add(BuildXmlTopic(c, false, null, doc));
                childrenEl.Add(attachedEl);
            }
            if (hasDetached)
            {
                var detachedEl = new XElement(XMapNs + "topics", new XAttribute("type", "detached"));
                foreach (var f in doc.FloatingTopics)
                {
                    var fe = BuildXmlTopic(f, false, null, doc);
                    fe.Add(new XElement(XMapNs + "position",
                        new XAttribute(SvgNs + "x", Math.Round(f.FloatingX, 1).ToString(CultureInfo.InvariantCulture)),
                        new XAttribute(SvgNs + "y", Math.Round(f.FloatingY, 1).ToString(CultureInfo.InvariantCulture))));
                    detachedEl.Add(fe);
                }
                childrenEl.Add(detachedEl);
            }
            if (hasSummary)
            {
                var sumTopicsEl = new XElement(XMapNs + "topics", new XAttribute("type", "summary"));
                foreach (var (s, sid, _) in summaryTopicsToEmit)
                {
                    sumTopicsEl.Add(new XElement(XMapNs + "topic",
                        new XAttribute("id", sid),
                        new XElement(XMapNs + "title", s.Text)));
                }
                childrenEl.Add(sumTopicsEl);
            }
            el.Add(childrenEl);
        }

        if (boundariesToEmit.Count > 0)
        {
            var bEl = new XElement(XMapNs + "boundaries");
            foreach (var (b, range) in boundariesToEmit)
            {
                var item = new XElement(XMapNs + "boundary", new XAttribute("id", b.Id), new XAttribute("range", range));
                if (!string.IsNullOrWhiteSpace(b.Label)) item.Add(new XElement(XMapNs + "title", b.Label));
                bEl.Add(item);
            }
            el.Add(bEl);
        }

        if (summaryTopicsToEmit.Count > 0)
        {
            var sEl = new XElement(XMapNs + "summaries");
            foreach (var (s, sid, range) in summaryTopicsToEmit)
            {
                sEl.Add(new XElement(XMapNs + "summary",
                    new XAttribute("id", s.Id),
                    new XAttribute("range", range),
                    new XAttribute("topic-id", sid)));
            }
            el.Add(sEl);
        }

        return el;
    }

    private static string BuildContentJson(MindMapDocument doc)
    {
        object BuildTopicObj(TopicNode node, bool isRoot)
        {
            var dict = new Dictionary<string, object>
            {
                ["id"] = node.Id,
                ["class"] = "topic",
                ["title"] = node.Text
            };

            if (isRoot) dict["structureClass"] = ToStructureClass(doc.Layout);
            if (node.IsCollapsed) dict["branch"] = "folded";
            if (!string.IsNullOrWhiteSpace(node.Hyperlink)) dict["href"] = node.Hyperlink;
            if (!string.IsNullOrWhiteSpace(node.Notes)) dict["notes"] = new { plain = new { content = node.Notes } };
            if (node.Labels.Count > 0) dict["labels"] = node.Labels;

            var markers = ToXMindMarkers(node);
            if (markers.Count > 0) dict["markers"] = markers.Select(m => new { markerId = m }).ToList();

            var childrenObj = new Dictionary<string, object>();
            if (node.Children.Count > 0)
            {
                childrenObj["attached"] = node.Children.Select(c => BuildTopicObj(c, false)).ToList();
            }
            if (isRoot && doc.FloatingTopics.Count > 0)
            {
                childrenObj["detached"] = doc.FloatingTopics.Select(f =>
                {
                    var fd = (Dictionary<string, object>)BuildTopicObj(f, false);
                    fd["position"] = new { x = Math.Round(f.FloatingX, 1), y = Math.Round(f.FloatingY, 1) };
                    return fd;
                }).ToList();
            }
            if (childrenObj.Count > 0) dict["children"] = childrenObj;

            return dict;
        }

        var sheetObj = new Dictionary<string, object>
        {
            ["id"] = Guid.NewGuid().ToString("N"),
            ["class"] = "sheet",
            ["title"] = doc.Title,
            ["rootTopic"] = BuildTopicObj(doc.Root, true)
        };

        if (doc.Relationships.Count > 0)
        {
            sheetObj["relationships"] = doc.Relationships.Select(r => new
            {
                id = r.Id,
                end1Id = r.SourceId,
                end2Id = r.TargetId,
                title = r.Label
            }).ToList();
        }

        return JsonSerializer.Serialize(new[] { sheetObj }, new JsonSerializerOptions { WriteIndented = true });
    }

    // ==================== HELPERS ====================

    private static void WriteEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private static LayoutMode MapStructureClass(string? sc)
    {
        if (string.IsNullOrWhiteSpace(sc)) return LayoutMode.MindomoBalanced;
        if (sc.Contains("logic", StringComparison.OrdinalIgnoreCase) || sc.Contains("tree", StringComparison.OrdinalIgnoreCase))
            return LayoutMode.RightTree;
        if (sc.Contains("org-chart", StringComparison.OrdinalIgnoreCase))
            return LayoutMode.OrgChart;
        return LayoutMode.MindomoBalanced;
    }

    private static string ToStructureClass(LayoutMode mode) => mode switch
    {
        LayoutMode.RightTree => "org.xmind.ui.logic.right",
        LayoutMode.OrgChart => "org.xmind.ui.org-chart.down",
        _ => "org.xmind.ui.map.unbalanced"
    };

    private static List<string> ResolveRangeToNodeIds(TopicNode parent, string range, string rootId)
    {
        var ids = new List<string>();
        if (string.Equals(range, "master", StringComparison.OrdinalIgnoreCase))
        {
            if (parent.Id != rootId) ids.Add(parent.Id);
            return ids;
        }

        var match = RangeRegex().Match(range);
        if (!match.Success) return ids;

        var start = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var end = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        for (var i = Math.Max(0, start); i <= Math.Min(parent.Children.Count - 1, end); i++)
        {
            if (parent.Children[i].Id != rootId) ids.Add(parent.Children[i].Id);
        }
        return ids;
    }

    private static string? TryBuildChildRange(List<TopicNode> children, List<string> targetIds)
    {
        var indices = targetIds
            .Select(id => children.FindIndex(c => c.Id == id))
            .Where(i => i >= 0)
            .OrderBy(i => i)
            .ToList();
        if (indices.Count == 0 || indices.Count != targetIds.Count) return null;
        return $"({indices[0]},{indices[^1]})";
    }

    private static void ApplyXMindMarker(TopicNode node, string? markerId)
    {
        if (string.IsNullOrWhiteSpace(markerId)) return;
        switch (markerId)
        {
            case "priority-1": node.Icons.Add("1️⃣"); break;
            case "priority-2": node.Icons.Add("2️⃣"); break;
            case "priority-3": node.Icons.Add("3️⃣"); break;
            case "priority-4": node.Icons.Add("4️⃣"); break;
            case "priority-5": node.Icons.Add("5️⃣"); break;
            case "task-done": node.IsTask = true; node.IsCompleted = true; break;
            case var m when m.StartsWith("task-", StringComparison.OrdinalIgnoreCase): node.IsTask = true; break;
            case var m when m.StartsWith("star-", StringComparison.OrdinalIgnoreCase): node.Icons.Add("⭐"); break;
            case var m when m.StartsWith("flag-", StringComparison.OrdinalIgnoreCase): node.Icons.Add("🚩"); break;
            case "symbol-question": node.Icons.Add("❓"); break;
            case "symbol-exclam": node.Icons.Add("⚠️"); break;
            case "symbol-idea": node.Icons.Add("💡"); break;
        }
    }

    private static List<string> ToXMindMarkers(TopicNode node)
    {
        var list = new List<string>();
        if (node.IsTask) list.Add(node.IsCompleted ? "task-done" : "task-start");
        foreach (var icon in node.Icons)
        {
            var mapped = icon switch
            {
                "1️⃣" => "priority-1",
                "2️⃣" => "priority-2",
                "3️⃣" => "priority-3",
                "4️⃣" => "priority-4",
                "5️⃣" => "priority-5",
                "⭐" => "star-yellow",
                "🚩" => "flag-red",
                "❓" => "symbol-question",
                "⚠️" => "symbol-exclam",
                "💡" => "symbol-idea",
                _ => null
            };
            if (mapped != null) list.Add(mapped);
        }
        return list;
    }
}
