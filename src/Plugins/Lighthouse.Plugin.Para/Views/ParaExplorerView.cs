using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Para.Views;

public sealed class ParaExplorerView : UserControl
{
    private readonly IPluginHost _host;
    private ParaCategory _activeCategory;
    private ParaItem? _selected;
    private bool _editRawMarkdown;
    private string? _resourceTopicFilter; // null = All, "" = Root, or "Topic/Sub"
    private string? _projectAreaFilter; // null = All Areas, "" = No Area, or an Area slug
    private string _listSortBy = "title";
    private bool _listSortAsc = true;
    private string _taskSortBy = "default";
    private bool _taskSortAsc = true;

    // Preserves in-progress detail edits across background FileSystemWatcher/OneDrive refreshes
    private string? _draftItemPath;
    private bool _isDetailDirty;
    private DateOnly? _draftDue;
    private DateOnly? _draftCreated;
    private string? _draftArea;
    private string? _draftStatus;
    private string? _draftOverview;
    private string? _draftOutcome;
    private string? _draftStatusNotes;
    private string? _draftResourceBody;

    public bool CanNavigateAway() => ConfirmDiscardPendingChanges();

    private bool ConfirmDiscardPendingChanges()
    {
        if (!_isDetailDirty) return true;
        var title = _selected?.Title ?? "this item";
        var discard = ThemedDialog.Confirm(
            Window.GetWindow(this),
            "Unsaved Changes",
            $"You have unsaved changes to \"{title}\".\n\nDiscard your changes and leave without saving?",
            confirmLabel: "Discard Changes",
            isDanger: true);
        if (discard)
            _isDetailDirty = false;
        return discard;
    }

    private readonly StackPanel _tabsPanel;
    private readonly TextBox _newTitleBox;
    private readonly DatePicker _newDuePicker;
    private readonly TextBox _filterBox;
    private readonly StackPanel _cardsPanel;
    private readonly Border _detailHost;

