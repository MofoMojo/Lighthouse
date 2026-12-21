using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Lighthouse.Core.Models;

namespace Lighthouse.Core.Markdown;

public sealed class FrontmatterDocument
{
    public Dictionary<string, string> Frontmatter { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Tags { get; set; } = new();
    public string Body { get; set; } = string.Empty;
}

public static partial class MarkdownParser
{
    [GeneratedRegex(@"^(\s*)[-*]\s+\[([ xX])\]\s+(.*)$")]
    private static partial Regex TaskLineRegex();

    [GeneratedRegex(@"^(\s*)[-*]\s+(.*)$")]
    private static partial Regex BulletLineRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\(([^)]+)\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"(?<!\S)@([A-Za-z0-9_-]+)")]
    private static partial Regex ContextRegex();

    [GeneratedRegex(@"(?<!\S)#([A-Za-z0-9_-]+)")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"(?<!\S)due:(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex DueRegex();

    [GeneratedRegex(@"(?<!\S)defer:(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex DeferRegex();

    [GeneratedRegex(@"(?<!\S)done:(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex DoneRegex();

    [GeneratedRegex(@"(?<!\S)requested:(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex RequestedRegex();

    [GeneratedRegex(@"(?<!\S)captured:(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex CapturedRegex();

    [GeneratedRegex(@"(?<!\S)created:(\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex CreatedRegex();

    [GeneratedRegex(@"(?<!\S)waiting:(?:""([^""]+)""|(\S+))")]
    private static partial Regex WaitingRegex();

    [GeneratedRegex(@"(?<!\S)time:([A-Za-z0-9+]+)\b")]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"(?<!\S)energy:(low|med|medium|high)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EnergyRegex();

    [GeneratedRegex(@"(?<!\S)every:([A-Za-z0-9_-]+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EveryRegex();

    [GeneratedRegex(@"(?<!\S)(?:pct|progress):(\d{1,3})%?(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex PercentRegex();

    public static FrontmatterDocument ParseFrontmatter(string content)
    {
        var doc = new FrontmatterDocument();
        var normalized = content.Replace("\r\n", "\n");
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
        {
            doc.Body = content;
            return doc;
        }

        var endIdx = normalized.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (endIdx < 0)
        {
            if (normalized.EndsWith("\n---", StringComparison.Ordinal))
                endIdx = normalized.Length - 4;
            else
            {
                doc.Body = content;
                return doc;
            }
        }

        var fmBlock = normalized[4..endIdx];
        foreach (var rawLine in fmBlock.Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                continue;

            var colon = line.IndexOf(':');
            if (colon <= 0) continue;

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();

            // Strip inline comments not inside quotes
            var commentIdx = value.IndexOf(" #", StringComparison.Ordinal);
            if (commentIdx >= 0 && !value.StartsWith('"'))
                value = value[..commentIdx].Trim();

            value = value.Trim('"', '\'');

            if (string.Equals(key, "tags", StringComparison.OrdinalIgnoreCase))
            {
                var inner = value.Trim('[', ']');
                doc.Tags = inner
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(t => t.Trim('"', '\'', '#'))
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .ToList();
            }
            else
            {
                doc.Frontmatter[key] = value;
            }
        }

        var bodyStart = endIdx + 5;
        doc.Body = bodyStart < normalized.Length ? normalized[bodyStart..].TrimStart('\n') : string.Empty;
        return doc;
    }

    public static string WriteFrontmatter(Dictionary<string, string> fields, IEnumerable<string>? tags, string body)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        foreach (var (k, v) in fields)
        {
            if (string.IsNullOrWhiteSpace(v)) continue;
            var safeVal = v.Contains(':') ? $"\"{v.Replace("\"", "\\\"")}\"" : v;
            sb.AppendLine($"{k}: {safeVal}");
        }
        var tagList = tags?.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (tagList is { Count: > 0 })
        {
            sb.AppendLine($"tags: [{string.Join(", ", tagList)}]");
        }
        sb.AppendLine("---");
        sb.AppendLine();
        sb.Append(body.TrimStart('\r', '\n'));
        if (!body.EndsWith('\n'))
            sb.AppendLine();
        return sb.ToString();
    }

    public static List<GtdTask> ParseTasks(
        string filePath,
        string content,
        GtdListKind defaultKind,
        string? projectSlug = null,
        string? projectTitle = null,
        string? areaSlug = null)
    {
        var tasks = new List<GtdTask>();
        var lines = content.Replace("\r\n", "\n").Split('\n');
        var currentSection = string.Empty;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal))
            {
                currentSection = line.TrimStart('#', ' ').Trim();
                continue;
            }

            var match = TaskLineRegex().Match(line);
            if (!match.Success) continue;

            var isDone = match.Groups[2].Value is "x" or "X";
            var rawText = match.Groups[3].Value;

            var task = new GtdTask
            {
                FilePath = filePath,
                LineIndex = i,
                RawLine = line,
                IsCompleted = isDone,
                SectionHeading = currentSection,
                ListKind = ResolveListKind(defaultKind, currentSection),
                ProjectSlug = projectSlug,
                ProjectTitle = projectTitle,
                AreaSlug = areaSlug
            };

            ParseInlineMetadata(rawText, task);
            if (!string.IsNullOrEmpty(task.WaitingFor))
                task.ListKind = GtdListKind.WaitingFor;

            // Collect optional indented detail lines ("  > ...") immediately following this task
            var detailLines = new List<string>();
            var j = i + 1;
            while (j < lines.Length && IsIndentedDetailLine(lines[j]))
            {
                detailLines.Add(StripDetailPrefix(lines[j]));
                j++;
            }
            if (detailLines.Count > 0)
            {
                task.Details = string.Join("\n", detailLines);
                task.DetailsLineCount = detailLines.Count;
                i = j - 1;
            }

            tasks.Add(task);
        }

        return tasks;
    }

    public static List<InboxItem> ParseInboxItems(string filePath, string content)
    {
        var items = new List<InboxItem>();
        var lines = content.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#') || line.StartsWith('>'))
                continue;
            if (IsIndentedDetailLine(line))
                continue;

            string text;
            var taskMatch = TaskLineRegex().Match(line);
            if (taskMatch.Success)
            {
                if (taskMatch.Groups[2].Value is "x" or "X")
                    continue; // Already processed/completed
                text = taskMatch.Groups[3].Value;
            }
            else
            {
                var bulletMatch = BulletLineRegex().Match(line);
                if (!bulletMatch.Success) continue;
                text = bulletMatch.Groups[2].Value;
            }

            var item = new InboxItem
            {
                FilePath = filePath,
                LineIndex = i,
                RawLine = line
            };

            var capMatch = CapturedRegex().Match(text);
            if (capMatch.Success && DateOnly.TryParse(capMatch.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var capDate))
            {
                item.CapturedDate = capDate;
                text = CapturedRegex().Replace(text, "").Trim();
            }

            // Reuse task metadata parser so draft fields saved in Inbox persist cleanly
            var temp = new GtdTask();
            ParseInlineMetadata(text, temp);
            item.Text = string.IsNullOrWhiteSpace(temp.Title) && temp.Links.Count > 0 ? temp.Links[0].Label : temp.Title;
            item.Context = temp.Context;
            item.DueDate = temp.DueDate;
            item.TimeEstimate = temp.TimeEstimate;
            item.Energy = temp.Energy;
            item.WaitingFor = temp.WaitingFor;
            item.Links = temp.Links;

            var detailLines = new List<string>();
            var j = i + 1;
            while (j < lines.Length && IsIndentedDetailLine(lines[j]))
            {
                detailLines.Add(StripDetailPrefix(lines[j]));
                j++;
            }
            if (detailLines.Count > 0)
            {
                item.Details = string.Join("\n", detailLines);
                item.DetailsLineCount = detailLines.Count;
                i = j - 1;
            }

            if (!string.IsNullOrWhiteSpace(item.Text))
                items.Add(item);
        }

        return items;
    }

    public static List<string> FormatTaskBlock(GtdTask task)
    {
        var result = new List<string> { FormatTaskLine(task) };
        AppendDetailLines(result, task.Details);
        return result;
    }

    public static List<string> FormatInboxBlock(InboxItem item)
    {
        var temp = new GtdTask
        {
            Title = item.Text,
            IsCompleted = false,
            Context = item.Context,
            DueDate = item.DueDate,
            TimeEstimate = item.TimeEstimate,
            Energy = item.Energy,
            WaitingFor = item.WaitingFor,
            Links = item.Links
        };
        var line = FormatTaskLine(temp);
        if (item.CapturedDate.HasValue)
            line += " captured:" + item.CapturedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var result = new List<string> { line };
        AppendDetailLines(result, item.Details);
        return result;
    }

    private static bool IsIndentedDetailLine(string line) =>
        line.StartsWith("  >", StringComparison.Ordinal) || line.StartsWith("\t>", StringComparison.Ordinal);

    private static string StripDetailPrefix(string line)
    {
        var trimmed = line.TrimStart(' ', '\t');
        if (trimmed.StartsWith("> ", StringComparison.Ordinal)) return trimmed[2..];
        if (trimmed.StartsWith('>')) return trimmed[1..].TrimStart();
        return trimmed;
    }

    private static void AppendDetailLines(List<string> target, string? details)
    {
        if (string.IsNullOrWhiteSpace(details)) return;
        foreach (var raw in details.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = raw.TrimEnd();
            if (!string.IsNullOrWhiteSpace(trimmed))
                target.Add("  > " + trimmed);
        }
    }

    public static string ExtractSectionText(string body, string headingTitle)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n');
        var capturing = false;
        var sb = new StringBuilder();
        foreach (var line in lines)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (capturing) break;
                var h = line[3..].Trim();
                if (string.Equals(h, headingTitle, StringComparison.OrdinalIgnoreCase))
                    capturing = true;
                continue;
            }
            if (capturing)
                sb.AppendLine(line);
        }
        return sb.ToString().Trim();
    }

    public static string FormatTaskLine(GtdTask task)
    {
        var sb = new StringBuilder();
        sb.Append(task.IsCompleted ? "- [x] " : "- [ ] ");
        sb.Append(task.Title.Trim());

        if (!string.IsNullOrWhiteSpace(task.Context))
        {
            var ctx = task.Context.StartsWith('@') ? task.Context : "@" + task.Context;
            sb.Append(' ').Append(ctx);
        }
        if (!string.IsNullOrWhiteSpace(task.TimeEstimate))
            sb.Append(" time:").Append(task.TimeEstimate.Trim());
        if (!string.IsNullOrWhiteSpace(task.Energy))
            sb.Append(" energy:").Append(task.Energy.Trim().ToLowerInvariant());
        if (!string.IsNullOrWhiteSpace(task.WaitingFor))
        {
            var w = task.WaitingFor.Contains(' ') ? $"\"{task.WaitingFor}\"" : task.WaitingFor;
            sb.Append(" waiting:").Append(w);
        }
        if (task.RequestedDate.HasValue)
            sb.Append(" requested:").Append(task.RequestedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (task.DeferDate.HasValue)
            sb.Append(" defer:").Append(task.DeferDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (task.DueDate.HasValue)
            sb.Append(" due:").Append(task.DueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (task.CreatedDate.HasValue)
            sb.Append(" created:").Append(task.CreatedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(task.Recurrence))
            sb.Append(" every:").Append(task.Recurrence.Trim().ToLowerInvariant());
        if (task.PercentComplete.HasValue)
            sb.Append(" pct:").Append(Math.Clamp(task.PercentComplete.Value, 0, 100));
        foreach (var tag in task.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var t = tag.StartsWith('#') ? tag : "#" + tag;
            sb.Append(' ').Append(t);
        }
        foreach (var link in task.Links.Where(l => !string.IsNullOrWhiteSpace(l.Target)))
        {
            var label = string.IsNullOrWhiteSpace(link.Label) ? link.Target : link.Label;
            sb.Append($" [{label}]({link.Target})");
        }
        if (task.IsCompleted && task.DoneDate.HasValue)
            sb.Append(" done:").Append(task.DoneDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        return sb.ToString();
    }

    public static List<LinkRef> ExtractLinks(string text)
    {
        var links = new List<LinkRef>();
        foreach (Match m in MarkdownLinkRegex().Matches(text))
        {
            var label = m.Groups[1].Value.Trim();
            var target = m.Groups[2].Value.Trim();
            links.Add(new LinkRef
            {
                Label = label,
                Target = target,
                Kind = ClassifyLink(target)
            });
        }
        return links;
    }

    /// <summary>
    /// Replaces the label of the first `[label](target)` link matching <paramref name="target"/> on a single line,
    /// leaving the target untouched. Returns the original line unchanged if no matching link is found.
    /// </summary>
    public static string ReplaceLinkLabelInLine(string line, string target, string newLabel)
    {
        var replacedOnce = false;
        return MarkdownLinkRegex().Replace(line, m =>
        {
            if (replacedOnce || !string.Equals(m.Groups[2].Value.Trim(), target, StringComparison.OrdinalIgnoreCase))
                return m.Value;
            replacedOnce = true;
            return $"[{newLabel}]({m.Groups[2].Value})";
        });
    }

    public static (string Label, string Target) NormalizeLinkInput(string rawTarget, string? rawLabel = null)
    {
        var t = (rawTarget ?? string.Empty).Trim();
        var m = Regex.Match(t, @"^\[([^\]]+)\]\(([^)]+)\)$");
        if (m.Success)
        {
            var mdLabel = m.Groups[1].Value.Trim();
            var mdTarget = m.Groups[2].Value.Trim();
            var finalLabel = string.IsNullOrWhiteSpace(rawLabel) ? mdLabel : rawLabel.Trim();
            return (string.IsNullOrWhiteSpace(finalLabel) ? mdTarget : finalLabel, mdTarget);
        }

        if (t.StartsWith('<') && t.EndsWith('>') && t.Length > 2)
            t = t[1..^1].Trim();

        var lbl = string.IsNullOrWhiteSpace(rawLabel) ? t : rawLabel.Trim();
        return (lbl, t);
    }

    public static LinkKind ClassifyLink(string target)
    {
        var lower = target.ToLowerInvariant();
        if (lower.StartsWith("outlook:", StringComparison.Ordinal) ||
            lower.StartsWith("mailto:", StringComparison.Ordinal) ||
            lower.Contains("outlook.office.com/mail") ||
            lower.Contains("outlook.live.com/mail") ||
            lower.Contains("mail.google.com") ||
            lower.EndsWith(".msg", StringComparison.Ordinal) ||
            lower.EndsWith(".eml", StringComparison.Ordinal))
            return LinkKind.Email;

        if (lower.StartsWith("http://", StringComparison.Ordinal) ||
            lower.StartsWith("https://", StringComparison.Ordinal))
            return LinkKind.Web;

        if (lower.EndsWith(".md", StringComparison.Ordinal) || lower.EndsWith(".mmap", StringComparison.Ordinal))
            return LinkKind.Note;

        return LinkKind.File;
    }

    public static string Slugify(string title)
    {
        var sb = new StringBuilder();
        var prevDash = false;
        foreach (var ch in title.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                prevDash = false;
            }
            else if (!prevDash && sb.Length > 0)
            {
                sb.Append('-');
                prevDash = true;
            }
        }
        var result = sb.ToString().Trim('-');
        return string.IsNullOrEmpty(result) ? "item-" + Guid.NewGuid().ToString("N")[..6] : result;
    }

    private static GtdListKind ResolveListKind(GtdListKind defaultKind, string section)
    {
        var s = section.ToLowerInvariant();
        if (s.Contains("waiting")) return GtdListKind.WaitingFor;
        if (s.Contains("someday") || s.Contains("maybe")) return GtdListKind.SomedayMaybe;
        if (s.Contains("calendar") || s.Contains("schedule")) return GtdListKind.Calendar;
        if (s.Contains("ritual") || s.Contains("recurring")) return GtdListKind.AreaRitual;
        if (s.Contains("next action")) return GtdListKind.NextAction;
        return defaultKind;
    }

    private static void ParseInlineMetadata(string rawText, GtdTask task)
    {
        task.Links = ExtractLinks(rawText);
        var working = MarkdownLinkRegex().Replace(rawText, "");

        var ctx = ContextRegex().Match(working);
        if (ctx.Success)
        {
            task.Context = "@" + ctx.Groups[1].Value;
            working = ContextRegex().Replace(working, "", 1);
        }

        foreach (Match tm in TagRegex().Matches(working))
            task.Tags.Add(tm.Groups[1].Value);
        working = TagRegex().Replace(working, "");

        var due = DueRegex().Match(working);
        if (due.Success && TryParseDate(due.Groups[1].Value, out var dueDate))
        {
            task.DueDate = dueDate;
            working = DueRegex().Replace(working, "");
        }

        var defer = DeferRegex().Match(working);
        if (defer.Success && TryParseDate(defer.Groups[1].Value, out var deferDate))
        {
            task.DeferDate = deferDate;
            working = DeferRegex().Replace(working, "");
        }

        var done = DoneRegex().Match(working);
        if (done.Success && TryParseDate(done.Groups[1].Value, out var doneDate))
        {
            task.DoneDate = doneDate;
            working = DoneRegex().Replace(working, "");
        }

        var created = CreatedRegex().Match(working);
        if (created.Success && TryParseDate(created.Groups[1].Value, out var createdDate))
        {
            task.CreatedDate = createdDate;
            working = CreatedRegex().Replace(working, "");
        }

        var req = RequestedRegex().Match(working);
        if (req.Success && TryParseDate(req.Groups[1].Value, out var reqDate))
        {
            task.RequestedDate = reqDate;
            working = RequestedRegex().Replace(working, "");
        }

        var wait = WaitingRegex().Match(working);
        if (wait.Success)
        {
            task.WaitingFor = !string.IsNullOrEmpty(wait.Groups[1].Value) ? wait.Groups[1].Value : wait.Groups[2].Value;
            working = WaitingRegex().Replace(working, "");
        }

        var time = TimeRegex().Match(working);
        if (time.Success)
        {
            task.TimeEstimate = time.Groups[1].Value;
            working = TimeRegex().Replace(working, "");
        }

        var energy = EnergyRegex().Match(working);
        if (energy.Success)
        {
            var e = energy.Groups[1].Value.ToLowerInvariant();
            task.Energy = e == "medium" ? "med" : e;
            working = EnergyRegex().Replace(working, "");
        }

        var every = EveryRegex().Match(working);
        if (every.Success)
        {
            task.Recurrence = every.Groups[1].Value.ToLowerInvariant();
            working = EveryRegex().Replace(working, "");
        }

        var pct = PercentRegex().Match(working);
        if (pct.Success && int.TryParse(pct.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pctVal))
        {
            task.PercentComplete = Math.Clamp(pctVal, 0, 100);
            working = PercentRegex().Replace(working, "");
        }

        task.Title = CleanWhitespace(working);
    }

    private static bool TryParseDate(string value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static string CleanWhitespace(string s) =>
        Regex.Replace(s.Trim(), @"\s{2,}", " ");
}
