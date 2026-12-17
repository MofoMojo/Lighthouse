using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Gtd.Views;

public enum TaskViewMode
{
    NextActions,
    WaitingFor,
    CalendarAndTickler,
    SomedayMaybe
}

public sealed class TaskListView : UserControl
{
    private readonly IPluginHost _host;
    private readonly TaskViewMode _mode;
    private readonly StackPanel _listPanel;
    private readonly WrapPanel _filterPanel;
    private readonly TextBox _searchBox;
    private readonly TextBox _quickAddBox;
    private readonly TextBox _quickExtraBox;
    private readonly TextBox _quickLinkBox;
    private string _selectedContext = "All";
    private string _selectedEnergy = "All";
    private string _sortBy = "default";
    private bool _sortAsc = true;
    private string? _highlightTaskId;

    public TaskListView(IPluginHost host, TaskViewMode mode, string? highlightTaskId = null)
    {
        _host = host;
        _mode = mode;
        _highlightTaskId = highlightTaskId;

        var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var (title, subtitle) = mode switch
        {
            TaskViewMode.WaitingFor => ("Waiting For", "Delegated tasks and external dependencies. Review weekly to follow up."),
            TaskViewMode.CalendarAndTickler => ("Calendar & Tickler", "Hard date/time commitments and deferred items scheduled to resurface later."),
            TaskViewMode.SomedayMaybe => ("Someday / Maybe", "Ideas and future possibilities parked safely out of your active runway."),
            _ => ("Next Actions", "Concrete physical next steps across all projects and lists. Filter by @context or energy.")
        };

        _searchBox = UiKit.StyledTextBox("Filter tasks...", 200);
        _searchBox.TextChanged += (_, _) => Render(_host.Vault.CurrentSnapshot);
        var header = UiKit.PageHeader(title, subtitle, _searchBox);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // Quick-add bar
        var addGrid = new Grid();
        addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _quickAddBox = UiKit.StyledTextBox($"Add to {title}...", 200);
        _quickAddBox.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) QuickAdd(); };
        Grid.SetColumn(_quickAddBox, 0);
        addGrid.Children.Add(_quickAddBox);

        var extraPlaceholder = mode switch
        {
            TaskViewMode.WaitingFor => "Waiting on (Name)...",
            TaskViewMode.CalendarAndTickler => "Date YYYY-MM-DD...",
            _ => "@context (e.g. @computer)..."
        };
        _quickExtraBox = UiKit.StyledTextBox(extraPlaceholder, 130);
        _quickExtraBox.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_quickExtraBox, 1);
        addGrid.Children.Add(_quickExtraBox);

        _quickLinkBox = UiKit.StyledTextBox("Email/URL link (optional)...", 130);
        _quickLinkBox.Margin = new Thickness(8, 0, 8, 0);
        Grid.SetColumn(_quickLinkBox, 2);
        addGrid.Children.Add(_quickLinkBox);

        var addBtn = UiKit.PrimaryButton("＋ Add", (_, _) => QuickAdd());
        Grid.SetColumn(addBtn, 3);
        addGrid.Children.Add(addBtn);

        var addCard = UiKit.Card(addGrid, new Thickness(12), new Thickness(0, 0, 0, 12));
        Grid.SetRow(addCard, 1);
        root.Children.Add(addCard);

        _filterPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        Grid.SetRow(_filterPanel, 2);
        root.Children.Add(_filterPanel);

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

    private void QuickAdd()
    {
        var title = _quickAddBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title)) return;

        var task = new GtdTask { Title = title };
        var extra = _quickExtraBox.Text.Trim();
        if (_mode == TaskViewMode.WaitingFor)
        {
            task.WaitingFor = string.IsNullOrWhiteSpace(extra) ? "Someone" : extra;
            task.RequestedDate = DateOnly.FromDateTime(DateTime.Today);
        }
        else if (_mode == TaskViewMode.CalendarAndTickler)
        {
            task.DueDate = DateOnly.TryParseExact(extra, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d
                : DateOnly.FromDateTime(DateTime.Today);
        }
        else if (!string.IsNullOrWhiteSpace(extra))
        {
            task.Context = extra.StartsWith('@') ? extra : "@" + extra;
        }

        var link = _quickLinkBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(link))
        {
            var kind = MarkdownParser.ClassifyLink(link);
            task.Links.Add(new LinkRef { Label = kind == LinkKind.Email ? "Email" : "Link", Target = link, Kind = kind });
        }

        var listKind = _mode switch
        {
            TaskViewMode.WaitingFor => GtdListKind.WaitingFor,
            TaskViewMode.CalendarAndTickler => GtdListKind.Calendar,
            TaskViewMode.SomedayMaybe => GtdListKind.SomedayMaybe,
            _ => GtdListKind.NextAction
        };

        _host.Vault.AddTaskToList(listKind, task);
        _quickAddBox.Clear();
        _quickExtraBox.Clear();
        _quickLinkBox.Clear();
    }

    private void Render(VaultSnapshot snap)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        _filterPanel.Children.Clear();

        var baseOpenNextActions = _mode == TaskViewMode.NextActions
            ? snap.AllTasks
                .Where(t => !t.IsCompleted
                            && t.ListKind is GtdListKind.NextAction or GtdListKind.ProjectTask or GtdListKind.AreaRitual
                            && string.IsNullOrEmpty(t.WaitingFor)
                            && !t.IsDeferredFuture(today))
                .ToList()
            : null;

        if (_mode == TaskViewMode.NextActions && baseOpenNextActions != null)
        {
            // Dynamic @context pills: only show contexts that actually have open tasks (plus All)
            var activeContextCounts = baseOpenNextActions
                .Where(t => !string.IsNullOrWhiteSpace(t.Context))
                .GroupBy(t => t.Context!, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (_selectedContext != "All" && !activeContextCounts.Any(g => g.Key.Equals(_selectedContext, StringComparison.OrdinalIgnoreCase)))
                _selectedContext = "All";

            var allBtn = _selectedContext == "All"
                ? UiKit.PrimaryButton($"All ({baseOpenNextActions.Count})", (_, _) => { _selectedContext = "All"; Render(snap); }, new Thickness(0, 0, 6, 6))
                : UiKit.SecondaryButton($"All ({baseOpenNextActions.Count})", (_, _) => { _selectedContext = "All"; Render(snap); }, new Thickness(0, 0, 6, 6));
            allBtn.Padding = new Thickness(10, 4, 10, 4);
            allBtn.FontSize = 12;
            _filterPanel.Children.Add(allBtn);

            foreach (var grp in activeContextCounts)
            {
                var ctx = grp.Key;
                var label = $"{ctx} ({grp.Count()})";
                var isSelected = ctx.Equals(_selectedContext, StringComparison.OrdinalIgnoreCase);
                var btn = isSelected
                    ? UiKit.PrimaryButton(label, (_, _) => { _selectedContext = ctx; Render(snap); }, new Thickness(0, 0, 6, 6))
                    : UiKit.SecondaryButton(label, (_, _) => { _selectedContext = ctx; Render(snap); }, new Thickness(0, 0, 6, 6));
                btn.Padding = new Thickness(10, 4, 10, 4);
                btn.FontSize = 12;
                _filterPanel.Children.Add(btn);
            }

            foreach (var en in new[] { "All", "low", "med", "high" })
            {
                var label = en == "All" ? "⚡ Any Energy" : "⚡ " + en;
                var btn = en == _selectedEnergy
                    ? UiKit.PrimaryButton(label, (_, _) => { _selectedEnergy = en; Render(snap); }, new Thickness(6, 0, 0, 6))
                    : UiKit.SecondaryButton(label, (_, _) => { _selectedEnergy = en; Render(snap); }, new Thickness(6, 0, 0, 6));
                btn.Padding = new Thickness(10, 4, 10, 4);
                btn.FontSize = 12;
                _filterPanel.Children.Add(btn);
            }
        }

        var sortBar = UiKit.SortBar(
            new[]
            {
                ("default", "Smart Default"),
                ("created", "Create Date"),
                ("due", "Due Date"),
                ("title", "Title"),
                ("project", "Project"),
                ("pct", "% Complete")
            },
            _sortBy,
            _sortAsc,
            (by, asc) => { _sortBy = by; _sortAsc = asc; Render(snap); });
        sortBar.Margin = new Thickness(_mode == TaskViewMode.NextActions ? 14 : 0, 0, 0, 6);
        _filterPanel.Children.Add(sortBar);

        IEnumerable<GtdTask> query = _mode switch
        {
            TaskViewMode.WaitingFor => snap.AllTasks
                .Where(t => !t.IsCompleted && (t.ListKind == GtdListKind.WaitingFor || !string.IsNullOrEmpty(t.WaitingFor)))
                .OrderBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.RequestedDate ?? DateOnly.MaxValue),

            TaskViewMode.CalendarAndTickler => snap.AllTasks
                .Where(t => !t.IsCompleted && (t.ListKind == GtdListKind.Calendar || t.DueDate.HasValue || t.IsDeferredFuture(today)))
                .OrderBy(t => t.DueDate ?? t.DeferDate ?? DateOnly.MaxValue),

            TaskViewMode.SomedayMaybe => snap.AllTasks
                .Where(t => !t.IsCompleted && t.ListKind == GtdListKind.SomedayMaybe),

            _ => snap.AllTasks
                .Where(t => !t.IsCompleted
                            && t.ListKind is GtdListKind.NextAction or GtdListKind.ProjectTask or GtdListKind.AreaRitual
                            && string.IsNullOrEmpty(t.WaitingFor)
                            && !t.IsDeferredFuture(today))
                .OrderByDescending(t => t.IsOverdue(today))
                .ThenBy(t => t.DueDate ?? DateOnly.MaxValue)
                .ThenBy(t => t.ProjectTitle ?? string.Empty)
        };

        if (_mode == TaskViewMode.NextActions)
        {
            if (_selectedContext != "All")
                query = query.Where(t => string.Equals(t.Context, _selectedContext, StringComparison.OrdinalIgnoreCase));
            if (_selectedEnergy != "All")
                query = query.Where(t => string.Equals(t.Energy, _selectedEnergy, StringComparison.OrdinalIgnoreCase));
        }

        var search = _searchBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(t =>
                t.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (t.Details?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (t.ProjectTitle?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (t.WaitingFor?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (t.Context?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        query = ApplyTaskSort(query, _sortBy, _sortAsc);

        var items = query.ToList();
        _listPanel.Children.Clear();

        if (items.Count == 0)
        {
            var empty = new TextBlock { Text = "No matching items here.", FontSize = 13.5, Margin = new Thickness(6, 20, 6, 20) };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _listPanel.Children.Add(empty);
            return;
        }

        foreach (var task in items)
        {
            var card = UiKit.TaskRow(task, _host);
            if (!string.IsNullOrEmpty(_highlightTaskId) &&
                task.Id.Equals(_highlightTaskId, StringComparison.OrdinalIgnoreCase))
            {
                card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                card.BorderThickness = new Thickness(2);
                card.Loaded += (_, _) => card.BringIntoView();
            }
            if (_mode == TaskViewMode.SomedayMaybe)
            {
                var promoteRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(26, 6, 0, 0) };
                if (_host.IsPluginEnabled("lighthouse.plugin.para"))
                {
                    promoteRow.Children.Add(UiKit.SecondaryButton("📁 Promote to Project", (_, _) =>
                    {
                        UiKit.ShowPromoteTaskToProjectDialog(task, _host);
                    }, new Thickness(0, 0, 6, 0)));
                }
                promoteRow.Children.Add(UiKit.SecondaryButton("→ Move to Next Actions", (_, _) =>
                {
                    _host.Vault.AddTaskToList(GtdListKind.NextAction, new GtdTask { Title = task.Title, Links = task.Links });
                    _host.Vault.DeleteTask(task);
                    _host.ShowToast("Moved to Next Actions");
                }));
                if (card.Child is Grid g && g.Children[1] is StackPanel body)
                    body.Children.Add(promoteRow);
            }
            _listPanel.Children.Add(card);
        }
    }

    private static IEnumerable<GtdTask> ApplyTaskSort(IEnumerable<GtdTask> source, string sortBy, bool asc) => sortBy switch
    {
        "created" => asc
            ? source.OrderBy(t => t.CreatedDate ?? DateOnly.MaxValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(t => t.CreatedDate ?? DateOnly.MinValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
        "due" => asc
            ? source.OrderBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(t => t.DueDate ?? DateOnly.MinValue).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
        "title" => asc
            ? source.OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(t => t.Title, StringComparer.OrdinalIgnoreCase),
        "project" => asc
            ? source.OrderBy(t => t.ProjectTitle ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(t => t.ProjectTitle ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
        "pct" => asc
            ? source.OrderBy(t => t.PercentComplete ?? -1).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(t => t.PercentComplete ?? -1).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
        _ => asc ? source : source.Reverse()
    };
}
