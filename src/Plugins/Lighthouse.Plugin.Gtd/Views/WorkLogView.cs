using System.Text;
using System.Windows;
using System.Windows.Controls;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Gtd.Views;

/// <summary>
/// Accountability & Work Log view: shows everything completed (today, this week, this month, all time)
/// with one-click Markdown summary export for standups and reviews.
/// </summary>
public sealed class WorkLogView : UserControl
{
    private readonly IPluginHost _host;
    private readonly StackPanel _statsPanel;
    private readonly StackPanel _filterBar;
    private readonly StackPanel _listPanel;
    private int _daysFilter = 7;
    private string _sortBy = "done";
    private bool _sortAsc;
    private string? _highlightTaskId;

    public WorkLogView(IPluginHost host, string? highlightTaskId = null)
    {
        _host = host;
        _highlightTaskId = highlightTaskId;
        if (!string.IsNullOrEmpty(highlightTaskId))
            _daysFilter = 9999;

        var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var copyBtn = UiKit.PrimaryButton("📋 Copy Summary (Markdown)", (_, _) => CopyMarkdownSummary());
        var header = UiKit.PageHeader(
            "Work Log — Completed Tasks",
            "Track what you've actually accomplished across projects and areas for accountability & standups.",
            copyBtn);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        _statsPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        Grid.SetRow(_statsPanel, 1);
        root.Children.Add(_statsPanel);

        _filterBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        Grid.SetRow(_filterBar, 2);
        root.Children.Add(_filterBar);

        _listPanel = new StackPanel();
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _listPanel };
        Grid.SetRow(scroll, 3);
        root.Children.Add(scroll);

