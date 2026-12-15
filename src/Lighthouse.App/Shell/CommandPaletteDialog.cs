using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lighthouse.Core.Plugins;

namespace Lighthouse.App.Shell;

public sealed class CommandPaletteDialog : Window
{
    private readonly IReadOnlyList<PluginCommand> _allCommands;
    private readonly TextBox _filterBox;
    private readonly ListBox _listBox;

    public CommandPaletteDialog(IReadOnlyList<PluginCommand> commands, Window owner)
    {
        _allCommands = commands;
        Owner = owner;
        Title = "Command Palette";
        Width = 540;
        Height = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var closeBtn = new Button
        {
            Content = "✕",
            Width = 26,
            Height = 26,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand
        };
        closeBtn.SetResourceReference(ForegroundProperty, "TextMutedBrush");
        closeBtn.Click += (_, _) => Close();
        DockPanel.SetDock(closeBtn, Dock.Right);
        header.Children.Add(closeBtn);

        var titleTb = new TextBlock { Text = "⌘ Command Palette", FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        header.Children.Add(titleTb);
        header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        _listBox = new ListBox { BorderThickness = new Thickness(1), Padding = new Thickness(4) };
        _listBox.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        _listBox.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
        _listBox.SetResourceReference(BorderBrushProperty, "BorderBrush");
        _listBox.MouseDoubleClick += (_, _) => RunSelected();

        _filterBox = new TextBox
        {
            FontSize = 14,
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 10),
            Tag = "Type a command to search..."
        };
        _filterBox.SetResourceReference(BackgroundProperty, "InputBrush");
        _filterBox.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
        _filterBox.SetResourceReference(BorderBrushProperty, "BorderBrush");
        _filterBox.TextChanged += (_, _) => Populate(_filterBox.Text);
        _filterBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
            else if (e.Key == Key.Enter) { RunSelected(); e.Handled = true; }
            else if (e.Key == Key.Down && _listBox.Items.Count > 0)
            {
                _listBox.SelectedIndex = Math.Min(_listBox.SelectedIndex + 1, _listBox.Items.Count - 1);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && _listBox.Items.Count > 0)
            {
                _listBox.SelectedIndex = Math.Max(_listBox.SelectedIndex - 1, 0);
                e.Handled = true;
            }
        };
        Grid.SetRow(_filterBox, 1);
        grid.Children.Add(_filterBox);

        Grid.SetRow(_listBox, 2);
        grid.Children.Add(_listBox);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.32, Color = Colors.Black },
            Child = grid
        };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        Content = frame;
        Populate(string.Empty);
        Loaded += (_, _) => _filterBox.Focus();
    }

    private void Populate(string query)
    {
        _listBox.Items.Clear();
        var filtered = string.IsNullOrWhiteSpace(query)
            ? _allCommands
            : _allCommands.Where(c =>
                c.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var cmd in filtered)
        {
            var hint = string.IsNullOrWhiteSpace(cmd.ShortcutHint) ? "" : $"  [{cmd.ShortcutHint}]";
            _listBox.Items.Add(new ListBoxItem
            {
                Content = $"{cmd.Title}{hint}",
                Tag = cmd,
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 13
            });
        }
        if (_listBox.Items.Count > 0) _listBox.SelectedIndex = 0;
    }

    private void RunSelected()
    {
        if (_listBox.SelectedItem is ListBoxItem lbi && lbi.Tag is PluginCommand cmd)
        {
            Close();
            cmd.Execute();
        }
    }
}