    public ParaExplorerView(IPluginHost host, ParaCategory initialCategory = ParaCategory.Projects)
    {
        _host = host;
        _activeCategory = initialCategory;

        var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _filterBox = UiKit.StyledTextBox("Filter items or text...", 190);
        _filterBox.TextChanged += (_, _) => Render(_host.Vault.CurrentSnapshot);
        var openVaultBtn = UiKit.SecondaryButton("Open Vault in VS Code", (_, _) =>
            _host.OpenInVsCode(_host.Vault.ActiveVault.RootPath), new Thickness(8, 0, 0, 0));
        var headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        headerRight.Children.Add(_filterBox);
        headerRight.Children.Add(openVaultBtn);
        var header = UiKit.PageHeader(
            "PARA Explorer",
            "Organize by actionability: Projects (finish line) · Areas (ongoing) · Resources (reference) · Archives (inactive).",
            headerRight);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        _tabsPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        Grid.SetRow(_tabsPanel, 1);
        root.Children.Add(_tabsPanel);

        // Quick-create bar
        var createGrid = new Grid();
        createGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        createGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        createGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _newTitleBox = UiKit.StyledTextBox(
            initialCategory == ParaCategory.Resources
                ? "New Resource (or Topic / Resource title)..."
                : "New Project / Area / Resource title...",
            200);
        _newTitleBox.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) CreateNewItem(); };
        Grid.SetColumn(_newTitleBox, 0);
        createGrid.Children.Add(_newTitleBox);

        _newDuePicker = new DatePicker
        {
            Margin = new Thickness(8, 0, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Optional target due date (for Projects)"
        };
        Grid.SetColumn(_newDuePicker, 1);
        createGrid.Children.Add(_newDuePicker);

        var createBtn = UiKit.PrimaryButton("＋ Create", (_, _) => CreateNewItem());
        Grid.SetColumn(createBtn, 2);
        createGrid.Children.Add(createBtn);

        var createCard = UiKit.Card(createGrid, new Thickness(12), new Thickness(0, 0, 0, 14));
        Grid.SetRow(createCard, 2);
        root.Children.Add(createCard);

        // Split view: left list of PARA items, right detail/editor
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });

        _cardsPanel = new StackPanel();
        var leftScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _cardsPanel };
        Grid.SetColumn(leftScroll, 0);
        split.Children.Add(leftScroll);

        _detailHost = UiKit.Card(new TextBlock { Text = "Select an item to inspect or edit." }, new Thickness(16), new Thickness(0));
        _detailHost.AllowDrop = true;
        _detailHost.Drop += OnDetailFileDrop;
        var rightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _detailHost };
        Grid.SetColumn(rightScroll, 2);
        split.Children.Add(rightScroll);

        Grid.SetRow(split, 3);
        root.Children.Add(split);

        Content = root;

        _host.Events.VaultChanged += OnVaultChanged;
        Unloaded += (_, _) => _host.Events.VaultChanged -= OnVaultChanged;
        Render(_host.Vault.CurrentSnapshot);
    }

    public void SelectFile(string filePathOrSlug)
    {
        var snap = _host.Vault.CurrentSnapshot;
        var all = snap.Projects.Concat(snap.Areas).Concat(snap.Resources).Concat(snap.Archives);
        var match = all.FirstOrDefault(i =>
            i.FilePath.Equals(filePathOrSlug, StringComparison.OrdinalIgnoreCase) ||
            i.Slug.Equals(filePathOrSlug, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            if (_selected != null && !match.FilePath.Equals(_selected.FilePath, StringComparison.OrdinalIgnoreCase) && !ConfirmDiscardPendingChanges())
                return;
            _activeCategory = match.Category;
            _resourceTopicFilter = null;
            if (!string.IsNullOrEmpty(_filterBox.Text)) _filterBox.Clear();
            _selected = match;
            _isDetailDirty = false;
            Render(snap);
        }
    }

    private void OnVaultChanged(VaultSnapshot snap) => Dispatcher.BeginInvoke(() => Render(snap));

    private void CreateNewItem()
    {
        var title = _newTitleBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(title)) return;
        if (!ConfirmDiscardPendingChanges()) return;

        DateOnly? due = _newDuePicker.SelectedDate.HasValue
            ? DateOnly.FromDateTime(_newDuePicker.SelectedDate.Value)
            : null;

        ParaItem created = _activeCategory switch
        {
            ParaCategory.Areas => _host.Vault.CreateArea(title),
            ParaCategory.Resources => _host.Vault.CreateResource(title),
            _ => _host.Vault.CreateProject(title, dueDate: due)
        };

        _selected = created;
        _isDetailDirty = false;
        _newTitleBox.Clear();
        _newDuePicker.SelectedDate = null;
        Render(_host.Vault.CurrentSnapshot);
    }

    private void OnDetailFileDrop(object sender, DragEventArgs e)
    {
        if (_selected == null) return;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (var f in files)
            {
                if (!File.Exists(f)) continue;
                var link = _host.Vault.AttachFileToFolder(_selected.FolderPath, f);
                _host.Vault.AppendNoteLink(_selected.FilePath, link);
            }
            _host.ShowToast($"Attached {files.Length} file(s) to {_selected.Title}");
        }
    }

    private void Render(VaultSnapshot snap)
    {
        _tabsPanel.Children.Clear();
        var tabs = new (ParaCategory Cat, string Label, int Count)[]
        {
            (ParaCategory.Areas, "🌱 Areas", snap.Areas.Count),
            (ParaCategory.Projects, "📁 Projects", snap.Projects.Count),
            (ParaCategory.Resources, "📚 Resources", snap.Resources.Count),
            (ParaCategory.Archives, "🗄 Archives", snap.Archives.Count)
        };

        foreach (var (cat, label, count) in tabs)
        {
            var text = $"{label} ({count})";
            var targetViewId = cat switch
            {
                ParaCategory.Areas => "para.areas",
                ParaCategory.Projects => "para.projects",
                ParaCategory.Resources => "para.resources",
                _ => "para.archives"
            };
            var btn = cat == _activeCategory
                ? UiKit.PrimaryButton(text, (_, _) => { }, new Thickness(0, 0, 8, 0))
                : UiKit.SecondaryButton(text, (_, _) => _host.NavigateTo(targetViewId), new Thickness(0, 0, 8, 0));
            _tabsPanel.Children.Add(btn);
        }

        if (_activeCategory == ParaCategory.Projects)
        {
            var activeCount = snap.Projects.Count(p => p.Status == "active");
            var (bg, fg, msg) = activeCount > 15
                ? ("#FEF3C7", "#92400E", $"⚠ {activeCount} active (PARA recommends 10–15)")
                : ("#DCFCE7", "#166534", $"✓ {activeCount} active (PARA target: 10–15)");
            _tabsPanel.Children.Add(UiKit.Pill(msg, bg, fg, new Thickness(8, 0, 0, 0)));
        }

        var items = _activeCategory switch
        {
            ParaCategory.Areas => snap.Areas,
            ParaCategory.Resources => snap.Resources,
            ParaCategory.Archives => snap.Archives,
            _ => snap.Projects
        };

        var resourceTopics = _activeCategory == ParaCategory.Resources
            ? snap.Resources.Where(r => !string.IsNullOrWhiteSpace(r.TopicPath)).Select(r => r.TopicPath!).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t).ToList()
            : new List<string>();

        if (_activeCategory == ParaCategory.Resources && _resourceTopicFilter != null)
        {
            items = _resourceTopicFilter == string.Empty
                ? items.Where(r => string.IsNullOrWhiteSpace(r.TopicPath)).ToList()
                : items.Where(r => string.Equals(r.TopicPath, _resourceTopicFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var projectAreas = _activeCategory == ParaCategory.Projects
            ? snap.Areas.Where(a => snap.Projects.Any(p => string.Equals(p.AreaSlug, a.Slug, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ToList()
            : new List<ParaItem>();
        var noAreaProjectCount = snap.Projects.Count(p => string.IsNullOrWhiteSpace(p.AreaSlug));

        if (_activeCategory == ParaCategory.Projects && _projectAreaFilter != null)
        {
            items = _projectAreaFilter == string.Empty
                ? items.Where(p => string.IsNullOrWhiteSpace(p.AreaSlug)).ToList()
                : items.Where(p => string.Equals(p.AreaSlug, _projectAreaFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var filterQ = _filterBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(filterQ))
        {
            items = items.Where(i =>
                i.Title.Contains(filterQ, StringComparison.OrdinalIgnoreCase) ||
                i.Overview.Contains(filterQ, StringComparison.OrdinalIgnoreCase) ||
                i.Outcome.Contains(filterQ, StringComparison.OrdinalIgnoreCase) ||
                i.StatusNotes.Contains(filterQ, StringComparison.OrdinalIgnoreCase) ||
                (i.TopicPath?.Contains(filterQ, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (i.AreaSlug?.Contains(filterQ, StringComparison.OrdinalIgnoreCase) ?? false) ||
                i.Tasks.Any(t => t.Title.Contains(filterQ, StringComparison.OrdinalIgnoreCase)) ||
                (File.Exists(i.FilePath) && File.ReadAllText(i.FilePath).Contains(filterQ, StringComparison.OrdinalIgnoreCase)) ||
                i.AttachmentPaths.Any(a => a.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && File.Exists(a) && File.ReadAllText(a).Contains(filterQ, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        items = ApplyParaSort(items, _listSortBy, _listSortAsc).ToList();

        if (_selected != null)
            _selected = items.FirstOrDefault(i => i.FilePath.Equals(_selected.FilePath, StringComparison.OrdinalIgnoreCase));
        _selected ??= items.FirstOrDefault();

        _cardsPanel.Children.Clear();
        var listSortBar = UiKit.SortBar(
            new[]
            {
                ("title", "Title"),
                ("created", "Create Date"),
                ("due", "Due Date"),
                ("modified", "Last Modified"),
                ("tasks", "Open Tasks")
            },
            _listSortBy,
            _listSortAsc,
            (by, asc) => { _listSortBy = by; _listSortAsc = asc; Render(snap); });
        listSortBar.Margin = new Thickness(0, 0, 0, 8);
        _cardsPanel.Children.Add(listSortBar);
        if (_activeCategory == ParaCategory.Resources && resourceTopics.Count > 0)
        {
            var topicBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            void AddTopicPill(string lbl, string? filterVal)
            {
                var active = _resourceTopicFilter == filterVal;
                var b = active
                    ? UiKit.PrimaryButton(lbl, (_, _) => { if (!ConfirmDiscardPendingChanges()) return; _resourceTopicFilter = filterVal; Render(snap); }, new Thickness(0, 0, 5, 5))
                    : UiKit.SecondaryButton(lbl, (_, _) => { if (!ConfirmDiscardPendingChanges()) return; _resourceTopicFilter = filterVal; Render(snap); }, new Thickness(0, 0, 5, 5));
                b.Padding = new Thickness(8, 3, 8, 3);
                b.FontSize = 11.5;
                topicBar.Children.Add(b);
            }
            AddTopicPill($"All ({snap.Resources.Count})", null);
            AddTopicPill("Root", "");
            foreach (var tp in resourceTopics)
                AddTopicPill("📁 " + tp, tp);
            _cardsPanel.Children.Add(topicBar);
        }
        if (_activeCategory == ParaCategory.Projects && projectAreas.Count > 0)
        {
            var areaBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            void AddAreaPill(string lbl, string? filterVal)
            {
                var active = _projectAreaFilter == filterVal;
                var b = active
                    ? UiKit.PrimaryButton(lbl, (_, _) => { if (!ConfirmDiscardPendingChanges()) return; _projectAreaFilter = filterVal; Render(snap); }, new Thickness(0, 0, 5, 5))
                    : UiKit.SecondaryButton(lbl, (_, _) => { if (!ConfirmDiscardPendingChanges()) return; _projectAreaFilter = filterVal; Render(snap); }, new Thickness(0, 0, 5, 5));
                b.Padding = new Thickness(8, 3, 8, 3);
                b.FontSize = 11.5;
                areaBar.Children.Add(b);
            }
            AddAreaPill($"All Areas ({snap.Projects.Count})", null);
            foreach (var area in projectAreas)
            {
                var count = snap.Projects.Count(p => string.Equals(p.AreaSlug, area.Slug, StringComparison.OrdinalIgnoreCase));
                AddAreaPill($"🌱 {area.Title} ({count})", area.Slug);
            }
            if (noAreaProjectCount > 0)
                AddAreaPill($"No Area ({noAreaProjectCount})", "");
            _cardsPanel.Children.Add(areaBar);
        }
        Border BuildItemCard(ParaItem item)
        {
            var isSelected = _selected != null && item.FilePath.Equals(_selected.FilePath, StringComparison.OrdinalIgnoreCase);
            var sp = new StackPanel { Cursor = System.Windows.Input.Cursors.Hand };
            var titleTb = new TextBlock { Text = item.Title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            sp.Children.Add(titleTb);

            var pills = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (item.NeedsNextAction)
                pills.Children.Add(UiKit.Pill("⚠ Needs Next Action", "#FEE2E2", "#991B1B"));
            if (item.DueDate.HasValue)
                pills.Children.Add(UiKit.Pill("📅 " + item.DueDate.Value.ToString("yyyy-MM-dd"), "#F1F5F9", "#334155"));
            else if (item.Category == ParaCategory.Projects)
                pills.Children.Add(UiKit.Pill("📅 Ongoing", "#F1F5F9", "#475569"));
            if (item.CreatedDate.HasValue)
                pills.Children.Add(UiKit.Pill("🗓 Created " + item.CreatedDate.Value.ToString("yyyy-MM-dd"), "#F1F5F9", "#64748B"));
            if (!string.IsNullOrWhiteSpace(item.AreaSlug))
                pills.Children.Add(UiKit.Pill("🧭 " + AreaTitleFor(snap, item.AreaSlug), "#E0E7FF", "#3730A3"));
            if (!string.IsNullOrWhiteSpace(item.TopicPath))
                pills.Children.Add(UiKit.Pill("📁 " + item.TopicPath, "#FEF3C7", "#92400E"));
            if (item.Category == ParaCategory.Projects)
            {
                pills.Children.Add(UiKit.Pill($"{item.CompletedTaskCount}/{item.Tasks.Count} done", "#DCFCE7", "#166534"));
            }
            else if (item.Category == ParaCategory.Areas)
            {
                var projCount = snap.Projects.Count(p => string.Equals(p.AreaSlug, item.Slug, StringComparison.OrdinalIgnoreCase));
                pills.Children.Add(UiKit.Pill($"📁 {projCount} project(s)", "#E0E7FF", "#3730A3"));
                if (item.Tasks.Count > 0)
                    pills.Children.Add(UiKit.Pill($"{item.CompletedTaskCount}/{item.Tasks.Count} done", "#DCFCE7", "#166534"));
            }
            if (item.MindMapPaths.Count > 0)
                pills.Children.Add(UiKit.Pill($"🧠 {item.MindMapPaths.Count} map(s)", "#EDE9FE", "#5B21B6"));
            if (item.AttachmentPaths.Count > 0)
                pills.Children.Add(UiKit.Pill($"📎 {item.AttachmentPaths.Count}", "#DBEAFE", "#1D4ED8"));
            if (item.ArchivedFrom.HasValue)
                pills.Children.Add(UiKit.Pill("From " + item.ArchivedFrom.Value, "#F1F5F9", "#475569"));
            sp.Children.Add(pills);

            var card = UiKit.Card(sp, new Thickness(12), new Thickness(0, 0, 0, 8));
            if (isSelected)
            {
                card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                card.BorderThickness = new Thickness(1.8);
                card.Loaded += (_, _) => card.BringIntoView();
            }
            card.MouseLeftButtonUp += (_, _) =>
            {
                if (_selected != null && item.FilePath.Equals(_selected.FilePath, StringComparison.OrdinalIgnoreCase))
                    return;
                if (!ConfirmDiscardPendingChanges()) return;
                _selected = item;
                _editRawMarkdown = false;
                Render(snap);
            };
            return card;
        }

        if (items.Count == 0)
        {
            var empty = new TextBlock { Text = $"No items in {_activeCategory} yet. Create one above!" };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _cardsPanel.Children.Add(UiKit.Card(empty));
        }
        else if (_activeCategory == ParaCategory.Projects)
        {
            // Group Projects under their Area as a top-level hierarchy so related work is easy to spot
            var groups = items.GroupBy(i => i.AreaSlug ?? string.Empty)
                .OrderBy(g => string.IsNullOrEmpty(g.Key) ? 1 : 0)
                .ThenBy(g => AreaTitleFor(snap, g.Key), StringComparer.OrdinalIgnoreCase)
                .ToList();
            var isFirstGroup = true;
            foreach (var group in groups)
            {
                var areaSlug = group.Key;
                var headerText = new TextBlock
                {
                    Text = (string.IsNullOrEmpty(areaSlug) ? "🗂 No Area" : "🌱 " + AreaTitleFor(snap, areaSlug)) + $" ({group.Count()})",
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(2, isFirstGroup ? 0 : 14, 0, 6)
                };
                headerText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                if (!string.IsNullOrEmpty(areaSlug))
                {
                    headerText.Cursor = System.Windows.Input.Cursors.Hand;
                    headerText.MouseLeftButtonUp += (_, _) => _host.NavigateTo("para.areas", areaSlug);
                }
                isFirstGroup = false;
                _cardsPanel.Children.Add(headerText);

                foreach (var item in group)
                    _cardsPanel.Children.Add(BuildItemCard(item));
            }
        }
        else
        {
            foreach (var item in items)
                _cardsPanel.Children.Add(BuildItemCard(item));
        }

        RenderDetail();
    }

    private static string AreaTitleFor(VaultSnapshot snap, string? areaSlug)
    {
        if (string.IsNullOrWhiteSpace(areaSlug)) return "No Area";
        return snap.Areas.FirstOrDefault(a => string.Equals(a.Slug, areaSlug, StringComparison.OrdinalIgnoreCase))?.Title ?? areaSlug;
    }

    private void RenderDetail()
    {
        if (_selected == null)
        {
            var hint = new TextBlock { Text = "Select a PARA item on the left to view tasks, links, mind maps, or edit its Markdown." };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _detailHost.Child = hint;
            return;
        }

        var item = _selected;
        var sp = new StackPanel();

        // Full-width Title + Path first so long Area/Project/Resource names never bunch up
        var heading = new TextBlock { Text = item.Title, FontSize = 19, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        sp.Children.Add(heading);

        var pathTb = new TextBlock { Text = item.FilePath, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 10) };
        pathTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(pathTb);

        // Action bar: keep 1-2 primary actions inline and tuck secondary actions into a ⋯ pull-out menu
        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };

        // Cross-plugin actions contributed by other plugins (e.g. MindMapper's "New Mind Map")
        var targetKind = item.Category switch
        {
            ParaCategory.Projects => "project",
            ParaCategory.Areas => "area",
            ParaCategory.Resources => "resource",
            _ => "archive"
        };
        var pluginActions = _host.GetItemActions(targetKind)
            .Where(a => a.CanExecute == null || a.CanExecute(item))
            .ToList();

        if (pluginActions.Count > 0)
        {
            var first = pluginActions[0];
            btns.Children.Add(UiKit.SecondaryButton($"{first.Icon} {first.Label}", (_, _) => first.Execute(item), new Thickness(0, 0, 6, 0)));
        }

        if (item.Category == ParaCategory.Archives)
        {
            btns.Children.Add(UiKit.PrimaryButton("♻ Restore", (_, _) => _host.Vault.RestoreItem(item), new Thickness(0, 0, 6, 0)));
        }
        else
        {
            btns.Children.Add(UiKit.SecondaryButton(_editRawMarkdown ? "Visual View" : "Edit Markdown", (_, _) =>
            {
                if (!ConfirmDiscardPendingChanges()) return;
                _editRawMarkdown = !_editRawMarkdown;
                RenderDetail();
            }, new Thickness(0, 0, 6, 0)));
        }

        btns.Children.Add(UiKit.OverflowButton(anchor =>
        {
            var menu = new ThemedOverflowMenu(220);

            if (pluginActions.Count > 1)
            {
                menu.AddHeader("PLUGIN ACTIONS");
                foreach (var act in pluginActions.Skip(1))
                    menu.AddItem($"{act.Icon}  {act.Label}", () => act.Execute(item));
                menu.AddDivider();
            }

            menu.AddHeader("ITEM");
            if (item.Category == ParaCategory.Archives)
            {
                menu.AddItem(_editRawMarkdown ? "👁  Visual View" : "📝  Edit Markdown", () =>
                {
                    _editRawMarkdown = !_editRawMarkdown;
                    RenderDetail();
                });
            }

            menu.AddItem("✎  Rename…", () =>
            {
                var next = ThemedDialog.Prompt(
                    Window.GetWindow(this),
                    $"Rename {item.Category}",
                    "New name (updates title & folder/file slug)",
                    initialValue: item.Title,
                    placeholder: "Enter new name...",
                    confirmLabel: "Rename");
                if (!string.IsNullOrWhiteSpace(next) && !next.Equals(item.Title, StringComparison.Ordinal))
                    _selected = _host.Vault.RenameParaItem(item, next);
            });

            menu.AddItem("📝  Open in VS Code", () => _host.OpenInVsCode(item.FilePath));

            if (item.Category != ParaCategory.Archives)
                menu.AddItem("🗄  Archive", () => _host.Vault.ArchiveItem(item));

            menu.AddDivider();
            menu.AddItem("🗑  Delete Permanently…", () =>
            {
                var impact = BuildDeleteImpactSummary(item);
                if (ThemedDialog.Confirm(
                    Window.GetWindow(this),
                    $"Delete {item.Category}",
                    impact,
                    confirmLabel: "Delete Permanently",
                    isDanger: true))
                {
                    _selected = null;
                    _host.Vault.DeleteItem(item);
                }
            }, isDanger: true);

            menu.Show(anchor);
        }, "More item actions (Rename, VS Code, Archive, Delete)"));

        sp.Children.Add(btns);

        if (_editRawMarkdown)
        {
            var rawOriginal = File.Exists(item.FilePath) ? File.ReadAllText(item.FilePath) : string.Empty;
            var editor = new TextBox
            {
                Text = rawOriginal,
                AcceptsReturn = true,
                AcceptsTab = true,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 12.5,
                MinHeight = 360,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(10)
            };
            editor.SetResourceReference(Control.BackgroundProperty, "InputBrush");
            editor.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
            editor.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
            sp.Children.Add(editor);

            var saveMdBtn = UiKit.PrimaryButton("💾 Save Markdown", (_, _) =>
            {
                _host.Vault.SaveMarkdownFile(item.FilePath, editor.Text);
                _host.ShowToast("Saved " + Path.GetFileName(item.FilePath));
            }, new Thickness(0, 10, 0, 0));
            saveMdBtn.Visibility = Visibility.Collapsed;
            editor.TextChanged += (_, _) =>
            {
                saveMdBtn.Visibility = string.Equals(editor.Text, rawOriginal, StringComparison.Ordinal)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            };
            sp.Children.Add(saveMdBtn);

            _detailHost.Child = sp;
            return;
        }

        var isProject = item.Category == ParaCategory.Projects || item.ArchivedFrom == ParaCategory.Projects;
        var isArea = item.Category == ParaCategory.Areas || item.ArchivedFrom == ParaCategory.Areas;
        var isResource = item.Category == ParaCategory.Resources || item.ArchivedFrom == ParaCategory.Resources;

        // Inline Visual Editor for Metadata + Outcome/Focus/Notes (no raw Markdown needed!)
        if (isProject || isArea)
        {
            var useDraft = _isDetailDirty && string.Equals(_draftItemPath, item.FilePath, StringComparison.OrdinalIgnoreCase);

            DatePicker? duePicker = null;
            DatePicker? createdPicker = null;
            ComboBox? areaCombo = null;
            ComboBox? statusCombo = null;

            if (isProject)
            {
                var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

                var initDue = useDraft ? _draftDue : item.DueDate;
                var dueDock = new DockPanel();
                duePicker = new DatePicker
                {
                    SelectedDate = initDue?.ToDateTime(TimeOnly.MinValue),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                var clearDue = UiKit.SecondaryButton("✕", (_, _) => duePicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
                clearDue.Padding = new Thickness(6, 3, 6, 3);
                clearDue.ToolTip = "Clear due date";
                DockPanel.SetDock(clearDue, Dock.Right);
                dueDock.Children.Add(clearDue);
                dueDock.Children.Add(duePicker);
                var dueField = UiKit.LabeledField("Target Due Date", dueDock);
                Grid.SetColumn(dueField, 0);
                metaGrid.Children.Add(dueField);

                var initCreated = useDraft ? _draftCreated : item.CreatedDate;
                var createdDock = new DockPanel();
                createdPicker = new DatePicker
                {
                    SelectedDate = initCreated?.ToDateTime(TimeOnly.MinValue),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                var clearCreated = UiKit.SecondaryButton("✕", (_, _) => createdPicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
                clearCreated.Padding = new Thickness(6, 3, 6, 3);
                clearCreated.ToolTip = "Clear created date";
                DockPanel.SetDock(clearCreated, Dock.Right);
                createdDock.Children.Add(clearCreated);
                createdDock.Children.Add(createdPicker);
                var createdField = UiKit.LabeledField("Created Date", createdDock);
                Grid.SetColumn(createdField, 2);
                metaGrid.Children.Add(createdField);

                var initArea = useDraft ? _draftArea : item.AreaSlug;
                areaCombo = new ComboBox { Padding = new Thickness(6, 4, 6, 4) };
                areaCombo.Items.Add(new ComboBoxItem { Content = "(No Area)", Tag = "" });
                areaCombo.SelectedIndex = 0;
                foreach (var a in _host.Vault.CurrentSnapshot.Areas)
                {
                    var cbi = new ComboBoxItem { Content = a.Title, Tag = a.Slug };
                    areaCombo.Items.Add(cbi);
                    if (string.Equals(a.Slug, initArea, StringComparison.OrdinalIgnoreCase))
                        areaCombo.SelectedItem = cbi;
                }
                var areaField = UiKit.LabeledField("Parent Area", areaCombo);
                Grid.SetColumn(areaField, 4);
                metaGrid.Children.Add(areaField);

                var initStatus = useDraft ? _draftStatus : item.Status;
                statusCombo = new ComboBox { Padding = new Thickness(6, 4, 6, 4) };
                foreach (var st in new[] { "active", "on-hold", "completed" })
                    statusCombo.Items.Add(st);
                statusCombo.SelectedItem = new[] { "active", "on-hold", "completed" }
                    .FirstOrDefault(s => s.Equals(initStatus, StringComparison.OrdinalIgnoreCase)) ?? "active";
                var statusField = UiKit.LabeledField("Status", statusCombo);
                Grid.SetColumn(statusField, 6);
                metaGrid.Children.Add(statusField);

                sp.Children.Add(metaGrid);
            }

            TextBox? overviewBox = null;
            if (isProject)
            {
                overviewBox = UiKit.StyledTextBox(
                    "Describe the background, need, or goal for this project...",
                    220);
                overviewBox.Text = useDraft ? (_draftOverview ?? string.Empty) : (item.Overview ?? string.Empty);
                overviewBox.AcceptsReturn = true;
                overviewBox.TextWrapping = TextWrapping.Wrap;
                overviewBox.MinHeight = 64;
                overviewBox.MaxHeight = 140;
                overviewBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                overviewBox.VerticalContentAlignment = VerticalAlignment.Top;

                var (ovField, _) = MarkdownRenderer.CreateToggleableField(
                    "Overview & Purpose",
                    overviewBox,
                    _host,
                    item.FolderPath,
                    startInPreview: !useDraft && !string.IsNullOrWhiteSpace(overviewBox.Text),
                    previewMaxHeight: 180);
                ovField.Margin = new Thickness(0, 0, 0, 10);
                sp.Children.Add(ovField);
            }

            var cleanOutcome = item.Outcome is "_Define what done looks like._" or "_Ongoing standard to maintain._"
                ? string.Empty
                : item.Outcome;

            var outcomeBox = UiKit.StyledTextBox(
                isArea
                    ? "What ongoing standard do you want to maintain in this area?"
                    : "How will you know this project is finished and ready to archive? (1–2 sentences)...",
                220);
            outcomeBox.Text = useDraft ? (_draftOutcome ?? string.Empty) : cleanOutcome;
            outcomeBox.AcceptsReturn = true;
            outcomeBox.TextWrapping = TextWrapping.Wrap;
            outcomeBox.MinHeight = 64;
            outcomeBox.MaxHeight = 140;
            outcomeBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            outcomeBox.VerticalContentAlignment = VerticalAlignment.Top;

            var (outField, _) = MarkdownRenderer.CreateToggleableField(
                isArea ? "Standards & Focus" : "Outcome Vision (What Success Looks Like)",
                outcomeBox,
                _host,
                item.FolderPath,
                startInPreview: !useDraft && !string.IsNullOrWhiteSpace(outcomeBox.Text),
                previewMaxHeight: 180);
            outField.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(outField);

            TextBox? statusNotesBox = null;
            if (isProject)
            {
                statusNotesBox = UiKit.StyledTextBox(
                    "Log current progress, blockers, or dated status updates...",
                    220);
                statusNotesBox.Text = useDraft ? (_draftStatusNotes ?? string.Empty) : (item.StatusNotes ?? string.Empty);
                statusNotesBox.AcceptsReturn = true;
                statusNotesBox.TextWrapping = TextWrapping.Wrap;
                statusNotesBox.MinHeight = 64;
                statusNotesBox.MaxHeight = 160;
                statusNotesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                statusNotesBox.VerticalContentAlignment = VerticalAlignment.Top;

                var (statusNotesField, _) = MarkdownRenderer.CreateToggleableField(
                    "Status",
                    statusNotesBox,
                    _host,
                    item.FolderPath,
                    startInPreview: !useDraft && !string.IsNullOrWhiteSpace(statusNotesBox.Text),
                    previewMaxHeight: 200);
                statusNotesField.Margin = new Thickness(0, 2, 0, 8);
                sp.Children.Add(statusNotesField);
            }

            var saveRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 14) };
            Button? saveBtn = null;

            bool HasDetailChanges()
            {
                var curOutcome = outcomeBox.Text.Trim();
                if (!string.Equals(curOutcome, cleanOutcome.Trim(), StringComparison.Ordinal))
                    return true;
                if (!isProject) return false;

                var curDue = duePicker?.SelectedDate.HasValue == true
                    ? DateOnly.FromDateTime(duePicker.SelectedDate.Value)
                    : (DateOnly?)null;
                if (curDue != item.DueDate) return true;

                var curCreated = createdPicker?.SelectedDate.HasValue == true
                    ? DateOnly.FromDateTime(createdPicker.SelectedDate.Value)
                    : (DateOnly?)null;
                if (curCreated != item.CreatedDate) return true;

                var curArea = ((areaCombo?.SelectedItem as ComboBoxItem)?.Tag as string) ?? string.Empty;
                if (!string.Equals(curArea, item.AreaSlug ?? string.Empty, StringComparison.OrdinalIgnoreCase)) return true;

                var curStatus = statusCombo?.SelectedItem?.ToString() ?? "active";
                var origStatus = string.IsNullOrWhiteSpace(item.Status) ? "active" : item.Status;
                if (!string.Equals(curStatus, origStatus, StringComparison.OrdinalIgnoreCase)) return true;

                var curOverview = (overviewBox?.Text ?? string.Empty).Trim();
                if (!string.Equals(curOverview, (item.Overview ?? string.Empty).Trim(), StringComparison.Ordinal)) return true;

                var curStatusNotes = (statusNotesBox?.Text ?? string.Empty).Trim();
                if (!string.Equals(curStatusNotes, (item.StatusNotes ?? string.Empty).Trim(), StringComparison.Ordinal)) return true;

                return false;
            }

            void RefreshSaveButtonState()
            {
                if (saveBtn == null) return;
                var changed = HasDetailChanges();
                saveRow.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
            }

            void CaptureDraft()
            {
                _draftItemPath = item.FilePath;
                _isDetailDirty = HasDetailChanges();
                _draftDue = duePicker?.SelectedDate.HasValue == true
                    ? DateOnly.FromDateTime(duePicker.SelectedDate.Value)
                    : null;
                _draftCreated = createdPicker?.SelectedDate.HasValue == true
                    ? DateOnly.FromDateTime(createdPicker.SelectedDate.Value)
                    : null;
                _draftArea = (areaCombo?.SelectedItem as ComboBoxItem)?.Tag as string;
                _draftStatus = statusCombo?.SelectedItem?.ToString();
                _draftOverview = overviewBox?.Text;
                _draftOutcome = outcomeBox.Text;
                _draftStatusNotes = statusNotesBox?.Text;
                RefreshSaveButtonState();
            }

            if (duePicker != null) duePicker.SelectedDateChanged += (_, _) => CaptureDraft();
            if (createdPicker != null) createdPicker.SelectedDateChanged += (_, _) => CaptureDraft();
            if (areaCombo != null) areaCombo.SelectionChanged += (_, _) => CaptureDraft();
            if (statusCombo != null) statusCombo.SelectionChanged += (_, _) => CaptureDraft();
            if (overviewBox != null) overviewBox.TextChanged += (_, _) => CaptureDraft();
            outcomeBox.TextChanged += (_, _) => CaptureDraft();
            if (statusNotesBox != null) statusNotesBox.TextChanged += (_, _) => CaptureDraft();

            saveBtn = UiKit.PrimaryButton("💾 Save Details", (_, _) =>
            {
                _isDetailDirty = false;
                DateOnly? nextDue = duePicker?.SelectedDate.HasValue == true
                    ? DateOnly.FromDateTime(duePicker.SelectedDate.Value)
                    : null;
                DateOnly? nextCreated = createdPicker?.SelectedDate.HasValue == true
                    ? DateOnly.FromDateTime(createdPicker.SelectedDate.Value)
                    : null;
                var nextArea = (areaCombo?.SelectedItem as ComboBoxItem)?.Tag as string;
                var nextStatus = statusCombo?.SelectedItem?.ToString();
                _host.Vault.UpdateParaItemDetails(
                    item,
                    newStatus: isProject ? nextStatus : null,
                    newAreaSlug: isProject ? (nextArea ?? "") : null,
                    newDueDate: nextDue,
                    updateDueDate: isProject,
                    newOutcomeOrFocus: outcomeBox.Text,
                    newOverview: isProject ? overviewBox?.Text : null,
                    newStatusNotes: isProject ? statusNotesBox?.Text : null,
                    newCreatedDate: nextCreated,
                    updateCreatedDate: isProject);
            });
            RefreshSaveButtonState();
            saveRow.Children.Add(saveBtn);
            sp.Children.Add(saveRow);

            // Hierarchy drill-down: when viewing an Area, list its active Projects right on the card!
            if (isArea && item.Category == ParaCategory.Areas)
            {
                var childProjects = _host.Vault.CurrentSnapshot.Projects
                    .Where(p => string.Equals(p.AreaSlug, item.Slug, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var projHdr = new TextBlock
                {
                    Text = $"PROJECTS IN THIS AREA ({childProjects.Count})",
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 2, 0, 6)
                };
                projHdr.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                sp.Children.Add(projHdr);

                if (childProjects.Count == 0)
                {
                    var noneTb = new TextBlock { Text = "No projects linked to this area yet.", FontSize = 12, Margin = new Thickness(0, 0, 0, 12) };
                    noneTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                    sp.Children.Add(noneTb);
                }
                else
                {
                    var projWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
                    foreach (var cp in childProjects)
                    {
                        var targetProj = cp;
                        projWrap.Children.Add(UiKit.SecondaryButton(
                            $"📁 {cp.Title} ({cp.CompletedTaskCount}/{cp.Tasks.Count})",
                            (_, _) =>
                            {
                                _host.NavigateTo("para.projects", targetProj.FilePath);
                            },
                            new Thickness(0, 0, 6, 6)));
                    }
                    sp.Children.Add(projWrap);
                }
            }
        }
        else if (isResource)
        {
            if (item.Category == ParaCategory.Resources)
            {
                var topicRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                var topicCombo = new ComboBox { IsEditable = true, Padding = new Thickness(6, 4, 6, 4) };
                topicCombo.Items.Add("");
                foreach (var tp in _host.Vault.CurrentSnapshot.Resources
                    .Where(r => !string.IsNullOrWhiteSpace(r.TopicPath))
                    .Select(r => r.TopicPath!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(t => t))
                {
                    topicCombo.Items.Add(tp);
                }
                topicCombo.Text = item.TopicPath ?? string.Empty;

                var moveTopicBtn = UiKit.SecondaryButton("📁 Move", (_, _) =>
                {
                    if (!ConfirmDiscardPendingChanges()) return;
                    var moved = _host.Vault.MoveResourceToTopic(item, topicCombo.Text);
                    if (moved != null) _selected = moved;
                }, new Thickness(8, 0, 0, 0));
                moveTopicBtn.ToolTip = "Move this Resource into a topic subfolder (leave blank for root)";
                DockPanel.SetDock(moveTopicBtn, Dock.Right);
                topicRow.Children.Add(moveTopicBtn);
                topicRow.Children.Add(topicCombo);

                var topicField = UiKit.LabeledField("Topic / Subfolder (e.g. Cloud/Azure — blank for root)", topicRow);
                topicField.Margin = new Thickness(0, 0, 0, 10);
                sp.Children.Add(topicField);
            }

            var useResDraft = _isDetailDirty && string.Equals(_draftItemPath, item.FilePath, StringComparison.OrdinalIgnoreCase);
            var bodyContent = File.Exists(item.FilePath)
                ? MarkdownParser.ParseFrontmatter(File.ReadAllText(item.FilePath)).Body
                : string.Empty;

            var notesBox = UiKit.StyledTextBox("Write your reference notes here...", 240);
            notesBox.Text = useResDraft ? (_draftResourceBody ?? string.Empty) : bodyContent;
            notesBox.AcceptsReturn = true;
            notesBox.TextWrapping = TextWrapping.Wrap;
            notesBox.MinHeight = 240;
            notesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            notesBox.VerticalContentAlignment = VerticalAlignment.Top;

            var (notesField, _) = MarkdownRenderer.CreateToggleableField(
                "Resource Notes",
                notesBox,
                _host,
                item.FolderPath,
                startInPreview: !useResDraft && !string.IsNullOrWhiteSpace(notesBox.Text),
                previewMaxHeight: 420);
            notesField.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(notesField);

            Button? saveResBtn = null;
            void RefreshResSaveState()
            {
                if (saveResBtn == null) return;
                var changed = !string.Equals(notesBox.Text.Trim(), bodyContent.Trim(), StringComparison.Ordinal);
                saveResBtn.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
            }

            notesBox.TextChanged += (_, _) =>
            {
                _draftItemPath = item.FilePath;
                _draftResourceBody = notesBox.Text;
                _isDetailDirty = !string.Equals(notesBox.Text.Trim(), bodyContent.Trim(), StringComparison.Ordinal);
                RefreshResSaveState();
            };

            saveResBtn = UiKit.PrimaryButton("💾 Save Notes", (_, _) =>
            {
                _isDetailDirty = false;
                _host.Vault.UpdateParaItemDetails(item, newResourceBody: notesBox.Text);
            }, new Thickness(0, 0, 0, 14));
            RefreshResSaveState();
            sp.Children.Add(saveResBtn);
        }

        // Inline Add Next Action for Projects/Areas
        if (item.Category is ParaCategory.Projects or ParaCategory.Areas)
        {
            var addRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var newTaskBox = UiKit.StyledTextBox("Add next action (e.g. Email Alex @computer due:2026-12-20)...", 180);
            var addTaskBtn = UiKit.PrimaryButton("＋ Task", (_, _) =>
            {
                var txt = newTaskBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(txt)) return;
                var parsed = MarkdownParser.ParseTasks(item.FilePath, $"- [ ] {txt}", GtdListKind.ProjectTask).FirstOrDefault()
                    ?? new GtdTask { Title = txt };
                var section = item.Category == ParaCategory.Areas ? "Recurring Rituals" : "Next Actions";
                _host.Vault.AddTaskToFile(item.FilePath, section, parsed);
                newTaskBox.Clear();
            }, new Thickness(8, 0, 0, 0));
            newTaskBox.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) addTaskBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            DockPanel.SetDock(addTaskBtn, Dock.Right);
            addRow.Children.Add(addTaskBtn);
            addRow.Children.Add(newTaskBox);
            sp.Children.Add(addRow);

            var tasksHdr = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
            var taskSortBar = UiKit.SortBar(
                new[]
                {
                    ("default", "Open → Due"),
                    ("created", "Create Date"),
                    ("due", "Due Date"),
                    ("title", "Title"),
                    ("pct", "% Complete")
                },
                _taskSortBy,
                _taskSortAsc,
                (by, asc) => { _taskSortBy = by; _taskSortAsc = asc; RenderDetail(); });
            DockPanel.SetDock(taskSortBar, Dock.Right);
            tasksHdr.Children.Add(taskSortBar);

            var tasksTitle = new TextBlock
            {
                Text = $"TASKS ({item.OpenTaskCount} open · {item.CompletedTaskCount} done)",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            tasksTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            tasksHdr.Children.Add(tasksTitle);
            sp.Children.Add(tasksHdr);

            foreach (var t in ApplyParaTaskSort(item.Tasks, _taskSortBy, _taskSortAsc))
                sp.Children.Add(UiKit.TaskRow(t, _host, showProjectBadge: false));
        }

        // Linked Mind Maps (opened via plugin FileHandler!)
        if (item.MindMapPaths.Count > 0)
        {
            var mmTitle = new TextBlock { Text = "MIND MAPS", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 6) };
            mmTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(mmTitle);

            var mmWrap = new WrapPanel();
            foreach (var mm in item.MindMapPaths)
            {
                var mapPath = mm;
                var mapName = Path.GetFileName(mm);
                var pillGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 6) };
                pillGroup.Children.Add(UiKit.SecondaryButton("🧠 " + mapName, (_, _) => _host.OpenFile(mapPath)));
                var delMapBtn = UiKit.SecondaryButton("✕", (_, _) =>
                {
                    if (ThemedDialog.Confirm(
                        Window.GetWindow(this),
                        "Delete Mind Map",
                        $"Delete mind map \"{mapName}\" from {item.Title}?",
                        confirmLabel: "Delete",
                        isDanger: true))
                    {
                        _host.Vault.DeleteFileWithUndo(mapPath, mapName);
                    }
                }, new Thickness(2, 0, 0, 0));
                delMapBtn.Padding = new Thickness(7, 5, 7, 5);
                delMapBtn.ToolTip = $"Delete {mapName}";
                pillGroup.Children.Add(delMapBtn);
                mmWrap.Children.Add(pillGroup);
            }
            sp.Children.Add(mmWrap);
        }

        var noteLinks = File.Exists(item.FilePath)
            ? MarkdownParser.ExtractLinks(MarkdownParser.ExtractSectionText(File.ReadAllText(item.FilePath), "Notes & Links"))
            : new List<LinkRef>();

        var linkedLocalPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var nl in noteLinks)
        {
            if (!nl.Target.Contains("://", StringComparison.Ordinal))
            {
                try
                {
                    var full = Path.IsPathRooted(nl.Target)
                        ? Path.GetFullPath(nl.Target)
                        : Path.GetFullPath(Path.Combine(item.FolderPath, nl.Target));
                    linkedLocalPaths.Add(full);
                }
                catch { /* ignore invalid paths */ }
            }
        }

        // Dedicated NOTES section (for Projects & Areas)
        if (item.Category is ParaCategory.Projects or ParaCategory.Areas)
        {
            var notesHeader = new DockPanel { Margin = new Thickness(0, 12, 0, 6) };
            var addNoteBtn = UiKit.SecondaryButton("＋ Note", (_, _) => ShowMarkdownNoteDialog(item));
            addNoteBtn.Padding = new Thickness(9, 3, 9, 3);
            addNoteBtn.FontSize = 11.5;
            addNoteBtn.ToolTip = "Add a titled Markdown note stored with this item";
            DockPanel.SetDock(addNoteBtn, Dock.Right);
            notesHeader.Children.Add(addNoteBtn);

            var notesTitle = new TextBlock
            {
                Text = "NOTES",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            notesTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            notesHeader.Children.Add(notesTitle);
            sp.Children.Add(notesHeader);

            var notesWrap = new WrapPanel();
            foreach (var att in item.AttachmentPaths)
            {
                if (linkedLocalPaths.Contains(Path.GetFullPath(att))) continue;
                var attPath = att;
                if (attPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                    notesWrap.Children.Add(UiKit.SecondaryButton("📝 " + Path.GetFileNameWithoutExtension(attPath), (_, _) => ShowMarkdownNoteDialog(item, attPath, Path.GetFileNameWithoutExtension(attPath)), new Thickness(0, 0, 6, 6)));
            }
            foreach (var nl in noteLinks)
            {
                if (!nl.Target.Contains("://", StringComparison.Ordinal) && nl.Target.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                {
                    var fullNotePath = Path.IsPathRooted(nl.Target)
                        ? Path.GetFullPath(nl.Target)
                        : Path.GetFullPath(Path.Combine(item.FolderPath, nl.Target));
                    if (File.Exists(fullNotePath))
                    {
                        var label = nl.Label;
                        var linkTarget = nl.Target;
                        notesWrap.Children.Add(UiKit.SecondaryButton("📝 " + label, (_, _) => ShowMarkdownNoteDialog(item, fullNotePath, label, linkTarget), new Thickness(0, 0, 6, 6)));
                    }
                }
            }
            if (notesWrap.Children.Count > 0)
                sp.Children.Add(notesWrap);
        }

        // Email / Link / File Attachments
        var linkTitle = new TextBlock { Text = "EMAILS, LINKS & ATTACHMENTS (drag & drop .msg / .eml / files here)", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 6) };
        linkTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(linkTitle);

        var linkRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        linkRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        linkRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
        linkRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var lblBox = UiKit.StyledTextBox("Label (e.g. Budget Email)", 100);
        Grid.SetColumn(lblBox, 0);
        linkRow.Children.Add(lblBox);

        var urlBox = UiKit.StyledTextBox("outlook:// or https://...", 140);
        urlBox.Margin = new Thickness(6, 0, 6, 0);
        Grid.SetColumn(urlBox, 1);
        linkRow.Children.Add(urlBox);

        var addLinkBtn = UiKit.SecondaryButton("＋ Link", (_, _) =>
        {
            var (label, target) = MarkdownParser.NormalizeLinkInput(urlBox.Text, lblBox.Text);
            if (string.IsNullOrWhiteSpace(target)) return;
            _host.Vault.AppendNoteLink(item.FilePath, new LinkRef { Label = label, Target = target, Kind = MarkdownParser.ClassifyLink(target) });
            lblBox.Clear();
            urlBox.Clear();
            _host.ShowToast("Added link to note");
        });
        Grid.SetColumn(addLinkBtn, 2);
        linkRow.Children.Add(addLinkBtn);
        sp.Children.Add(linkRow);

        var attachWrap = new WrapPanel();
        foreach (var att in item.AttachmentPaths)
        {
            if (linkedLocalPaths.Contains(Path.GetFullPath(att))) continue;
            var attPath = att;
            if (item.Category is ParaCategory.Projects or ParaCategory.Areas && attPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                continue;
            attachWrap.Children.Add(UiKit.SecondaryButton("📎 " + Path.GetFileName(attPath), (_, _) => _host.OpenLink(attPath), new Thickness(0, 0, 6, 6)));
        }

        foreach (var nl in noteLinks)
        {
            if (item.Category is ParaCategory.Projects or ParaCategory.Areas &&
                !nl.Target.Contains("://", StringComparison.Ordinal) &&
                nl.Target.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                var fullNotePath = Path.IsPathRooted(nl.Target)
                    ? Path.GetFullPath(nl.Target)
                    : Path.GetFullPath(Path.Combine(item.FolderPath, nl.Target));
                if (File.Exists(fullNotePath)) continue;
            }
            var icon = nl.Kind == LinkKind.Email ? "📧 " : nl.Kind == LinkKind.Note ? "📝 " : "🔗 ";
            var target = nl.Target;
            attachWrap.Children.Add(UiKit.SecondaryButton(icon + nl.Label, (_, _) => _host.OpenLink(target, item.FolderPath), new Thickness(0, 0, 6, 6)));
        }
        sp.Children.Add(attachWrap);

        _detailHost.Child = sp;
    }

    private void ShowMarkdownNoteDialog(ParaItem parentItem, string? existingNotePath = null, string? initialTitle = null, string? noteLinkTarget = null)
    {
        Window? dlg = null;
        var sp = new Grid();
        sp.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sp.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        sp.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var isNew = string.IsNullOrWhiteSpace(existingNotePath);
        var originalTitle = isNew ? string.Empty : (initialTitle ?? Path.GetFileNameWithoutExtension(existingNotePath!));

        var titleBox = UiKit.StyledTextBox("e.g. Architecture Notes, PG Escalation Path, Meeting Summary...", 240);
        if (!isNew)
            titleBox.Text = originalTitle;
        var fTitle = UiKit.LabeledField("Note Title", titleBox);
        fTitle.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(fTitle, 0);
        sp.Children.Add(fTitle);

        var bodyBox = UiKit.StyledTextBox("Write or paste Markdown content here...", 240);
        bodyBox.AcceptsReturn = true;
        bodyBox.TextWrapping = TextWrapping.Wrap;
        bodyBox.MinHeight = 140;
        bodyBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        bodyBox.VerticalContentAlignment = VerticalAlignment.Top;
        var originalNoteBody = (!isNew && File.Exists(existingNotePath)) ? File.ReadAllText(existingNotePath) : string.Empty;
        if (!isNew)
            bodyBox.Text = originalNoteBody;

        var (fBody, _) = MarkdownRenderer.CreateToggleableField(
            "Markdown Content",
            bodyBox,
            _host,
            parentItem.FolderPath,
            startInPreview: !isNew,
            stretchVertical: true);
        fBody.Margin = new Thickness(0, 0, 0, 14);
        Grid.SetRow(fBody, 1);
        sp.Children.Add(fBody);

        var row = new DockPanel();
        if (!isNew && File.Exists(existingNotePath))
        {
            var leftBtns = new StackPanel { Orientation = Orientation.Horizontal };
            leftBtns.Children.Add(UiKit.SecondaryButton("VS Code", (_, _) => _host.OpenInVsCode(existingNotePath!), new Thickness(0, 0, 6, 0)));
            var delBtn = UiKit.SecondaryButton("🗑 Delete", (_, _) =>
            {
                var noteName = titleBox.Text;
                if (ThemedDialog.Confirm(dlg, "Delete Markdown Note", $"Delete \"{noteName}\"?", confirmLabel: "Delete", isDanger: true))
                {
                    _host.Vault.DeleteFileWithUndo(existingNotePath!, noteName);
                    dlg?.Close();
                }
            });
            delBtn.Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#DC2626"));
            leftBtns.Children.Add(delBtn);
            DockPanel.SetDock(leftBtns, Dock.Left);
            row.Children.Add(leftBtns);
        }

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        rightBtns.Children.Add(UiKit.SecondaryButton(isNew ? "Cancel" : "Close", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        var saveNoteBtn = UiKit.PrimaryButton(isNew ? "💾 Add Note" : "💾 Save Note", (_, _) =>
        {
            if (isNew)
            {
                var title = titleBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(title)) return;

                var attachDir = Path.Combine(parentItem.FolderPath, "_attachments");
                Directory.CreateDirectory(attachDir);

                var slug = MarkdownParser.Slugify(title);
                if (string.IsNullOrWhiteSpace(slug)) slug = "note";
                var notePath = Path.Combine(attachDir, $"{slug}.md");
                if (File.Exists(notePath))
                    notePath = Path.Combine(attachDir, $"{slug}-{DateTime.Now:yyyyMMddHHmmss}.md");

                var content = string.IsNullOrWhiteSpace(bodyBox.Text)
                    ? $"# {title}\n"
                    : $"# {title}\n\n{bodyBox.Text.TrimEnd()}\n";

                _host.Vault.SaveMarkdownFile(notePath, content);
                var rel = "./_attachments/" + Path.GetFileName(notePath);
                _host.Vault.AppendNoteLink(parentItem.FilePath, new LinkRef
                {
                    Label = title,
                    Target = rel,
                    Kind = LinkKind.Note
                });
                _host.ShowToast($"Added note: {title}");
            }
            else if (existingNotePath != null)
            {
                var newTitle = titleBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(newTitle)) newTitle = originalTitle;

                _host.Vault.SaveMarkdownFile(existingNotePath, bodyBox.Text);
                if (!string.Equals(newTitle, originalTitle, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrWhiteSpace(noteLinkTarget))
                        _host.Vault.RenameNoteLink(parentItem.FilePath, noteLinkTarget, newTitle);
                    else
                        _host.Vault.RenameNoteFile(existingNotePath, newTitle);
                }
                _host.ShowToast($"Saved note: {newTitle}");
            }
            dlg?.Close();
        });
        if (!isNew)
        {
            saveNoteBtn.Visibility = Visibility.Collapsed;
            void UpdateSaveVisibility() =>
                saveNoteBtn.Visibility = string.Equals(bodyBox.Text, originalNoteBody, StringComparison.Ordinal) &&
                                          string.Equals(titleBox.Text.Trim(), originalTitle, StringComparison.Ordinal)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            bodyBox.TextChanged += (_, _) => UpdateSaveVisibility();
            titleBox.TextChanged += (_, _) => UpdateSaveVisibility();
        }
        rightBtns.Children.Add(saveNoteBtn);
        row.Children.Add(rightBtns);
        Grid.SetRow(row, 2);
        sp.Children.Add(row);

        var savedW = _host.Vault.Settings.NoteDialogWidth is >= 420 ? _host.Vault.Settings.NoteDialogWidth.Value : 640;
        var savedH = _host.Vault.Settings.NoteDialogHeight is >= 360 ? _host.Vault.Settings.NoteDialogHeight.Value : 540;

        dlg = ThemedDialog.CreateModal(
            Window.GetWindow(this),
            isNew ? $"New Markdown Note — {parentItem.Title}" : $"Note — {titleBox.Text}",
            sp,
            width: savedW,
            height: savedH,
            resizable: true);
        dlg.Closing += (_, _) =>
        {
            if (dlg.ActualWidth >= 420 && dlg.ActualHeight >= 360)
                _host.Vault.SaveNoteDialogSize(dlg.ActualWidth, dlg.ActualHeight);
        };
        dlg.Loaded += (_, _) => (isNew ? titleBox : bodyBox).Focus();
        dlg.ShowDialog();
    }

    private static IEnumerable<ParaItem> ApplyParaSort(IEnumerable<ParaItem> source, string sortBy, bool asc) => sortBy switch
    {
        "created" => asc
            ? source.OrderBy(i => i.CreatedDate ?? DateOnly.MaxValue).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(i => i.CreatedDate ?? DateOnly.MinValue).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
        "due" => asc
            ? source.OrderBy(i => i.DueDate ?? DateOnly.MaxValue).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(i => i.DueDate ?? DateOnly.MinValue).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
        "modified" => asc
            ? source.OrderBy(i => i.LastModified).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(i => i.LastModified).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
        "tasks" => asc
            ? source.OrderBy(i => i.OpenTaskCount).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(i => i.OpenTaskCount).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
        _ => asc
            ? source.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(i => i.Title, StringComparer.OrdinalIgnoreCase)
    };

    private static IEnumerable<GtdTask> ApplyParaTaskSort(IEnumerable<GtdTask> source, string sortBy, bool asc) => sortBy switch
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
        "pct" => asc
            ? source.OrderBy(t => t.PercentComplete ?? -1).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            : source.OrderByDescending(t => t.PercentComplete ?? -1).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
        _ => asc
            ? source.OrderBy(t => t.IsCompleted).ThenBy(t => t.DueDate ?? DateOnly.MaxValue)
            : source.OrderByDescending(t => t.IsCompleted).ThenByDescending(t => t.DueDate ?? DateOnly.MinValue)
    };

    private string BuildDeleteImpactSummary(ParaItem item)
    {
        var lines = new List<string>
        {
            $"Permanently delete \"{item.Title}\"?"
        };

        var details = new List<string>();
        if (item.OpenTaskCount > 0 || item.CompletedTaskCount > 0)
            details.Add($"• {item.OpenTaskCount} open task(s) and {item.CompletedTaskCount} completed task(s)");
        if (item.MindMapPaths.Count > 0)
            details.Add($"• {item.MindMapPaths.Count} mind map(s)");
        if (item.AttachmentPaths.Count > 0)
            details.Add($"• {item.AttachmentPaths.Count} attached file(s)");

        if (details.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("This will permanently remove:");
            lines.AddRange(details);
        }

        if (item.Category == ParaCategory.Areas)
        {
            var linkedProjects = _host.Vault.CurrentSnapshot.Projects
                .Where(p => string.Equals(p.AreaSlug, item.Slug, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (linkedProjects.Count > 0)
            {
                var names = string.Join(", ", linkedProjects.Take(4).Select(p => $"\"{p.Title}\""));
                if (linkedProjects.Count > 4) names += $", +{linkedProjects.Count - 4} more";
                lines.Add(string.Empty);
                lines.Add($"⚠ {linkedProjects.Count} active project(s) are linked to this Area ({names}). Those projects will NOT be deleted, but will become unlinked.");
            }
        }

        lines.Add(string.Empty);
        lines.Add("Tip: You can press Ctrl+Z right after to undo.");
        return string.Join("\n", lines);
    }
}