        Content = root;
        _host.Events.VaultChanged += OnVaultChanged;
        Unloaded += (_, _) => _host.Events.VaultChanged -= OnVaultChanged;
        Render(_host.Vault.CurrentSnapshot);
    }

    private void OnVaultChanged(VaultSnapshot snap) => Dispatcher.BeginInvoke(() => Render(snap));

    private List<GtdTask> GetFiltered(VaultSnapshot snap)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var completed = snap.AllTasks.Where(t => t.IsCompleted);
        if (_daysFilter < 9999)
        {
            var cutoff = today.AddDays(-_daysFilter);
            completed = completed.Where(t => t.DoneDate.HasValue && t.DoneDate.Value >= cutoff);
        }
        IEnumerable<GtdTask> sorted = _sortBy switch
        {
            "created" => _sortAsc
                ? completed.OrderBy(t => t.CreatedDate ?? DateOnly.MaxValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
                : completed.OrderByDescending(t => t.CreatedDate ?? DateOnly.MinValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
            "due" => _sortAsc
                ? completed.OrderBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
                : completed.OrderByDescending(t => t.DueDate ?? DateOnly.MinValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
            "title" => _sortAsc
                ? completed.OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
                : completed.OrderByDescending(t => t.Title, StringComparer.OrdinalIgnoreCase),
            "project" => _sortAsc
                ? completed.OrderBy(t => t.ProjectTitle ?? "", StringComparer.OrdinalIgnoreCase).ThenByDescending(t => t.DoneDate ?? DateOnly.MinValue)
                : completed.OrderByDescending(t => t.ProjectTitle ?? "", StringComparer.OrdinalIgnoreCase).ThenByDescending(t => t.DoneDate ?? DateOnly.MinValue),
            _ => _sortAsc
                ? completed.OrderBy(t => t.DoneDate ?? DateOnly.MaxValue).ThenBy(t => t.ProjectTitle ?? "")
                : completed.OrderByDescending(t => t.DoneDate ?? DateOnly.MinValue).ThenBy(t => t.ProjectTitle ?? "")
        };
        return sorted.ToList();
    }

    private void CopyMarkdownSummary()
    {
        var items = GetFiltered(_host.Vault.CurrentSnapshot);
        var sb = new StringBuilder();
        sb.AppendLine($"## Completed Work ({(_daysFilter == 0 ? "Today" : _daysFilter == 9999 ? "All Time" : $"Last {_daysFilter} Days")})");
        foreach (var grp in items.GroupBy(t => t.ProjectTitle ?? "General"))
        {
            sb.AppendLine($"### {grp.Key}");
            foreach (var t in grp)
                sb.AppendLine($"- [x] {t.Title}{(t.DoneDate.HasValue ? $" ({t.DoneDate:yyyy-MM-dd})" : "")}");
        }
        Clipboard.SetText(sb.ToString());
        _host.ShowToast($"Copied {items.Count} completed items as Markdown!");
    }

    private void Render(VaultSnapshot snap)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var allDone = snap.AllTasks.Where(t => t.IsCompleted).ToList();
        var doneToday = allDone.Count(t => t.DoneDate == today);
        var doneWeek = allDone.Count(t => t.DoneDate.HasValue && t.DoneDate.Value >= today.AddDays(-7));
        var doneMonth = allDone.Count(t => t.DoneDate.HasValue && t.DoneDate.Value >= today.AddDays(-30));

        _statsPanel.Children.Clear();
        _statsPanel.Children.Add(StatCard("Today", doneToday.ToString()));
        _statsPanel.Children.Add(StatCard("Last 7 Days", doneWeek.ToString()));
        _statsPanel.Children.Add(StatCard("Last 30 Days", doneMonth.ToString()));
        _statsPanel.Children.Add(StatCard("Total Logged", allDone.Count.ToString()));

        _filterBar.Children.Clear();
        foreach (var (label, days) in new[] { ("Today", 0), ("Last 7 Days", 7), ("Last 30 Days", 30), ("All Time", 9999) })
        {
            var btn = _daysFilter == days
                ? UiKit.PrimaryButton(label, (_, _) => { _daysFilter = days; Render(_host.Vault.CurrentSnapshot); }, new Thickness(0, 0, 8, 0))
                : UiKit.SecondaryButton(label, (_, _) => { _daysFilter = days; Render(_host.Vault.CurrentSnapshot); }, new Thickness(0, 0, 8, 0));
            _filterBar.Children.Add(btn);
        }
        var sortBar = UiKit.SortBar(
            new[]
            {
                ("done", "Done Date"),
                ("created", "Create Date"),
                ("due", "Due Date"),
                ("title", "Title"),
                ("project", "Project")
            },
            _sortBy,
            _sortAsc,
            (by, asc) => { _sortBy = by; _sortAsc = asc; Render(_host.Vault.CurrentSnapshot); });
        sortBar.Margin = new Thickness(12, 0, 0, 0);
        _filterBar.Children.Add(sortBar);

        _listPanel.Children.Clear();
        var items = GetFiltered(snap);
        if (items.Count == 0)
        {
            var empty = new TextBlock { Text = "No completed tasks in this window yet. Check off a Next Action to see it logged here!" };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _listPanel.Children.Add(UiKit.Card(empty));
            return;
        }

        foreach (var group in items.GroupBy(t => t.DoneDate?.ToString("yyyy-MM-dd") ?? "Undated"))
        {
            var dateHeader = new TextBlock
            {
                Text = group.Key,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 8, 0, 6)
            };
            dateHeader.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            _listPanel.Children.Add(dateHeader);

            foreach (var task in group)
            {
                var row = UiKit.TaskRow(task, _host);
                if (!string.IsNullOrEmpty(_highlightTaskId) &&
                    task.Id.Equals(_highlightTaskId, StringComparison.OrdinalIgnoreCase))
                {
                    row.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                    row.BorderThickness = new Thickness(2);
                    row.Loaded += (_, _) => row.BringIntoView();
                }
                _listPanel.Children.Add(row);
            }
        }
    }

    private static Border StatCard(string label, string value)
    {
        var sp = new StackPanel { MinWidth = 110 };
        var val = new TextBlock { Text = value, FontSize = 24, FontWeight = FontWeights.Bold };
        val.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        var lbl = new TextBlock { Text = label, FontSize = 12 };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(val);
        sp.Children.Add(lbl);
        return UiKit.Card(sp, new Thickness(14, 10, 14, 10), new Thickness(0, 0, 10, 0));
    }
}
