using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lighthouse.Core.Markdown;

namespace Lighthouse.UI;

/// <summary>
/// Intercepts rich HTML clipboard pastes (from browsers, Outlook, Teams, Word) in WPF TextBoxes
/// and converts embedded hyperlinks and lists into clean Markdown. Hold Shift while pasting for raw plain text.
/// </summary>
public static class SmartMarkdownPaste
{
    public static void Attach(TextBox textBox)
    {
        DataObject.AddPastingHandler(textBox, OnPasting);
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox tb) return;

        // Allow Ctrl+Shift+V (or Shift+Paste) to bypass smart conversion and paste plain text
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            return;

        if (!e.SourceDataObject.GetDataPresent(DataFormats.Html))
            return;

        if (e.SourceDataObject.GetData(DataFormats.Html) is not string cfHtml)
            return;

        var markdown = HtmlToMarkdownConverter.TryConvertClipboardHtml(cfHtml);
        if (string.IsNullOrEmpty(markdown))
            return;

        // For single-line inputs, collapse newlines to spaces
        if (!tb.AcceptsReturn)
            markdown = markdown.Replace("\r\n", " ").Replace("\n", " ");

        e.CancelCommand();
        var selStart = tb.SelectionStart;
        var current = tb.Text ?? string.Empty;
        tb.Text = current.Remove(selStart, tb.SelectionLength).Insert(selStart, markdown);
        tb.SelectionStart = selStart + markdown.Length;
        tb.SelectionLength = 0;
    }
}
