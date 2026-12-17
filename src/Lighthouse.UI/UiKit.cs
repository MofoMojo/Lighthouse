using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Lighthouse.Core.Markdown;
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
            Margin = margin ?? new Thickness(0, 0, 6, 6),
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
        SmartMarkdownPaste.Attach(tb);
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

        if (!string.IsNullOrWhiteSpace(task.Details))
        {
            var baseDir = System.IO.Path.GetDirectoryName(task.FilePath);
            body.Children.Add(BuildRichDetailsTextBlock(task.Details, host, baseDir));
        }

        var meta = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        if (showProjectBadge && !string.IsNullOrWhiteSpace(task.ProjectTitle))
            meta.Children.Add(Pill("📁 " + task.ProjectTitle, "#E0E7FF", "#3730A3"));
        else if (showProjectBadge && !string.IsNullOrWhiteSpace(task.AreaSlug))
        {
            var areaTitle = host.Vault.CurrentSnapshot.Areas
                .FirstOrDefault(a => a.Slug.Equals(task.AreaSlug, StringComparison.OrdinalIgnoreCase))?.Title ?? task.AreaSlug;
            meta.Children.Add(Pill("🌱 " + areaTitle, "#D1FAE5", "#065F46"));
        }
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
        if (task.CreatedDate.HasValue)
            meta.Children.Add(Pill("🗓 Created " + task.CreatedDate.Value.ToString("yyyy-MM-dd"), "#F1F5F9", "#64748B"));
        if (!string.IsNullOrWhiteSpace(task.TimeEstimate))
            meta.Children.Add(Pill("⏱ " + task.TimeEstimate, "#F1F5F9", "#475569"));
        if (!string.IsNullOrWhiteSpace(task.Energy))
            meta.Children.Add(Pill("⚡ " + task.Energy, "#F1F5F9", "#475569"));
        if (!string.IsNullOrWhiteSpace(task.Recurrence))
            meta.Children.Add(Pill("🔁 " + task.Recurrence, "#E0F2FE", "#075985"));
        if (task.PercentComplete.HasValue)
        {
            var p = Math.Clamp(task.PercentComplete.Value, 0, 100);
            var (pBg, pFg) = p >= 100
                ? ("#DCFCE7", "#166534")
                : p >= 50
                    ? ("#E0F2FE", "#0369A1")
                    : p > 0
                        ? ("#EEF2FF", "#4338CA")
                        : ("#F1F5F9", "#475569");
            meta.Children.Add(Pill($"📊 {p}%", pBg, pFg));
        }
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
                Margin = new Thickness(0, 0, 6, 6),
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

        var editBtn = SecondaryButton("✎", (_, _) => ShowEditTaskDialog(task, host, onMutated));
        editBtn.ToolTip = "Edit task (title, details, due date, context, energy...)";
        editBtn.Padding = new Thickness(7, 3, 7, 3);
        editBtn.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(editBtn);

        var delBtn = SecondaryButton("✕", (_, _) =>
        {
            host.Vault.DeleteTask(task);
            onMutated?.Invoke();
        });
        delBtn.ToolTip = "Delete task";
        delBtn.Padding = new Thickness(7, 3, 7, 3);
        delBtn.Margin = new Thickness(4, 0, 0, 0);
        actions.Children.Add(delBtn);

        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        return Card(grid, new Thickness(12, 10, 12, 10), new Thickness(0, 0, 0, 8));
    }

    public static void ShowEditTaskDialog(GtdTask task, IPluginHost host, Action? onMutated = null)
    {
        Window? dlg = null;
        var sp = new StackPanel();

        var titleBox = StyledTextBox("Concrete next action...", 260);
        titleBox.Text = task.Title;
        var fTitle = LabeledField("Task Title", titleBox);
        fTitle.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(fTitle);

        var detailsBox = StyledTextBox("Optional context, notes, or background details...", 260);
        detailsBox.Text = task.Details ?? string.Empty;
        detailsBox.AcceptsReturn = true;
        detailsBox.TextWrapping = TextWrapping.Wrap;
        detailsBox.MinHeight = 64;
        detailsBox.MaxHeight = 130;
        detailsBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        detailsBox.VerticalContentAlignment = VerticalAlignment.Top;
        var fDetails = LabeledField("Details / Context Notes", detailsBox);
        fDetails.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(fDetails);

        // Row 1: Due Date + Defer/Tickler Date + Created Date
        var datesGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        datesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        datesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        datesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        datesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        datesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dueDock = new DockPanel();
        var duePicker = new DatePicker { SelectedDate = task.DueDate?.ToDateTime(TimeOnly.MinValue), VerticalContentAlignment = VerticalAlignment.Center };
        var clearDue = SecondaryButton("✕", (_, _) => duePicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
        clearDue.Padding = new Thickness(6, 3, 6, 3);
        DockPanel.SetDock(clearDue, Dock.Right);
        dueDock.Children.Add(clearDue);
        dueDock.Children.Add(duePicker);
        var fDue = LabeledField("Due Date", dueDock);
        Grid.SetColumn(fDue, 0);
        datesGrid.Children.Add(fDue);

        var deferDock = new DockPanel();
        var deferPicker = new DatePicker { SelectedDate = task.DeferDate?.ToDateTime(TimeOnly.MinValue), VerticalContentAlignment = VerticalAlignment.Center };
        var clearDefer = SecondaryButton("✕", (_, _) => deferPicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
        clearDefer.Padding = new Thickness(6, 3, 6, 3);
        DockPanel.SetDock(clearDefer, Dock.Right);
        deferDock.Children.Add(clearDefer);
        deferDock.Children.Add(deferPicker);
        var fDefer = LabeledField("Defer / Tickler", deferDock);
        Grid.SetColumn(fDefer, 2);
        datesGrid.Children.Add(fDefer);

        var createdDock = new DockPanel();
        var createdPicker = new DatePicker { SelectedDate = task.CreatedDate?.ToDateTime(TimeOnly.MinValue), VerticalContentAlignment = VerticalAlignment.Center };
        var clearCreated = SecondaryButton("✕", (_, _) => createdPicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
        clearCreated.Padding = new Thickness(6, 3, 6, 3);
        DockPanel.SetDock(clearCreated, Dock.Right);
        createdDock.Children.Add(clearCreated);
        createdDock.Children.Add(createdPicker);
        var fCreated = LabeledField("Created Date", createdDock);
        Grid.SetColumn(fCreated, 4);
        datesGrid.Children.Add(fCreated);
        sp.Children.Add(datesGrid);

        // Row 2: @Context + Time + Energy
        var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var ctxCombo = new ComboBox { IsEditable = true, Padding = new Thickness(6, 4, 6, 4) };
        ctxCombo.Items.Add("");
        foreach (var c in host.Vault.CurrentSnapshot.GetAllKnownContexts()) ctxCombo.Items.Add(c);
        ctxCombo.Text = task.Context ?? string.Empty;
        var fCtx = LabeledField("@Context", ctxCombo);
        Grid.SetColumn(fCtx, 0);
        metaGrid.Children.Add(fCtx);

        var timeCombo = new ComboBox { IsEditable = true, Padding = new Thickness(6, 4, 6, 4) };
        foreach (var t in new[] { "", "5m", "15m", "30m", "60m" }) timeCombo.Items.Add(t);
        timeCombo.Text = task.TimeEstimate ?? string.Empty;
        var fTime = LabeledField("Time", timeCombo);
        Grid.SetColumn(fTime, 2);
        metaGrid.Children.Add(fTime);

        var energyCombo = new ComboBox { Padding = new Thickness(6, 4, 6, 4) };
        foreach (var e in new[] { "", "low", "med", "high" }) energyCombo.Items.Add(e);
        energyCombo.SelectedItem = task.Energy ?? "";
        var fEnergy = LabeledField("Energy", energyCombo);
        Grid.SetColumn(fEnergy, 4);
        metaGrid.Children.Add(fEnergy);
        sp.Children.Add(metaGrid);

        // Row 3: Waiting On + Recurrence + % Complete
        var extraGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

        var waitingBox = StyledTextBox("Person's name (if delegated)...", 120);
        waitingBox.Text = task.WaitingFor ?? string.Empty;
        var fWait = LabeledField("Waiting On", waitingBox);
        Grid.SetColumn(fWait, 0);
        extraGrid.Children.Add(fWait);

        var recCombo = new ComboBox { Padding = new Thickness(6, 4, 6, 4) };
        foreach (var r in new[] { "", "daily", "weekly", "biweekly", "monthly", "quarterly", "yearly" }) recCombo.Items.Add(r);
        recCombo.SelectedItem = task.Recurrence ?? "";
        var fRec = LabeledField("Repeats", recCombo);
        Grid.SetColumn(fRec, 2);
        extraGrid.Children.Add(fRec);

        var pctCombo = new ComboBox { IsEditable = true, Padding = new Thickness(6, 4, 6, 4) };
        foreach (var p in new[] { "", "0%", "25%", "50%", "75%", "100%" }) pctCombo.Items.Add(p);
        pctCombo.Text = task.PercentComplete.HasValue ? $"{Math.Clamp(task.PercentComplete.Value, 0, 100)}%" : string.Empty;
        var fPct = LabeledField("Progress %", pctCombo);
        Grid.SetColumn(fPct, 4);
        extraGrid.Children.Add(fPct);
        sp.Children.Add(extraGrid);

        // Optional PARA Assignment (Area or Project) when PARA plugin is enabled
        ComboBox? paraAssignCombo = null;
        if (host.IsPluginEnabled("lighthouse.plugin.para"))
        {
            var snap = host.Vault.CurrentSnapshot;
            paraAssignCombo = new ComboBox { Padding = new Thickness(6, 4, 6, 4) };

            var standalonePath = System.IO.Path.Combine(snap.Vault.RootPath, "_lists", "next-actions.md");
            var standaloneItem = new ComboBoxItem { Content = "(Standalone GTD List)", Tag = (standalonePath, "Next Actions") };
            paraAssignCombo.Items.Add(standaloneItem);
            paraAssignCombo.SelectedItem = standaloneItem;

            foreach (var a in snap.Areas)
            {
                var cbi = new ComboBoxItem { Content = $"🌱 Area: {a.Title}", Tag = (a.FilePath, "Next Actions") };
                paraAssignCombo.Items.Add(cbi);
                if (task.FilePath.Equals(a.FilePath, StringComparison.OrdinalIgnoreCase))
                    paraAssignCombo.SelectedItem = cbi;
            }
            foreach (var p in snap.Projects.Where(p => p.Status.Equals("active", StringComparison.OrdinalIgnoreCase)))
            {
                var cbi = new ComboBoxItem { Content = $"📁 Project: {p.Title}", Tag = (p.FilePath, "Next Actions") };
                paraAssignCombo.Items.Add(cbi);
                if (task.FilePath.Equals(p.FilePath, StringComparison.OrdinalIgnoreCase))
                    paraAssignCombo.SelectedItem = cbi;
            }

            var fPara = LabeledField("PARA Location (Area or Project)", paraAssignCombo);
            fPara.Margin = new Thickness(0, 0, 0, 12);
            sp.Children.Add(fPara);
        }

        // Row 4: Editable Links & Emails list (edit label/URL, remove, or add additional links)
        var linksPanel = new StackPanel();
        var linkRows = new List<(TextBox LabelBox, TextBox UrlBox, Grid RowGrid)>();

        void AddLinkRow(string label, string url)
        {
            var rGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lblTb = StyledTextBox("Link label (e.g. Email, Docs)...", 90);
            lblTb.Text = label;
            lblTb.FontSize = 12;
            lblTb.Padding = new Thickness(8, 5, 8, 5);
            Grid.SetColumn(lblTb, 0);
            rGrid.Children.Add(lblTb);

            var urlTb = StyledTextBox("https://... or outlook://...", 140);
            urlTb.Text = url;
            urlTb.FontSize = 12;
            urlTb.Padding = new Thickness(8, 5, 8, 5);
            Grid.SetColumn(urlTb, 2);
            rGrid.Children.Add(urlTb);

            var entry = (lblTb, urlTb, rGrid);
            var rmBtn = SecondaryButton("✕", (_, _) =>
            {
                linkRows.Remove(entry);
                linksPanel.Children.Remove(rGrid);
            }, new Thickness(6, 0, 0, 0));
            rmBtn.Padding = new Thickness(7, 4, 7, 4);
            rmBtn.ToolTip = "Remove link";
            Grid.SetColumn(rmBtn, 3);
            rGrid.Children.Add(rmBtn);

            linkRows.Add(entry);
            linksPanel.Children.Add(rGrid);
        }

        foreach (var existingLink in task.Links)
            AddLinkRow(existingLink.Label, existingLink.Target);

        var linksScroll = new ScrollViewer
        {
            MaxHeight = 120,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = linksPanel
        };

        var linksSection = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        var linksHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var addLinkBtn = SecondaryButton("＋ Add Link", (_, _) => AddLinkRow(string.Empty, string.Empty));
        addLinkBtn.Padding = new Thickness(8, 2, 8, 2);
        addLinkBtn.FontSize = 11.5;
        DockPanel.SetDock(addLinkBtn, Dock.Right);
        linksHdr.Children.Add(addLinkBtn);

        var linksLbl = new TextBlock { Text = "Links & Emails", FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        linksLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        linksHdr.Children.Add(linksLbl);
        linksSection.Children.Add(linksHdr);
        linksSection.Children.Add(linksScroll);
        sp.Children.Add(linksSection);

        var btnRow = new DockPanel();
        if (host.IsPluginEnabled("lighthouse.plugin.para"))
        {
            var promoteBtn = SecondaryButton("📁 Promote to Project…", (_, _) =>
            {
                dlg?.Close();
                ShowPromoteTaskToProjectDialog(task, host, onMutated);
            });
            DockPanel.SetDock(promoteBtn, Dock.Left);
            btnRow.Children.Add(promoteBtn);
        }

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        rightBtns.Children.Add(SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        rightBtns.Children.Add(PrimaryButton("💾 Save Task", (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(titleBox.Text))
                task.Title = titleBox.Text.Trim();
            task.Details = string.IsNullOrWhiteSpace(detailsBox.Text) ? null : detailsBox.Text.Trim();
            task.DueDate = duePicker.SelectedDate.HasValue ? DateOnly.FromDateTime(duePicker.SelectedDate.Value) : null;
            task.DeferDate = deferPicker.SelectedDate.HasValue ? DateOnly.FromDateTime(deferPicker.SelectedDate.Value) : null;
            task.CreatedDate = createdPicker.SelectedDate.HasValue ? DateOnly.FromDateTime(createdPicker.SelectedDate.Value) : null;
            task.Context = string.IsNullOrWhiteSpace(ctxCombo.Text) ? null : ctxCombo.Text.Trim();
            task.TimeEstimate = string.IsNullOrWhiteSpace(timeCombo.Text) ? null : timeCombo.Text.Trim();
            task.Energy = string.IsNullOrWhiteSpace(energyCombo.SelectedItem?.ToString()) ? null : energyCombo.SelectedItem?.ToString();
            task.WaitingFor = string.IsNullOrWhiteSpace(waitingBox.Text) ? null : waitingBox.Text.Trim();
            task.Recurrence = string.IsNullOrWhiteSpace(recCombo.SelectedItem?.ToString()) ? null : recCombo.SelectedItem?.ToString();
            var pctRaw = pctCombo.Text.Trim().TrimEnd('%').Trim();
            if (string.IsNullOrEmpty(pctRaw))
                task.PercentComplete = null;
            else if (int.TryParse(pctRaw, out var pctParsed))
                task.PercentComplete = Math.Clamp(pctParsed, 0, 100);

            task.Links = linkRows
                .Where(r => !string.IsNullOrWhiteSpace(r.UrlBox.Text))
                .Select(r =>
                {
                    var (label, target) = MarkdownParser.NormalizeLinkInput(r.UrlBox.Text, r.LabelBox.Text);
                    return new LinkRef
                    {
                        Label = label,
                        Target = target,
                        Kind = MarkdownParser.ClassifyLink(target)
                    };
                })
                .ToList();

            if (paraAssignCombo?.SelectedItem is ComboBoxItem selCbi &&
                selCbi.Tag is ValueTuple<string, string> target &&
                !target.Item1.Equals(task.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                var section = !string.IsNullOrWhiteSpace(task.WaitingFor) ? "Waiting For"
                    : (!string.IsNullOrWhiteSpace(task.Recurrence) && target.Item1.EndsWith("_area.md", StringComparison.OrdinalIgnoreCase)
                        ? "Recurring Rituals"
                        : target.Item2);
                host.Vault.MoveTaskToFile(task, target.Item1, section);
                host.ShowToast("Task updated & moved");
            }
            else
            {
                host.Vault.UpdateTask(task);
                host.ShowToast("Task updated");
            }
            onMutated?.Invoke();
            dlg?.Close();
        }));
        btnRow.Children.Add(rightBtns);
        sp.Children.Add(btnRow);

        dlg = ThemedDialog.CreateModal(Application.Current?.MainWindow, "Edit Task", sp, width: 520);
        dlg.Loaded += (_, _) => titleBox.Focus();
        dlg.ShowDialog();
    }

    public static void ShowPromoteTaskToProjectDialog(GtdTask task, IPluginHost host, Action? onMutated = null)
    {
        Window? dlg = null;
        var sp = new StackPanel();

        var titleBox = StyledTextBox("Project title...", 220);
        titleBox.Text = task.Title;
        var fTitle = LabeledField("Project Title", titleBox);
        fTitle.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(fTitle);

        var metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dueDock = new DockPanel();
        var duePicker = new DatePicker { SelectedDate = task.DueDate?.ToDateTime(TimeOnly.MinValue), VerticalContentAlignment = VerticalAlignment.Center };
        var clearDue = SecondaryButton("✕", (_, _) => duePicker.SelectedDate = null, new Thickness(4, 0, 0, 0));
        clearDue.Padding = new Thickness(6, 3, 6, 3);
        DockPanel.SetDock(clearDue, Dock.Right);
        dueDock.Children.Add(clearDue);
        dueDock.Children.Add(duePicker);
        var fDue = LabeledField("Target Due Date", dueDock);
        Grid.SetColumn(fDue, 0);
        metaGrid.Children.Add(fDue);

        var areaCombo = new ComboBox { Padding = new Thickness(6, 4, 6, 4) };
        areaCombo.Items.Add(new ComboBoxItem { Content = "(No Area)", Tag = "" });
        areaCombo.SelectedIndex = 0;
        foreach (var a in host.Vault.CurrentSnapshot.Areas)
        {
            var cbi = new ComboBoxItem { Content = a.Title, Tag = a.Slug };
            areaCombo.Items.Add(cbi);
            if (!string.IsNullOrWhiteSpace(task.AreaSlug) && string.Equals(a.Slug, task.AreaSlug, StringComparison.OrdinalIgnoreCase))
                areaCombo.SelectedItem = cbi;
        }
        var fArea = LabeledField("Parent Area", areaCombo);
        Grid.SetColumn(fArea, 2);
        metaGrid.Children.Add(fArea);
        sp.Children.Add(metaGrid);

        var overviewBox = StyledTextBox("Background, need, or goal for this project...", 220);
        overviewBox.Text = task.Details ?? string.Empty;
        overviewBox.AcceptsReturn = true;
        overviewBox.TextWrapping = TextWrapping.Wrap;
        overviewBox.Height = 68;
        overviewBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        overviewBox.VerticalContentAlignment = VerticalAlignment.Top;
        var fOv = LabeledField("Overview & Purpose", overviewBox);
        fOv.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(fOv);

        var outcomeBox = StyledTextBox("How will you know this project is finished?", 220);
        var fOut = LabeledField("Outcome Vision (optional)", outcomeBox);
        fOut.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(fOut);

        var firstActionBox = StyledTextBox("e.g. Draft initial outline @computer", 220);
        var fFirst = LabeledField("First Next Action (optional)", firstActionBox);
        fFirst.Margin = new Thickness(0, 0, 0, 14);
        sp.Children.Add(fFirst);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        row.Children.Add(PrimaryButton("📁 Create Project", (_, _) =>
        {
            var title = titleBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(title)) return;
            DateOnly? due = duePicker.SelectedDate.HasValue ? DateOnly.FromDateTime(duePicker.SelectedDate.Value) : null;
            var areaSlug = (areaCombo.SelectedItem as ComboBoxItem)?.Tag as string;

            var proj = host.Vault.PromoteTaskToProject(
                task,
                title,
                overview: overviewBox.Text,
                outcome: outcomeBox.Text,
                areaSlug: string.IsNullOrWhiteSpace(areaSlug) ? null : areaSlug,
                dueDate: due,
                firstNextAction: firstActionBox.Text);

            onMutated?.Invoke();
            dlg?.Close();
            host.NavigateTo("para.explorer", proj.Slug);
        }));
        sp.Children.Add(row);

        dlg = ThemedDialog.CreateModal(Application.Current?.MainWindow, "Promote Task to Project", sp, width: 520);
        dlg.Loaded += (_, _) => titleBox.Focus();
        dlg.ShowDialog();
    }

    private static readonly Regex DetailMdLinkRegex = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);

    private static TextBlock BuildRichDetailsTextBlock(string details, IPluginHost host, string? baseFolder)
    {
        var tb = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        var lastIdx = 0;
        foreach (Match m in DetailMdLinkRegex.Matches(details))
        {
            if (m.Index > lastIdx)
                tb.Inlines.Add(new Run(details[lastIdx..m.Index]));

            var label = m.Groups[1].Value;
            var target = m.Groups[2].Value.Trim();
            var hl = new Hyperlink(new Run(label))
            {
                ToolTip = target,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            hl.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
            hl.Click += (_, _) => host.OpenLink(target, baseFolder);
            tb.Inlines.Add(hl);

            lastIdx = m.Index + m.Length;
        }

        if (lastIdx < details.Length)
            tb.Inlines.Add(new Run(details[lastIdx..]));

        return tb;
    }

    public static Button OverflowButton(Action<Button> onOpen, string toolTip = "More actions", Thickness? margin = null)
    {
        Button? btn = null;
        btn = SecondaryButton("⋯", (_, _) => onOpen(btn!), margin);
        btn.ToolTip = toolTip;
        btn.FontWeight = FontWeights.Bold;
        return btn;
    }

    public static StackPanel SortBar(
        IEnumerable<(string Id, string Label)> options,
        string selectedId,
        bool ascending,
        Action<string, bool> onChanged)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var lbl = new TextBlock
        {
            Text = "Sort:",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        row.Children.Add(lbl);

        var combo = new ComboBox { Padding = new Thickness(7, 3, 7, 3), FontSize = 11.5, MinWidth = 115 };
        var optList = options.ToList();
        var selIdx = 0;
        for (var i = 0; i < optList.Count; i++)
        {
            combo.Items.Add(new ComboBoxItem { Content = optList[i].Label, Tag = optList[i].Id });
            if (string.Equals(optList[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
                selIdx = i;
        }
        if (optList.Count > 0) combo.SelectedIndex = selIdx;

        var suppress = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (suppress) return;
            if (combo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string id)
                onChanged(id, ascending);
        };
        row.Children.Add(combo);

        var dirBtn = SecondaryButton(ascending ? "↑ Asc" : "↓ Desc", (_, _) =>
        {
            var curId = (combo.SelectedItem as ComboBoxItem)?.Tag as string ?? selectedId;
            onChanged(curId, !ascending);
        }, new Thickness(4, 0, 0, 0));
        dirBtn.Padding = new Thickness(8, 3, 8, 3);
        dirBtn.FontSize = 11.5;
        dirBtn.ToolTip = ascending ? "Ascending (click for Descending)" : "Descending (click for Ascending)";
        row.Children.Add(dirBtn);

        return row;
    }
}

/// <summary>
/// Lightweight themed pull-out menu anchored to a button or UIElement, matching the shell's ☰ menu aesthetic.
/// </summary>
public sealed class ThemedOverflowMenu
{
    private readonly StackPanel _panel;
    private Popup? _popup;

    public ThemedOverflowMenu(double width = 230)
    {
        _panel = new StackPanel { Width = width };
    }

    public ThemedOverflowMenu AddHeader(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 6, 8, 3)
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        _panel.Children.Add(tb);
        return this;
    }

    public ThemedOverflowMenu AddDivider()
    {
        var d = new Border { Height = 1, Margin = new Thickness(4, 5, 4, 4) };
        d.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
        _panel.Children.Add(d);
        return this;
    }

    public ThemedOverflowMenu AddItem(string label, Action onClick, bool isSelected = false, bool isDanger = false)
    {
        var tb = new TextBlock
        {
            Text = label,
            FontSize = 12.5,
            FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (isDanger)
            tb.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
        else
            tb.SetResourceReference(TextBlock.ForegroundProperty, isSelected ? "AccentBrush" : "TextPrimaryBrush");

        var btn = new Button
        {
            Content = tb,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 1, 0, 1),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        btn.Click += (_, _) =>
        {
            Close();
            onClick();
        };
        _panel.Children.Add(btn);
        return this;
    }

    public ThemedOverflowMenu AddCustom(UIElement element)
    {
        _panel.Children.Add(element);
        return this;
    }

    public void Close()
    {
        if (_popup != null) _popup.IsOpen = false;
    }

    public void Show(UIElement anchor)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7),
            Margin = new Thickness(6),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 4,
                Opacity = 0.28,
                Color = Colors.Black
            },
            Child = _panel
        };
        border.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        _popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = border
        };
        _popup.IsOpen = true;
    }
}

