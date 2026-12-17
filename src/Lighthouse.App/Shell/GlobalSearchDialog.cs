using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.App.Shell;

public sealed class GlobalSearchDialog : Window
{
    private readonly IPluginHost _host;
    private readonly TextBox _queryBox;
    private readonly WrapPanel _categoryPanel;
    private readonly ListBox _resultsList;
    private IReadOnlyList<PluginSearchResult> _allResults = Array.Empty<PluginSearchResult>();
    private string _selectedCategory = "All";

    public GlobalSearchDialog(IPluginHost host, Window owner)
    {
        _host = host;
        Owner = owner;
        Title = "Global Search";
        Width = 680;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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

        var titleTb = new TextBlock
        {
            Text = "🔍 Search Vault & Enabled Plugins",
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        header.Children.Add(titleTb);
        header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        _resultsList = new ListBox
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        _resultsList.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        _resultsList.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
        _resultsList.SetResourceReference(BorderBrushProperty, "BorderBrush");
        _resultsList.MouseDoubleClick += (_, _) => OpenSelected();
        _resultsList.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { OpenSelected(); e.Handled = true; } };

        _queryBox = UiKit.StyledTextBox("Search projects, tasks, resources, notes, bookmarks, apps, or text inside them...", 300);
        _queryBox.FontSize = 14;
        _queryBox.Padding = new Thickness(10, 8, 10, 8);
        _queryBox.Margin = new Thickness(0, 0, 0, 8);
        _queryBox.TextChanged += (_, _) => RunSearch();
        _queryBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
            else if (e.Key == Key.Enter) { OpenSelected(); e.Handled = true; }
            else if (e.Key == Key.Down && _resultsList.Items.Count > 0)
            {
                _resultsList.SelectedIndex = Math.Min(_resultsList.SelectedIndex + 1, _resultsList.Items.Count - 1);
                if (_resultsList.SelectedItem != null) _resultsList.ScrollIntoView(_resultsList.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Up && _resultsList.Items.Count > 0)
            {
                _resultsList.SelectedIndex = Math.Max(_resultsList.SelectedIndex - 1, 0);
                if (_resultsList.SelectedItem != null) _resultsList.ScrollIntoView(_resultsList.SelectedItem);
                e.Handled = true;
            }
        };
        Grid.SetRow(_queryBox, 1);
        grid.Children.Add(_queryBox);

        _categoryPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        Grid.SetRow(_categoryPanel, 2);
        grid.Children.Add(_categoryPanel);

        Grid.SetRow(_resultsList, 3);
        grid.Children.Add(_resultsList);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.35, Color = Colors.Black },
            Child = grid
        };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Content = frame;

        Loaded += (_, _) =>
        {
            _queryBox.Focus();
            RenderHint("Type to search across all enabled plugins (Projects, Tasks, Resources, Notes, Bookmarks, Apps, Mind Maps).");
        };
    }

    private void RunSearch()
    {
        var q = _queryBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            _allResults = Array.Empty<PluginSearchResult>();
            _categoryPanel.Children.Clear();
            RenderHint("Type to search across all enabled plugins.");
            return;
        }

        _allResults = _host.SearchAll(q);
        RenderCategoryPills();
        RenderResults();
    }

    private void RenderCategoryPills()
    {
        _categoryPanel.Children.Clear();
        if (_allResults.Count == 0) return;

        var counts = _allResults
            .GroupBy(r => r.Category, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (_selectedCategory != "All" && !counts.Any(c => c.Key.Equals(_selectedCategory, StringComparison.OrdinalIgnoreCase)))
            _selectedCategory = "All";

        void AddPill(string label, string cat)
        {
            var active = string.Equals(_selectedCategory, cat, StringComparison.OrdinalIgnoreCase);
            var btn = active
                ? UiKit.PrimaryButton(label, (_, _) => { _selectedCategory = cat; RenderCategoryPills(); RenderResults(); }, new Thickness(0, 0, 6, 4))
                : UiKit.SecondaryButton(label, (_, _) => { _selectedCategory = cat; RenderCategoryPills(); RenderResults(); }, new Thickness(0, 0, 6, 4));
            btn.Padding = new Thickness(8, 3, 8, 3);
            btn.FontSize = 11.5;
            _categoryPanel.Children.Add(btn);
        }

        AddPill($"All ({_allResults.Count})", "All");
        foreach (var grp in counts)
            AddPill($"{grp.Key} ({grp.Count()})", grp.Key);
    }

    private void RenderResults()
    {
        _resultsList.Items.Clear();
        var filtered = _selectedCategory == "All"
            ? _allResults
            : _allResults.Where(r => string.Equals(r.Category, _selectedCategory, StringComparison.OrdinalIgnoreCase)).ToList();

        if (filtered.Count == 0)
        {
            RenderHint($"No matches for \"{_queryBox.Text.Trim()}\".");
            return;
        }

        foreach (var res in filtered.Take(80))
        {
            var row = new StackPanel { Margin = new Thickness(2, 3, 2, 3) };

            var top = new DockPanel();
            var badge = UiKit.Pill(res.Subtitle, "#E0E7FF", "#3730A3", new Thickness(8, 0, 0, 0));
            DockPanel.SetDock(badge, Dock.Right);
            top.Children.Add(badge);

            var titleTb = new TextBlock
            {
                Text = $"{res.Icon}  {res.Title}",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            top.Children.Add(titleTb);
            row.Children.Add(top);

            if (!string.IsNullOrWhiteSpace(res.Snippet))
            {
                var snipTb = new TextBlock
                {
                    Text = res.Snippet,
                    FontSize = 11.5,
                    Margin = new Thickness(24, 2, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                snipTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                row.Children.Add(snipTb);
            }

            _resultsList.Items.Add(new ListBoxItem { Content = row, Tag = res, Padding = new Thickness(8, 5, 8, 5) });
        }

        if (_resultsList.Items.Count > 0)
            _resultsList.SelectedIndex = 0;
    }

    private void RenderHint(string text)
    {
        _resultsList.Items.Clear();
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(8, 16, 8, 16)
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        _resultsList.Items.Add(new ListBoxItem { Content = tb, IsEnabled = false });
    }

    private void OpenSelected()
    {
        if (_resultsList.SelectedItem is ListBoxItem lbi && lbi.Tag is PluginSearchResult res)
        {
            Close();
            res.Navigate();
        }
    }
}
