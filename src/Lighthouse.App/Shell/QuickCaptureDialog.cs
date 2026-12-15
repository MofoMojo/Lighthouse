using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Vault;
using Lighthouse.UI;

namespace Lighthouse.App.Shell;

public sealed class QuickCaptureDialog : Window
{
    private readonly VaultService _vault;
    private readonly TextBox _textBox;
    private readonly TextBox _linkBox;

    public QuickCaptureDialog(VaultService vault, Window owner)
    {
        _vault = vault;
        Owner = owner;
        Title = "Quick Capture → Inbox";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var sp = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var closeBtn = new Button
        {
            Content = "✕",
            Width = 28,
            Height = 28,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand
        };
        closeBtn.SetResourceReference(ForegroundProperty, "TextMutedBrush");
        closeBtn.Click += (_, _) => Close();
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);

        var lbl = new TextBlock
        {
            Text = $"📥 Quick Capture → {_vault.ActiveVault.Name} Inbox",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        header.Children.Add(lbl);
        header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        sp.Children.Add(header);

        _textBox = UiKit.StyledTextBox("What's on your mind? (task, idea, reminder...)", 240);
        _textBox.FontSize = 14;
        _textBox.Margin = new Thickness(0, 0, 0, 10);
        _textBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Submit();
            else if (e.Key == Key.Escape) Close();
        };
        sp.Children.Add(_textBox);

        _linkBox = UiKit.StyledTextBox("Optional email or URL (outlook:// or https://...)", 240);
        _linkBox.FontSize = 12.5;
        _linkBox.Margin = new Thickness(0, 0, 0, 14);
        _linkBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Submit();
            else if (e.Key == Key.Escape) Close();
        };
        sp.Children.Add(_linkBox);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => Close(), new Thickness(0, 0, 8, 0)));
        row.Children.Add(UiKit.PrimaryButton("📥 Capture (Enter)", (_, _) => Submit()));
        sp.Children.Add(row);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.32, Color = Colors.Black },
            Child = sp
        };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        Content = frame;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Loaded += (_, _) => _textBox.Focus();
    }

    private void Submit()
    {
        var text = _textBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        List<LinkRef>? links = null;
        var target = _linkBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(target))
        {
            var kind = MarkdownParser.ClassifyLink(target);
            links = new List<LinkRef> { new() { Label = kind == LinkKind.Email ? "Email" : "Link", Target = target, Kind = kind } };
        }
        _vault.QuickCapture(text, links);
        Close();
    }
}
