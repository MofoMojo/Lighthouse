using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Lighthouse.Core.Plugins;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Lighthouse.UI;

/// <summary>
/// Converts CommonMark / GitHub-Flavored Markdown (via Markdig) into a theme-aware WPF FlowDocument.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    public static FlowDocument RenderDocument(string? markdown, IPluginHost? host = null, string? baseFolder = null)
    {
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            PagePadding = new Thickness(2),
            TextAlignment = TextAlignment.Left
        };
        doc.SetResourceReference(FlowDocument.ForegroundProperty, "TextPrimaryBrush");

        if (string.IsNullOrWhiteSpace(markdown))
        {
            var emptyP = new Paragraph(new Run("Nothing to preview yet.")) { Margin = new Thickness(0) };
            emptyP.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
            doc.Blocks.Add(emptyP);
            return doc;
        }

        var parsed = Markdig.Markdown.Parse(markdown, Pipeline);
        foreach (var block in parsed)
        {
            var rendered = RenderBlock(block, host, baseFolder);
            if (rendered != null)
                doc.Blocks.Add(rendered);
        }

        return doc;
    }

    public static RichTextBox CreatePreviewBox(
        string? markdown,
        IPluginHost? host = null,
        string? baseFolder = null,
        double minHeight = 64,
        double maxHeight = 260)
    {
        var rtb = new RichTextBox
        {
            IsReadOnly = true,
            IsDocumentEnabled = true,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            MinHeight = minHeight,
            MaxHeight = maxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Document = RenderDocument(markdown, host, baseFolder)
        };
        rtb.SetResourceReference(Control.BackgroundProperty, "InputBrush");
        rtb.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        rtb.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        return rtb;
    }

    /// <summary>
    /// Creates a labeled Markdown field with a "Preview / Edit" toggle in the header row.
    /// The underlying TextBox always holds the live text so toggling never loses unsaved edits.
    /// </summary>
    public static (Grid Container, TextBox Editor) CreateToggleableField(
        string label,
        TextBox editor,
        IPluginHost? host = null,
        string? baseFolder = null,
        bool startInPreview = false,
        double previewMaxHeight = 200,
        bool stretchVertical = false)
    {
        var outer = new Grid();
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = stretchVertical ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };

        var isPreview = startInPreview && !string.IsNullOrWhiteSpace(editor.Text);
        var previewBox = CreatePreviewBox(
            isPreview ? editor.Text : string.Empty,
            host,
            baseFolder,
            minHeight: Math.Max(48, editor.MinHeight),
            maxHeight: stretchVertical ? double.PositiveInfinity : previewMaxHeight);
        if (stretchVertical)
        {
            editor.Height = double.NaN;
            editor.MaxHeight = double.PositiveInfinity;
            editor.VerticalAlignment = VerticalAlignment.Stretch;
            previewBox.Height = double.NaN;
            previewBox.MaxHeight = double.PositiveInfinity;
            previewBox.VerticalAlignment = VerticalAlignment.Stretch;
        }
        else if (!double.IsNaN(editor.Height) && editor.Height > 0)
        {
            previewBox.Height = editor.Height;
            previewBox.MaxHeight = double.PositiveInfinity;
        }

        Button? toggleBtn = null;
        Button? copyMenuBtn = null;
        void ApplyMode(bool preview)
        {
            isPreview = preview;
            if (preview)
            {
                previewBox.Document = RenderDocument(editor.Text, host, baseFolder);
                editor.Visibility = Visibility.Collapsed;
                previewBox.Visibility = Visibility.Visible;
                if (toggleBtn != null) toggleBtn.Content = "✎ Edit";
                if (copyMenuBtn != null)
                    copyMenuBtn.Visibility = string.IsNullOrWhiteSpace(editor.Text) ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                previewBox.Visibility = Visibility.Collapsed;
                editor.Visibility = Visibility.Visible;
                if (toggleBtn != null) toggleBtn.Content = "👁 Preview";
                if (copyMenuBtn != null)
                    copyMenuBtn.Visibility = string.IsNullOrWhiteSpace(editor.Text) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        void CopyFormatted()
        {
            if (string.IsNullOrWhiteSpace(editor.Text)) { host?.ShowToast("Nothing to copy"); return; }
            var data = new DataObject();
            data.SetData(DataFormats.Html, ToClipboardHtml(editor.Text));
            data.SetData(DataFormats.UnicodeText, ToTsv(editor.Text));
            Clipboard.SetDataObject(data, true);
            host?.ShowToast("Copied formatted (Teams / Outlook / Word)");
        }

        void CopyAsTsv()
        {
            var tsv = ToTsv(editor.Text);
            if (string.IsNullOrWhiteSpace(tsv)) { host?.ShowToast("Nothing to copy"); return; }
            Clipboard.SetText(tsv);
            host?.ShowToast("Copied as TSV");
        }

        void CopyRawMarkdown()
        {
            if (string.IsNullOrWhiteSpace(editor.Text)) { host?.ShowToast("Nothing to copy"); return; }
            Clipboard.SetText(editor.Text);
            host?.ShowToast("Copied raw Markdown");
        }

        var ctxMenu = new ContextMenu();
        var ctxFmt = new MenuItem { Header = "📋 Copy Formatted (Teams / Outlook / Word)" };
        ctxFmt.Click += (_, _) => CopyFormatted();
        ctxMenu.Items.Add(ctxFmt);
        var ctxTsv = new MenuItem { Header = "📊 Copy as TSV (Excel / Sheets)" };
        ctxTsv.Click += (_, _) => CopyAsTsv();
        ctxMenu.Items.Add(ctxTsv);
        var ctxRaw = new MenuItem { Header = "📝 Copy Raw Markdown" };
        ctxRaw.Click += (_, _) => CopyRawMarkdown();
        ctxMenu.Items.Add(ctxRaw);
        previewBox.ContextMenu = ctxMenu;

        toggleBtn = UiKit.SecondaryButton(isPreview ? "✎ Edit" : "👁 Preview", (_, _) =>
        {
            ApplyMode(!isPreview);
            if (!isPreview) editor.Focus();
        });
        toggleBtn.Padding = new Thickness(8, 2, 8, 2);
        toggleBtn.FontSize = 11;
        toggleBtn.ToolTip = "Switch between rendered Markdown preview and raw Markdown editor";
        DockPanel.SetDock(toggleBtn, Dock.Right);
        header.Children.Add(toggleBtn);

        copyMenuBtn = UiKit.SecondaryButton("📋 Copy ▾", (_, _) =>
        {
            new ThemedOverflowMenu(255)
                .AddHeader("COPY TO CLIPBOARD")
                .AddItem("📋  Copy Formatted (Teams / Outlook / Word)", CopyFormatted)
                .AddItem("📊  Copy as TSV (Excel / Sheets)", CopyAsTsv)
                .AddItem("📝  Copy Raw Markdown", CopyRawMarkdown)
                .Show(copyMenuBtn!);
        }, new Thickness(0, 0, 6, 0));
        copyMenuBtn.Padding = new Thickness(8, 2, 8, 2);
        copyMenuBtn.FontSize = 11;
        copyMenuBtn.ToolTip = "Copy as Formatted HTML (Teams/Outlook), TSV (Excel), or Raw Markdown";
        DockPanel.SetDock(copyMenuBtn, Dock.Right);
        header.Children.Add(copyMenuBtn);

        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        header.Children.Add(lbl);

        Grid.SetRow(header, 0);
        Grid.SetRow(editor, 1);
        Grid.SetRow(previewBox, 1);
        outer.Children.Add(header);
        outer.Children.Add(editor);
        outer.Children.Add(previewBox);

        ApplyMode(isPreview);
        return (outer, editor);
    }

    private static System.Windows.Documents.Block? RenderBlock(
        Markdig.Syntax.Block block,
        IPluginHost? host,
        string? baseFolder)
    {
        switch (block)
        {
            case HeadingBlock hb:
            {
                var p = new Paragraph { Margin = new Thickness(0, hb.Level == 1 ? 2 : 8, 0, 4), FontWeight = FontWeights.Bold };
                p.FontSize = hb.Level switch
                {
                    1 => 18,
                    2 => 15.5,
                    3 => 14,
                    _ => 13
                };
                AppendInlines(p.Inlines, hb.Inline, host, baseFolder);
                return p;
            }

            case ParagraphBlock pb:
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 6) };
                AppendInlines(p.Inlines, pb.Inline, host, baseFolder);
                return p;
            }

            case ListBlock lb:
            {
                var list = new List
                {
                    Margin = new Thickness(0, 0, 0, 6),
                    Padding = new Thickness(18, 0, 0, 0),
                    MarkerStyle = lb.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc
                };
                foreach (var sub in lb)
                {
                    if (sub is not ListItemBlock lib) continue;
                    var li = new ListItem();
                    foreach (var child in lib)
                    {
                        var rendered = RenderBlock(child, host, baseFolder);
                        if (rendered != null)
                            li.Blocks.Add(rendered);
                    }
                    list.ListItems.Add(li);
                }
                return list;
            }

            case QuoteBlock qb:
            {
                var sec = new Section
                {
                    Margin = new Thickness(0, 2, 0, 8),
                    Padding = new Thickness(10, 4, 8, 4),
                    BorderThickness = new Thickness(3, 0, 0, 0)
                };
                sec.SetResourceReference(System.Windows.Documents.Block.BorderBrushProperty, "AccentBrush");
                sec.SetResourceReference(TextElement.ForegroundProperty, "TextMutedBrush");
                foreach (var child in qb)
                {
                    var rendered = RenderBlock(child, host, baseFolder);
                    if (rendered != null)
                        sec.Blocks.Add(rendered);
                }
                return sec;
            }

            case CodeBlock cb:
            {
                var text = cb.Lines.ToString().TrimEnd();
                var p = new Paragraph(new Run(text))
                {
                    FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New"),
                    FontSize = 12,
                    Margin = new Thickness(0, 2, 0, 8),
                    Padding = new Thickness(10, 7, 10, 7),
                    BorderThickness = new Thickness(1)
                };
                p.SetResourceReference(TextElement.BackgroundProperty, "SubtleBrush");
                p.SetResourceReference(System.Windows.Documents.Block.BorderBrushProperty, "BorderBrush");
                return p;
            }

            case ThematicBreakBlock:
            {
                var hr = new BlockUIContainer(new Border
                {
                    Height = 1,
                    Margin = new Thickness(0, 6, 0, 6)
                });
                ((Border)hr.Child).SetResourceReference(Border.BackgroundProperty, "BorderBrush");
                return hr;
            }

            case Markdig.Extensions.Tables.Table mdTable:
            {
                var wpfTable = new System.Windows.Documents.Table
                {
                    CellSpacing = 0,
                    Margin = new Thickness(0, 4, 0, 8),
                    BorderThickness = new Thickness(1)
                };
                wpfTable.SetResourceReference(System.Windows.Documents.Table.BorderBrushProperty, "BorderBrush");

                var colCount = mdTable.ColumnDefinitions.Count;
                for (var c = 0; c < colCount; c++)
                    wpfTable.Columns.Add(new TableColumn());

                var rowGroup = new TableRowGroup();
                foreach (var rowObj in mdTable)
                {
                    if (rowObj is not Markdig.Extensions.Tables.TableRow mdRow) continue;
                    var wpfRow = new System.Windows.Documents.TableRow();
                    if (mdRow.IsHeader)
                        wpfRow.SetResourceReference(TextElement.BackgroundProperty, "SubtleBrush");

                    var colIdx = 0;
                    foreach (var cellObj in mdRow)
                    {
                        if (cellObj is not Markdig.Extensions.Tables.TableCell mdCell) continue;
                        var wpfCell = new System.Windows.Documents.TableCell
                        {
                            Padding = new Thickness(8, 5, 8, 5),
                            BorderThickness = new Thickness(0, 0, 1, 1)
                        };
                        wpfCell.SetResourceReference(System.Windows.Documents.TableCell.BorderBrushProperty, "BorderBrush");

                        if (mdRow.IsHeader)
                            wpfCell.FontWeight = FontWeights.SemiBold;

                        var align = colIdx < mdTable.ColumnDefinitions.Count
                            ? mdTable.ColumnDefinitions[colIdx].Alignment
                            : null;
                        var textAlign = align switch
                        {
                            TableColumnAlign.Center => TextAlignment.Center,
                            TableColumnAlign.Right => TextAlignment.Right,
                            _ => TextAlignment.Left
                        };

                        foreach (var child in mdCell)
                        {
                            var rendered = RenderBlock(child, host, baseFolder);
                            if (rendered != null)
                            {
                                if (rendered is Paragraph cp)
                                {
                                    cp.Margin = new Thickness(0);
                                    cp.TextAlignment = textAlign;
                                }
                                wpfCell.Blocks.Add(rendered);
                            }
                        }

                        wpfRow.Cells.Add(wpfCell);
                        colIdx++;
                    }
                    rowGroup.Rows.Add(wpfRow);
                }

                wpfTable.RowGroups.Add(rowGroup);
                return wpfTable;
            }

            default:
                return null;
        }
    }

    private static void AppendInlines(
        InlineCollection target,
        ContainerInline? container,
        IPluginHost? host,
        string? baseFolder)
    {
        if (container == null) return;

        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    target.Add(new Run(lit.Content.ToString()));
                    break;

                case LineBreakInline lbi:
                    target.Add(lbi.IsHard ? new LineBreak() : new Run(" "));
                    break;

                case CodeInline ci:
                {
                    var run = new Run($" {ci.Content} ")
                    {
                        FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New"),
                        FontSize = 12
                    };
                    run.SetResourceReference(TextElement.BackgroundProperty, "SubtleBrush");
                    target.Add(run);
                    break;
                }

                case EmphasisInline ei:
                {
                    Span span;
                    if (ei.DelimiterChar == '~' && ei.DelimiterCount == 2)
                    {
                        span = new Span();
                        span.TextDecorations.Add(TextDecorations.Strikethrough);
                    }
                    else if (ei.DelimiterCount >= 2)
                    {
                        span = new Bold();
                    }
                    else
                    {
                        span = new Italic();
                    }
                    AppendInlines(span.Inlines, ei, host, baseFolder);
                    target.Add(span);
                    break;
                }

                case LinkInline li when !li.IsImage && !string.IsNullOrWhiteSpace(li.Url):
                {
                    var hl = new Hyperlink
                    {
                        ToolTip = li.Url,
                        Cursor = Cursors.Hand
                    };
                    hl.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
                    AppendInlines(hl.Inlines, li, host, baseFolder);
                    if (hl.Inlines.Count == 0)
                        hl.Inlines.Add(new Run(li.Url));

                    var url = li.Url;
                    hl.Click += (_, _) => host?.OpenLink(url, baseFolder);
                    target.Add(hl);
                    break;
                }

                case AutolinkInline ai:
                {
                    var hl = new Hyperlink(new Run(ai.Url))
                    {
                        ToolTip = ai.Url,
                        Cursor = Cursors.Hand
                    };
                    hl.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
                    var url = ai.Url;
                    hl.Click += (_, _) => host?.OpenLink(url, baseFolder);
                    target.Add(hl);
                    break;
                }

                case TaskList tl:
                {
                    var box = new Run(tl.Checked ? "☑ " : "☐ ")
                    {
                        FontWeight = FontWeights.Bold
                    };
                    box.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
                    target.Add(box);
                    break;
                }

                case ContainerInline nested:
                    AppendInlines(target, nested, host, baseFolder);
                    break;
            }
        }
    }

    /// <summary>
    /// Converts Markdown into a Windows CF_HTML clipboard payload with inline table styling
    /// for rich-text targets like Microsoft Teams, Outlook, Word, and OneNote.
    /// </summary>
    public static string ToClipboardHtml(string? markdown)
    {
        var htmlBody = string.IsNullOrWhiteSpace(markdown)
            ? string.Empty
            : Markdig.Markdown.ToHtml(markdown, Pipeline);

        // Inline table styling ensures Teams/Outlook/Word render crisp borders & shaded headers
        htmlBody = htmlBody
            .Replace("<table>", "<table style=\"border-collapse:collapse;font-family:'Segoe UI',sans-serif;font-size:13px;margin:4px 0;\">")
            .Replace("<th>", "<th style=\"border:1px solid #cbd5e1;padding:6px 10px;background-color:#f1f5f9;font-weight:600;text-align:left;\">")
            .Replace("<th ", "<th style=\"border:1px solid #cbd5e1;padding:6px 10px;background-color:#f1f5f9;font-weight:600;\" ")
            .Replace("<td>", "<td style=\"border:1px solid #cbd5e1;padding:6px 10px;\">")
            .Replace("<td ", "<td style=\"border:1px solid #cbd5e1;padding:6px 10px;\" ");

        const string headerTemplate =
            "Version:0.9\r\n" +
            "StartHTML:{0:D10}\r\n" +
            "EndHTML:{1:D10}\r\n" +
            "StartFragment:{2:D10}\r\n" +
            "EndFragment:{3:D10}\r\n";

        const string prefix = "<!DOCTYPE html><html><body><!--StartFragment--><div style=\"font-family:'Segoe UI',sans-serif;font-size:13px;\">";
        const string suffix = "</div><!--EndFragment--></body></html>";

        var dummyHeader = string.Format(headerTemplate, 0, 0, 0, 0);
        var startHtml = Encoding.UTF8.GetByteCount(dummyHeader);
        var startFrag = startHtml + Encoding.UTF8.GetByteCount(prefix);
        var endFrag = startFrag + Encoding.UTF8.GetByteCount(htmlBody);
        var endHtml = endFrag + Encoding.UTF8.GetByteCount(suffix);

        return string.Format(headerTemplate, startHtml, endHtml, startFrag, endFrag) + prefix + htmlBody + suffix;
    }

    /// <summary>
    /// Converts Markdown tables (or lists/paragraphs when no tables exist) into tab-separated values (TSV).
    /// </summary>
    public static string ToTsv(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return string.Empty;

        var doc = Markdig.Markdown.Parse(markdown, Pipeline);
        var tables = doc.Descendants<Markdig.Extensions.Tables.Table>().ToList();
        var lines = new List<string>();

        if (tables.Count > 0)
        {
            for (var t = 0; t < tables.Count; t++)
            {
                if (t > 0) lines.Add(string.Empty);
                foreach (var rowObj in tables[t])
                {
                    if (rowObj is not Markdig.Extensions.Tables.TableRow mdRow) continue;
                    var cells = new List<string>();
                    foreach (var cellObj in mdRow)
                    {
                        if (cellObj is not Markdig.Extensions.Tables.TableCell mdCell) continue;
                        var cellText = ExtractPlainText(mdCell).Replace('\t', ' ').Replace("\r", "").Replace('\n', ' ').Trim();
                        cells.Add(cellText);
                    }
                    lines.Add(string.Join("\t", cells));
                }
            }
            return string.Join("\r\n", lines);
        }

        foreach (var block in doc)
            AppendBlockAsTsvLines(block, lines);

        return string.Join("\r\n", lines);
    }

    private static void AppendBlockAsTsvLines(Markdig.Syntax.Block block, List<string> lines)
    {
        switch (block)
        {
            case HeadingBlock hb:
                lines.Add(ExtractInlineText(hb.Inline).Trim());
                break;
            case ParagraphBlock pb:
                lines.Add(ExtractInlineText(pb.Inline).Trim());
                break;
            case ListBlock lb:
                foreach (var item in lb.OfType<ListItemBlock>())
                {
                    var task = item.Descendants<TaskList>().FirstOrDefault();
                    var text = ExtractPlainText(item).Replace('\t', ' ').Replace("\r", "").Replace('\n', ' ').Trim();
                    if (task != null)
                        lines.Add($"{(task.Checked ? "Done" : "Todo")}\t{text}");
                    else if (!string.IsNullOrEmpty(text))
                        lines.Add(text);
                }
                break;
            case QuoteBlock qb:
                foreach (var child in qb)
                    AppendBlockAsTsvLines(child, lines);
                break;
            case CodeBlock cb:
                lines.Add(cb.Lines.ToString().TrimEnd());
                break;
        }
    }

    private static string ExtractPlainText(ContainerBlock container)
    {
        var sb = new StringBuilder();
        foreach (var child in container)
        {
            if (child is ParagraphBlock pb)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(ExtractInlineText(pb.Inline));
            }
            else if (child is LeafBlock leaf && leaf.Inline != null)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(ExtractInlineText(leaf.Inline));
            }
            else if (child is ContainerBlock sub)
            {
                var inner = ExtractPlainText(sub);
                if (!string.IsNullOrWhiteSpace(inner))
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(inner);
                }
            }
        }
        return sb.ToString();
    }

    private static string ExtractInlineText(ContainerInline? container)
    {
        if (container == null) return string.Empty;
        var sb = new StringBuilder();
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    sb.Append(lit.Content.ToString());
                    break;
                case CodeInline ci:
                    sb.Append(ci.Content);
                    break;
                case LineBreakInline:
                    sb.Append(' ');
                    break;
                case AutolinkInline ai:
                    sb.Append(ai.Url);
                    break;
                case TaskList:
                    break;
                case ContainerInline nested:
                    sb.Append(ExtractInlineText(nested));
                    break;
            }
        }
        return sb.ToString();
    }
}
