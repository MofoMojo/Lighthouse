using System.Net;
using System.Text.RegularExpressions;

namespace Lighthouse.Core.Markdown;

/// <summary>
/// Converts Windows Clipboard CF_HTML fragments containing hyperlinks or lists into clean Markdown.
/// Returns null if the HTML does not contain links or structured list items (allowing normal plain-text paste).
/// </summary>
public static partial class HtmlToMarkdownConverter
{
    [GeneratedRegex(@"<!--StartFragment-->(.*?)<!--EndFragment-->", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FragmentRegex();

    [GeneratedRegex(@"<body[^>]*>(.*?)</body>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BodyRegex();

    [GeneratedRegex(@"<a\s+[^>]*href\s*=\s*(?:""([^""]+)""|'([^']+)')[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex AnchorRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BrRegex();

    [GeneratedRegex(@"</(?:p|div|tr|h[1-6]|blockquote)>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEndRegex();

    [GeneratedRegex(@"<li[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LiStartRegex();

    [GeneratedRegex(@"</li>", RegexOptions.IgnoreCase)]
    private static partial Regex LiEndRegex();

    [GeneratedRegex(@"<(?:script|style)[^>]*>.*?</(?:script|style)>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTagRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExcessiveNewlinesRegex();

    public static string? TryConvertClipboardHtml(string cfHtml)
    {
        if (string.IsNullOrWhiteSpace(cfHtml)) return null;

        var fragMatch = FragmentRegex().Match(cfHtml);
        var html = fragMatch.Success
            ? fragMatch.Groups[1].Value
            : (BodyRegex().Match(cfHtml) is { Success: true } bm ? bm.Groups[1].Value : cfHtml);

        html = ScriptStyleRegex().Replace(html, string.Empty);

        // Only intercept paste when HTML actually carries hyperlinks or list structure
        var hasLinks = AnchorRegex().IsMatch(html);
        var hasLists = LiStartRegex().IsMatch(html);
        if (!hasLinks && !hasLists)
            return null;

        // Convert <a href="url">inner</a> -> [clean label](url)
        html = AnchorRegex().Replace(html, m =>
        {
            var href = WebUtility.HtmlDecode(!string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : m.Groups[2].Value).Trim();
            var innerText = CleanInnerText(m.Groups[3].Value);
            if (string.IsNullOrWhiteSpace(href))
                return innerText;
            if (string.IsNullOrWhiteSpace(innerText) || innerText.Equals(href, StringComparison.OrdinalIgnoreCase))
                return $"[{href}]({href})";
            return $"[{innerText}]({href})";
        });

        // Convert basic block/list structure to clean newlines
        html = LiStartRegex().Replace(html, "\n- ");
        html = LiEndRegex().Replace(html, "\n");
        html = BrRegex().Replace(html, "\n");
        html = BlockEndRegex().Replace(html, "\n");

        // Strip remaining tags and decode entities
        var text = AnyTagRegex().Replace(html, string.Empty);
        text = WebUtility.HtmlDecode(text).Replace('\u00A0', ' ').Replace("\r\n", "\n");

        // Trim trailing whitespace per line and collapse excessive blank lines
        var cleanedLines = text.Split('\n').Select(l => Regex.Replace(l, @"[ \t]{2,}", " ").TrimEnd());
        var result = ExcessiveNewlinesRegex().Replace(string.Join("\n", cleanedLines), "\n\n").Trim();

        return string.IsNullOrWhiteSpace(result) ? null : result;
    }

    private static string CleanInnerText(string raw)
    {
        var stripped = AnyTagRegex().Replace(raw, string.Empty);
        return Regex.Replace(WebUtility.HtmlDecode(stripped).Replace('\u00A0', ' '), @"\s+", " ").Trim();
    }
}
