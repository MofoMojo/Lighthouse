using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Lighthouse.UI;

/// <summary>
/// Frameless, theme-aware WPF modal dialog helpers shared across Lighthouse and all plugins.
/// Replaces native Win32/WinForms MessageBox and unstyled dialogs.
/// </summary>
public static class ThemedDialog
{
    public static Window CreateModal(Window? owner, string title, UIElement bodyContent, double width = 440)
    {
        var win = new Window
        {
            Owner = owner ?? Application.Current?.MainWindow,
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var closeBtn = new Button
        {
            Content = "✕",
            Width = 28,
            Height = 28,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            FontSize = 12
        };
        closeBtn.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
        closeBtn.Click += (_, _) => win.Close();
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);

        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        header.Children.Add(titleTb);
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                win.DragMove();
        };

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(bodyContent);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.32, Color = Colors.Black },
            Child = stack
        };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        win.Content = frame;
        win.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                win.Close();
                e.Handled = true;
            }
        };

        return win;
    }

    public static bool Confirm(
        Window? owner,
        string title,
        string message,
        string confirmLabel = "Delete",
        bool isDanger = true)
    {
        var accepted = false;
        Window? dlg = null;

        var body = new StackPanel();
        var msg = new TextBlock
        {
            Text = message,
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        };
        msg.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        body.Children.Add(msg);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        btnRow.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));

        var okBtn = UiKit.PrimaryButton(confirmLabel, (_, _) =>
        {
            accepted = true;
            dlg?.Close();
        });
        if (isDanger)
            okBtn.SetResourceReference(Control.BackgroundProperty, "DangerBrush");
        btnRow.Children.Add(okBtn);
        body.Children.Add(btnRow);

        dlg = CreateModal(owner, title, body, width: 430);
        dlg.ShowDialog();
        return accepted;
    }

    public static string? Prompt(
        Window? owner,
        string title,
        string label,
        string initialValue = "",
        string placeholder = "",
        string confirmLabel = "Save")
    {
        string? result = null;
        Window? dlg = null;

        var body = new StackPanel();
        var tb = UiKit.StyledTextBox(placeholder, 260);
        tb.Text = initialValue;

        var field = UiKit.LabeledField(label, tb);
        field.Margin = new Thickness(0, 0, 0, 16);
        body.Children.Add(field);

        void Commit()
        {
            var trimmed = tb.Text.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
                result = trimmed;
            dlg?.Close();
        }

        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
        };

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        btnRow.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        btnRow.Children.Add(UiKit.PrimaryButton(confirmLabel, (_, _) => Commit()));
        body.Children.Add(btnRow);

        dlg = CreateModal(owner, title, body, width: 420);
        dlg.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        dlg.ShowDialog();
        return result;
    }
}
