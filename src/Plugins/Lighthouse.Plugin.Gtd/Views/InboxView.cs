using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Gtd.Views;

public sealed class InboxView : UserControl
{
    private readonly IPluginHost _host;
    private readonly TextBox _captureBox;
    private readonly TextBox _linkBox;
    private readonly StackPanel _listPanel;
    private readonly Border _clarifyHost;
    private InboxItem? _selectedItem;
    private string _sortBy = "default";
    private bool _sortAsc = true;
    private string? _highlightKey;

    public InboxView(IPluginHost host, string? highlightKey = null)
    {
        _host = host;
        _highlightKey = highlightKey;

        var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var openMdBtn = UiKit.SecondaryButton("Open inbox.md in VS Code", (_, _) =>
            _host.OpenInVsCode(_host.Vault.GetInboxFilePath(_host.Vault.ActiveVault.RootPath)));
        var header = UiKit.PageHeader(
            "Inbox — Capture & Clarify",
            "Get every open loop out of your head, then clarify each item into GTD & PARA.",
            openMdBtn);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // Capture bar
        var capGrid = new Grid();
        capGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        capGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        capGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _captureBox = UiKit.StyledTextBox("Capture a task, idea, or reminder (Press Enter)...", 240);
        _captureBox.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) SubmitCapture();
        };
        Grid.SetColumn(_captureBox, 0);
        capGrid.Children.Add(_captureBox);

        _linkBox = UiKit.StyledTextBox("Optional email/URL link (outlook:// or https://)...", 160);
        _linkBox.Margin = new Thickness(8, 0, 8, 0);
        Grid.SetColumn(_linkBox, 1);
        capGrid.Children.Add(_linkBox);

        var capBtn = UiKit.PrimaryButton("＋ Capture", (_, _) => SubmitCapture());
        Grid.SetColumn(capBtn, 2);
        capGrid.Children.Add(capBtn);

        var capCard = UiKit.Card(capGrid, new Thickness(12), new Thickness(0, 0, 0, 16));
        Grid.SetRow(capCard, 1);
        root.Children.Add(capCard);

        // Main split: left inbox items, right Clarify Wizard
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _listPanel = new StackPanel();
        var listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _listPanel
        };
        Grid.SetColumn(listScroll, 0);
        split.Children.Add(listScroll);

        _clarifyHost = UiKit.Card(new TextBlock { Text = "Select an inbox item to clarify." }, new Thickness(18), new Thickness(0));
        _clarifyHost.VerticalAlignment = VerticalAlignment.Top;
        var clarifyScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _clarifyHost
        };
        Grid.SetColumn(clarifyScroll, 2);
        split.Children.Add(clarifyScroll);

        Grid.SetRow(split, 2);
        root.Children.Add(split);

        Content = root;

        _host.Events.VaultChanged += OnVaultChanged;
        Unloaded += (_, _) => _host.Events.VaultChanged -= OnVaultChanged;
        Render(_host.Vault.CurrentSnapshot);
    }

    private void OnVaultChanged(VaultSnapshot snap) => Dispatcher.BeginInvoke(() => Render(snap));

    private void SubmitCapture()
    {
        var text = _captureBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;

        List<LinkRef>? links = null;
        var linkTarget = _linkBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(linkTarget))
        {
            links = new List<LinkRef>
            {
                new()
                {
                    Label = MarkdownParser.ClassifyLink(linkTarget) == LinkKind.Email ? "Email" : "Link",
                    Target = linkTarget,
                    Kind = MarkdownParser.ClassifyLink(linkTarget)
                }
            };
        }

        _host.Vault.QuickCapture(text, links);
        _captureBox.Clear();
        _linkBox.Clear();
        _captureBox.Focus();
    }

    private void Render(VaultSnapshot snap)
    {
        _listPanel.Children.Clear();
        if (snap.InboxItems.Count == 0)
        {
            _selectedItem = null;
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40, 0, 40) };
            empty.Children.Add(new TextBlock { Text = "✨ Inbox Zero!", FontSize = 20, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            var sub = new TextBlock { Text = "Mind like water. Everything is clarified and in your trusted system.", Margin = new Thickness(0, 6, 0, 0) };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            empty.Children.Add(sub);
            _listPanel.Children.Add(UiKit.Card(empty, new Thickness(24)));
            RenderClarifyPanel(snap);
            return;
        }

        if (!string.IsNullOrEmpty(_highlightKey))
        {
            var matched = snap.InboxItems.FirstOrDefault(i =>
                $"{i.FilePath}:{i.LineIndex}".Equals(_highlightKey, StringComparison.OrdinalIgnoreCase) ||
                i.Text.Equals(_highlightKey, StringComparison.OrdinalIgnoreCase));
            if (matched != null) _selectedItem = matched;
            _highlightKey = null;
        }

        if (_selectedItem == null || !snap.InboxItems.Any(i => i.LineIndex == _selectedItem.LineIndex && i.Text == _selectedItem.Text))
            _selectedItem = snap.InboxItems[0];

        var sortBar = UiKit.SortBar(
            new[]
            {
                ("default", "Capture Order"),
                ("captured", "Create / Capture Date"),
                ("due", "Due Date"),
                ("title", "Title")
            },
            _sortBy,
            _sortAsc,
            (by, asc) => { _sortBy = by; _sortAsc = asc; Render(snap); });
        sortBar.Margin = new Thickness(0, 0, 0, 8);
        _listPanel.Children.Add(sortBar);

        IEnumerable<InboxItem> ordered = _sortBy switch
        {
            "captured" => _sortAsc
                ? snap.InboxItems.OrderBy(i => i.CapturedDate ?? DateOnly.MaxValue).ThenBy(i => i.Text, StringComparer.OrdinalIgnoreCase)
                : snap.InboxItems.OrderByDescending(i => i.CapturedDate ?? DateOnly.MinValue).ThenBy(i => i.Text, StringComparer.OrdinalIgnoreCase),
            "due" => _sortAsc
                ? snap.InboxItems.OrderBy(i => i.DueDate ?? DateOnly.MaxValue).ThenBy(i => i.Text, StringComparer.OrdinalIgnoreCase)
                : snap.InboxItems.OrderByDescending(i => i.DueDate ?? DateOnly.MinValue).ThenBy(i => i.Text, StringComparer.OrdinalIgnoreCase),
            "title" => _sortAsc
                ? snap.InboxItems.OrderBy(i => i.Text, StringComparer.OrdinalIgnoreCase)
                : snap.InboxItems.OrderByDescending(i => i.Text, StringComparer.OrdinalIgnoreCase),
            _ => _sortAsc ? snap.InboxItems : snap.InboxItems.AsEnumerable().Reverse()
        };

        foreach (var item in ordered)
        {
            var isSelected = _selectedItem != null && item.LineIndex == _selectedItem.LineIndex;
            var row = new DockPanel();

            var clarifyBtn = UiKit.SecondaryButton(isSelected ? "Clarifying →" : "Clarify", (_, _) =>
            {
                _selectedItem = item;
                Render(snap);
            });
            DockPanel.SetDock(clarifyBtn, Dock.Right);
            row.Children.Add(clarifyBtn);

            var info = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            var tb = new TextBlock { Text = item.Text, FontSize = 13.5, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            info.Children.Add(tb);

            if (!string.IsNullOrWhiteSpace(item.Details))
            {
                var dTb = new TextBlock { Text = item.Details, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) };
                dTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                info.Children.Add(dTb);
            }

            var meta = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (!string.IsNullOrWhiteSpace(item.Context))
                meta.Children.Add(UiKit.Pill(item.Context, "#DCFCE7", "#166534"));
            if (item.DueDate.HasValue)
                meta.Children.Add(UiKit.Pill("📅 " + item.DueDate.Value.ToString("yyyy-MM-dd"), "#FEF3C7", "#92400E"));
            if (!string.IsNullOrWhiteSpace(item.TimeEstimate))
                meta.Children.Add(UiKit.Pill("⏱ " + item.TimeEstimate, "#F1F5F9", "#475569"));
            if (!string.IsNullOrWhiteSpace(item.Energy))
                meta.Children.Add(UiKit.Pill("⚡ " + item.Energy, "#F1F5F9", "#475569"));
            if (item.CapturedDate.HasValue)
                meta.Children.Add(UiKit.Pill("Captured " + item.CapturedDate.Value.ToString("yyyy-MM-dd"), "#F1F5F9", "#475569"));
            foreach (var link in item.Links)
                meta.Children.Add(UiKit.Pill((link.Kind == LinkKind.Email ? "📧 " : "🔗 ") + link.Label, "#DBEAFE", "#1D4ED8"));
            if (meta.Children.Count > 0) info.Children.Add(meta);

            row.Children.Add(info);
            var card = UiKit.Card(row, new Thickness(12, 10, 12, 10), new Thickness(0, 0, 0, 8));
            if (isSelected)
            {
                card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                card.Loaded += (_, _) => card.BringIntoView();
            }
            _listPanel.Children.Add(card);
        }

        RenderClarifyPanel(snap);
    }

    private void RenderClarifyPanel(VaultSnapshot snap)
    {
        if (_selectedItem == null)
        {
            var done = new TextBlock { Text = "Nothing to clarify right now. Capture something above or press Ctrl+N anytime." };
            done.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            done.TextWrapping = TextWrapping.Wrap;
            _clarifyHost.Child = done;
            return;
        }

        var item = _selectedItem;
        var sp = new StackPanel();

        var heading = new TextBlock { Text = "GTD Clarify Wizard", FontSize = 16, FontWeight = FontWeights.Bold };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        sp.Children.Add(heading);

        var step1Hint = new TextBlock
        {
            Text = "Step 1: Refine title, notes, and metadata — click Save Draft to keep in Inbox, or pick a destination below to move it.",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 10)
        };
        step1Hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(step1Hint);

        var paraEnabled = _host.IsPluginEnabled("lighthouse.plugin.para");

        var titleBox = UiKit.StyledTextBox("Concrete next action or project title...", 220);
        titleBox.Text = item.Text;
        var titleField = UiKit.LabeledField("Action / Outcome Title", titleBox);
        titleField.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(titleField);

        var detailsBox = UiKit.StyledTextBox("Add extra context, background notes, acceptance criteria, or paste email details...", 220);
        detailsBox.AcceptsReturn = true;
        detailsBox.TextWrapping = TextWrapping.Wrap;
        detailsBox.MinHeight = 68;
        detailsBox.MaxHeight = 130;
        detailsBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        detailsBox.VerticalContentAlignment = VerticalAlignment.Top;
        detailsBox.Text = item.Details ?? string.Empty;
        var detailsField = UiKit.LabeledField("Details / Context Notes", detailsBox);
        detailsField.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(detailsField);

        // Metadata pickers
        var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (paraEnabled)
        {
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var ctxCombo = new ComboBox { IsEditable = true, Padding = new Thickness(6, 5, 6, 5) };
        ctxCombo.Items.Add("");
        var knownContexts = snap.GetAllKnownContexts();
        foreach (var c in knownContexts) ctxCombo.Items.Add(c);
        ctxCombo.Text = !string.IsNullOrWhiteSpace(item.Context) ? item.Context : string.Empty;
        var ctxField = UiKit.LabeledField("@Context (where/tool)", ctxCombo);
        Grid.SetColumn(ctxField, 0);
        metaGrid.Children.Add(ctxField);

        var projCombo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
        projCombo.Items.Add(new ComboBoxItem { Content = "(Standalone List)", Tag = null });
        if (paraEnabled)
        {
            foreach (var a in snap.Areas)
                projCombo.Items.Add(new ComboBoxItem { Content = $"🌱 Area: {a.Title}", Tag = (a.FilePath, "Next Actions") });
            foreach (var p in snap.Projects.Where(p => p.Status == "active"))
                projCombo.Items.Add(new ComboBoxItem { Content = $"📁 Project: {p.Title}", Tag = (p.FilePath, "Next Actions") });
            projCombo.SelectedIndex = 0;
            var projField = UiKit.LabeledField("Assign to PARA Area or Project", projCombo);
            Grid.SetColumn(projField, 2);
            metaGrid.Children.Add(projField);
        }
        else
        {
            projCombo.SelectedIndex = 0;
        }
        sp.Children.Add(metaGrid);

        var extraGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dueDock = new DockPanel();
        var duePicker = new DatePicker
        {
            SelectedDate = item.DueDate?.ToDateTime(TimeOnly.MinValue),
            Padding = new Thickness(4, 3, 4, 3),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var clearDueBtn = UiKit.SecondaryButton("✕", (_, _) => duePicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
        clearDueBtn.Padding = new Thickness(6, 3, 6, 3);
        clearDueBtn.ToolTip = "Clear due date";
        DockPanel.SetDock(clearDueBtn, Dock.Right);
        dueDock.Children.Add(clearDueBtn);
        dueDock.Children.Add(duePicker);
        var dueField = UiKit.LabeledField("Due Date", dueDock);
        Grid.SetColumn(dueField, 0);
        extraGrid.Children.Add(dueField);

        var timeCombo = new ComboBox { IsEditable = true, Padding = new Thickness(6, 5, 6, 5) };
        foreach (var t in new[] { "", "5m", "15m", "30m", "60m" }) timeCombo.Items.Add(t);
        timeCombo.Text = item.TimeEstimate ?? string.Empty;
        var timeField = UiKit.LabeledField("Time Estimate", timeCombo);
        Grid.SetColumn(timeField, 2);
        extraGrid.Children.Add(timeField);

        var energyCombo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
        foreach (var e in new[] { "", "low", "med", "high" }) energyCombo.Items.Add(e);
        energyCombo.SelectedItem = item.Energy ?? "";
        var energyField = UiKit.LabeledField("Energy", energyCombo);
        Grid.SetColumn(energyField, 4);
        extraGrid.Children.Add(energyField);
        sp.Children.Add(extraGrid);

        var waitingBox = UiKit.StyledTextBox("Person's name (only if delegating)...", 160);
        waitingBox.Text = item.WaitingFor ?? string.Empty;
        var waitField = UiKit.LabeledField("Waiting On (Delegate)", waitingBox);
        waitField.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(waitField);

        // Explicit Save Draft button — only shown when edits differ from the saved Inbox item
        var saveDraftRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 12),
            Visibility = Visibility.Collapsed
        };

        void RefreshInboxSaveState()
        {
            var curDue = duePicker.SelectedDate.HasValue ? DateOnly.FromDateTime(duePicker.SelectedDate.Value) : (DateOnly?)null;
            var changed =
                !string.Equals(titleBox.Text.Trim(), item.Text.Trim(), StringComparison.Ordinal) ||
                !string.Equals(detailsBox.Text.Trim(), (item.Details ?? string.Empty).Trim(), StringComparison.Ordinal) ||
                !string.Equals(ctxCombo.Text.Trim(), (item.Context ?? string.Empty).Trim(), StringComparison.Ordinal) ||
                curDue != item.DueDate ||
                !string.Equals(timeCombo.Text.Trim(), (item.TimeEstimate ?? string.Empty).Trim(), StringComparison.Ordinal) ||
                !string.Equals(energyCombo.SelectedItem?.ToString() ?? string.Empty, item.Energy ?? string.Empty, StringComparison.Ordinal) ||
                !string.Equals(waitingBox.Text.Trim(), (item.WaitingFor ?? string.Empty).Trim(), StringComparison.Ordinal);

            saveDraftRow.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
        }

        titleBox.TextChanged += (_, _) => RefreshInboxSaveState();
        detailsBox.TextChanged += (_, _) => RefreshInboxSaveState();
        ctxCombo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => RefreshInboxSaveState()));
        duePicker.SelectedDateChanged += (_, _) => RefreshInboxSaveState();
        timeCombo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => RefreshInboxSaveState()));
        energyCombo.SelectionChanged += (_, _) => RefreshInboxSaveState();
        waitingBox.TextChanged += (_, _) => RefreshInboxSaveState();

        saveDraftRow.Children.Add(UiKit.SecondaryButton("💾 Save Changes (Keep in Inbox)", (_, _) =>
        {
            item.Text = string.IsNullOrWhiteSpace(titleBox.Text) ? item.Text : titleBox.Text.Trim();
            item.Details = string.IsNullOrWhiteSpace(detailsBox.Text) ? null : detailsBox.Text.Trim();
            item.Context = string.IsNullOrWhiteSpace(ctxCombo.Text) ? null : ctxCombo.Text.Trim();
            item.DueDate = duePicker.SelectedDate.HasValue ? DateOnly.FromDateTime(duePicker.SelectedDate.Value) : null;
            item.TimeEstimate = string.IsNullOrWhiteSpace(timeCombo.Text) ? null : timeCombo.Text.Trim();
            item.Energy = string.IsNullOrWhiteSpace(energyCombo.SelectedItem?.ToString()) ? null : energyCombo.SelectedItem?.ToString();
            item.WaitingFor = string.IsNullOrWhiteSpace(waitingBox.Text) ? null : waitingBox.Text.Trim();
            _host.Vault.UpdateInboxItem(item);
        }));
        sp.Children.Add(saveDraftRow);

        GtdTask BuildTask(bool completed = false)
        {
            DateOnly? due = duePicker.SelectedDate.HasValue ? DateOnly.FromDateTime(duePicker.SelectedDate.Value) : null;
            var energyVal = energyCombo.SelectedItem?.ToString();
            return new GtdTask
            {
                Title = titleBox.Text.Trim(),
                Details = string.IsNullOrWhiteSpace(detailsBox.Text) ? null : detailsBox.Text.Trim(),
                IsCompleted = completed,
                DoneDate = completed ? DateOnly.FromDateTime(DateTime.Today) : null,
                Context = string.IsNullOrWhiteSpace(ctxCombo.Text) ? null : ctxCombo.Text.Trim(),
                DueDate = due,
                TimeEstimate = string.IsNullOrWhiteSpace(timeCombo.Text) ? null : timeCombo.Text.Trim(),
                Energy = string.IsNullOrWhiteSpace(energyVal) ? null : energyVal.Trim(),
                Links = new List<LinkRef>(item.Links)
            };
        }

        // Actionable buttons
        var actLabel = new TextBlock { Text = "STEP 2 — CLARIFY & MOVE (ACTIONABLE)", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 6) };
        actLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(actLabel);

        var row1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        row1.Children.Add(UiKit.PrimaryButton("→ Move to Next Actions", (_, _) =>
        {
            var t = BuildTask();
            if (projCombo.SelectedItem is ComboBoxItem cbi && cbi.Tag is ValueTuple<string, string> target)
                _host.Vault.AddTaskToFile(target.Item1, target.Item2, t);
            else
                _host.Vault.AddTaskToList(GtdListKind.NextAction, t);
            _host.Vault.RemoveInboxItem(item);
            _host.ShowToast("Moved to Next Actions");
        }, new Thickness(0, 0, 6, 6)));

        row1.Children.Add(UiKit.SecondaryButton("⚡ Done (<2 min)", (_, _) =>
        {
            var t = BuildTask(completed: true);
            _host.Vault.AddTaskToList(GtdListKind.NextAction, t);
            _host.Vault.RemoveInboxItem(item);
            _host.ShowToast("Logged as completed (<2 min)!");
        }, new Thickness(0, 0, 6, 6)));

        row1.Children.Add(UiKit.SecondaryButton("⏳ Delegate (Waiting)", (_, _) =>
        {
            var t = BuildTask();
            t.WaitingFor = string.IsNullOrWhiteSpace(waitingBox.Text) ? "Follow-up" : waitingBox.Text.Trim();
            t.RequestedDate = DateOnly.FromDateTime(DateTime.Today);
            _host.Vault.AddTaskToList(GtdListKind.WaitingFor, t);
            _host.Vault.RemoveInboxItem(item);
            _host.ShowToast("Moved to Waiting For");
        }, new Thickness(0, 0, 6, 6)));

        row1.Children.Add(UiKit.SecondaryButton("📅 Calendar", (_, _) =>
        {
            var t = BuildTask();
            t.DueDate ??= DateOnly.FromDateTime(DateTime.Today);
            _host.Vault.AddTaskToList(GtdListKind.Calendar, t);
            _host.Vault.RemoveInboxItem(item);
            _host.ShowToast("Scheduled on Calendar");
        }, new Thickness(0, 0, 6, 6)));

        if (paraEnabled)
        {
            row1.Children.Add(UiKit.SecondaryButton("📁 New PARA Project", (_, _) =>
            {
                _host.Vault.CreateProject(titleBox.Text.Trim(), dueDate: BuildTask().DueDate, outcome: detailsBox.Text.Trim());
                _host.Vault.RemoveInboxItem(item);
            }, new Thickness(0, 0, 6, 6)));
        }
        sp.Children.Add(row1);

        // Non-actionable buttons
        var nonLabel = new TextBlock { Text = "NOT ACTIONABLE RIGHT NOW", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 8, 0, 6) };
        nonLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(nonLabel);

        var row2 = new WrapPanel();
        row2.Children.Add(UiKit.SecondaryButton("💭 Someday / Maybe", (_, _) =>
        {
            var t = BuildTask();
            t.Context = null;
            _host.Vault.AddTaskToList(GtdListKind.SomedayMaybe, t);
            _host.Vault.RemoveInboxItem(item);
            _host.ShowToast("Moved to Someday / Maybe");
        }, new Thickness(0, 0, 6, 6)));

        if (paraEnabled)
        {
            row2.Children.Add(UiKit.SecondaryButton("📚 Save as Resource", (_, _) =>
            {
                var body = $"# {titleBox.Text.Trim()}\n\n" +
                    (string.IsNullOrWhiteSpace(detailsBox.Text) ? "" : detailsBox.Text.Trim() + "\n\n") +
                    string.Join("\n", item.Links.Select(l => $"- [{l.Label}]({l.Target})"));
                _host.Vault.CreateResource(titleBox.Text.Trim(), body);
                _host.Vault.RemoveInboxItem(item);
            }, new Thickness(0, 0, 6, 6)));
        }

        row2.Children.Add(UiKit.SecondaryButton("🗑 Trash", (_, _) =>
        {
            _host.Vault.RemoveInboxItem(item);
            _host.ShowToast("Deleted from Inbox");
        }, new Thickness(0, 0, 6, 6)));
        sp.Children.Add(row2);

        _clarifyHost.Child = sp;
    }
}
