using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;

namespace Lighthouse.UI;

public static class UiKit
{
    public static Brush ResBrush(string key, string fallbackHex)
    {
        if (Application.Current?.TryFindResource(key) is Brush b)
            return b;
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallbackHex));
    }

    public static Border Card(UIElement child, Thickness? padding = null, Thickness? margin = null)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = padding ?? new Thickness(14),
            Margin = margin ?? new Thickness(0, 0, 0, 10),
            Child = child
        };
        border.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return border;
    }

    public static Button PrimaryButton(string text, RoutedEventHandler onClick, Thickness? margin = null)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(14, 7, 14, 7),
            Margin = margin ?? new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            FontWeight = FontWeights.SemiBold,
            BorderThickness = new Thickness(0)
        };
        btn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
        btn.Foreground = Brushes.White;
        btn.Click += onClick;
        return btn;
    }

    public static Button SecondaryButton(string text, RoutedEventHandler onClick, Thickness? margin = null)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(11, 6, 11, 6),
            Margin = margin ?? new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            BorderThickness = new Thickness(1)
        };
        btn.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
        btn.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        btn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        btn.Click += onClick;
        return btn;
    }

    public static Border Pill(string text, string bgHex, string fgHex, Thickness? margin = null)
    {
        return new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = margin ?? new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fgHex)),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold
            }
        };
    }

    public static TextBlock PageTitle(string title, string? subtitle = null)
    {
        var tb = new TextBlock
        {
            Text = title,
            FontSize = 22,
            FontWeight = FontWeights.Bold
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        return tb;
    }

    public static StackPanel PageHeader(string title, string subtitle, UIElement? rightAction = null)
    {
        var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 16) };
        if (rightAction != null)
        {
            DockPanel.SetDock(rightAction, Dock.Right);
            dock.Children.Add(rightAction);
        }

        var left = new StackPanel();
        left.Children.Add(PageTitle(title));
        var sub = new TextBlock
        {
            Text = subtitle,
            FontSize = 12.5,
            Margin = new Thickness(0, 3, 0, 0)
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        left.Children.Add(sub);
        dock.Children.Add(left);

        var wrap = new StackPanel();
        wrap.Children.Add(dock);
        return wrap;
    }

    public static TextBox StyledTextBox(string placeholder, double minWidth = 180)
    {
        var tb = new TextBox
        {
            MinWidth = minWidth,
            Padding = new Thickness(10, 7, 10, 7),
            FontSize = 13,
            BorderThickness = new Thickness(1),
            VerticalContentAlignment = VerticalAlignment.Center,
            Tag = placeholder,
            ToolTip = placeholder
        };
        tb.SetResourceReference(Control.BackgroundProperty, "InputBrush");
        tb.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        tb.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        tb.SetResourceReference(TextBoxBase.CaretBrushProperty, "TextPrimaryBrush");
        return tb;
    }

    public static StackPanel LabeledField(string label, UIElement control)
    {
        var sp = new StackPanel();
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(2, 0, 0, 3)
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(lbl);
        sp.Children.Add(control);
        return sp;
    }

    public static Border TaskRow(GtdTask task, IPluginHost host, bool showProjectBadge = true, Action? onMutated = null)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cb = new CheckBox
        {
            IsChecked = task.IsCompleted,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 10, 0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        cb.Click += (_, _) =>
        {
            host.Vault.ToggleTask(task);
            onMutated?.Invoke();
        };
        Grid.SetColumn(cb, 0);
        grid.Children.Add(cb);

        var body = new StackPanel();
        var titleTb = new TextBlock
        {
            Text = task.Title,
            FontSize = 13.5,
            FontWeight = task.IsCompleted ? FontWeights.Normal : FontWeights.Medium,
            TextWrapping = TextWrapping.Wrap,
            TextDecorations = task.IsCompleted ? TextDecorations.Strikethrough : null
        };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, task.IsCompleted ? "TextMutedBrush" : "TextPrimaryBrush");
        body.Children.Add(titleTb);

        var meta = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        if (showProjectBadge && !string.IsNullOrWhiteSpace(task.ProjectTitle))
            meta.Children.Add(Pill("📁 " + task.ProjectTitle, "#E0E7FF", "#3730A3"));
        if (!string.IsNullOrWhiteSpace(task.Context))
            meta.Children.Add(Pill(task.Context, "#DCFCE7", "#166534"));
        if (!string.IsNullOrWhiteSpace(task.WaitingFor))
            meta.Children.Add(Pill("⏳ " + task.WaitingFor, "#FEF3C7", "#92400E"));
        if (task.DueDate.HasValue)
        {
            var (bg, fg, prefix) = task.IsOverdue(today)
                ? ("#FEE2E2", "#991B1B", "⚠ Due ")
                : task.IsDueToday(today)
                    ? ("#FEF3C7", "#92400E", "📅 Today ")
                    : ("#F1F5F9", "#334155", "📅 ");
            meta.Children.Add(Pill(prefix + task.DueDate.Value.ToString("yyyy-MM-dd"), bg, fg));
        }
        if (task.DeferDate.HasValue && task.DeferDate.Value > today)
            meta.Children.Add(Pill("⏰ Tickler " + task.DeferDate.Value.ToString("yyyy-MM-dd"), "#EDE9FE", "#5B21B6"));
        if (!string.IsNullOrWhiteSpace(task.TimeEstimate))
            meta.Children.Add(Pill("⏱ " + task.TimeEstimate, "#F1F5F9", "#475569"));
        if (!string.IsNullOrWhiteSpace(task.Energy))
            meta.Children.Add(Pill("⚡ " + task.Energy, "#F1F5F9", "#475569"));
        if (!string.IsNullOrWhiteSpace(task.Recurrence))
            meta.Children.Add(Pill("🔁 " + task.Recurrence, "#E0F2FE", "#075985"));
        if (task.IsCompleted && task.DoneDate.HasValue)
            meta.Children.Add(Pill("✓ Done " + task.DoneDate.Value.ToString("yyyy-MM-dd"), "#DCFCE7", "#166534"));

        foreach (var link in task.Links)
        {
            var icon = link.Kind switch
            {
                LinkKind.Email => "📧 ",
                LinkKind.Note => "📝 ",
                LinkKind.File => "📎 ",
                _ => "🔗 "
            };
            var linkBtn = new Button
            {
                Content = icon + link.Label,
                FontSize = 11.5,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 6, 0),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DBEAFE")),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D4ED8")),
                ToolTip = link.Target
            };
            var baseDir = System.IO.Path.GetDirectoryName(task.FilePath);
            linkBtn.Click += (_, _) => host.OpenLink(link.Target, baseDir);
            meta.Children.Add(linkBtn);
        }

        if (meta.Children.Count > 0)
            body.Children.Add(meta);

        Grid.SetColumn(body, 1);
        grid.Children.Add(body);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var delBtn = SecondaryButton("✕", (_, _) =>
        {
            host.Vault.DeleteTask(task);
            onMutated?.Invoke();
        });
        delBtn.ToolTip = "Delete task";
        delBtn.Padding = new Thickness(7, 3, 7, 3);
        delBtn.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(delBtn);

        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        return Card(grid, new Thickness(12, 10, 12, 10), new Thickness(0, 0, 0, 8));
    }
}
