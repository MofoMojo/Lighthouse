using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;
using Microsoft.Win32;

namespace Lighthouse.Plugin.Launcher;

public sealed class LauncherView : UserControl
{
    private readonly IPluginHost _host;
    private readonly TextBox _searchBox;
    private readonly StackPanel _layoutBar;
    private readonly MasonryPanel _boardPanel;
    private readonly ScrollViewer _boardScroll;
    private LauncherGroup _rootGroup = new();
    private List<LauncherGroup> _displayedGroups = new();
    private string _globalViewMode = "auto"; // "auto" | "grid" | "list"
    private int _lastComputedCols = -1;

    public LauncherView(IPluginHost host)
    {
        _host = host;

        var root = new Grid { Margin = new Thickness(24, 18, 24, 18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _searchBox = UiKit.StyledTextBox("Search apps, shortcuts, URLs, or groups...", 240);
        _searchBox.TextChanged += (_, _) => RenderBoard();

        var headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        headerRight.Children.Add(_searchBox);
        headerRight.Children.Add(UiKit.PrimaryButton("＋ App / Link", (_, _) => ShowAddOrEditDialog(_rootGroup.FullPath, null), new Thickness(8, 0, 0, 0)));
        headerRight.Children.Add(UiKit.OverflowButton(btn =>
        {
            new ThemedOverflowMenu(200)
                .AddHeader("GROUPS")
                .AddItem("📁  New Group…", () => PromptNewGroup(_rootGroup.FullPath))
                .Show(btn);
        }, "Group options", new Thickness(6, 0, 0, 0)));

        var header = UiKit.PageHeader(
            "App Launcher",
            "Drop .exe, .lnk shortcuts, folders, or URLs onto any group (or here) · Click to launch.",
            headerRight);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var subBar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        _layoutBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(_layoutBar, Dock.Right);
        subBar.Children.Add(_layoutBar);

        var dropHint = new TextBlock
        {
            Text = "💡 Tip: Drag apps or shortcuts straight from Windows Explorer or your Desktop.",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        dropHint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        subBar.Children.Add(dropHint);

        Grid.SetRow(subBar, 1);
        root.Children.Add(subBar);

        _boardPanel = new MasonryPanel { Gap = 12, Margin = new Thickness(0, 2, 4, 16) };
        _boardScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _boardPanel,
            AllowDrop = true,
            Background = Brushes.Transparent
        };
        _boardScroll.DragOver += (_, e) =>
        {
            if (e.Handled) return;
            if (CanAcceptDrop(e.Data))
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.Move;
                e.Handled = true;
            }
        };
        _boardScroll.Drop += (_, e) =>
        {
            if (e.Handled) return;
            if (HandleExternalDrop(e.Data, _rootGroup.FullPath))
            {
                e.Handled = true;
                return;
            }
            if (e.Data.GetData(typeof(LauncherItem)) is LauncherItem draggedItem)
            {
                e.Handled = true;
                var srcDir = Path.GetDirectoryName(draggedItem.FilePath) ?? string.Empty;
                if (!srcDir.Equals(_rootGroup.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    LauncherStore.MoveItem(draggedItem, _rootGroup.FullPath);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{draggedItem.Name}\" → Quick Launch");
                }
            }
        };
        _boardScroll.SizeChanged += (_, _) =>
        {
            if (_rootGroup.BoardColumns == 0)
            {
                var nextCols = ComputeEffectiveBoardColumns();
                if (nextCols != _lastComputedCols)
                    RenderBoard();
            }
        };
        Grid.SetRow(_boardScroll, 2);
        root.Children.Add(_boardScroll);

        Content = root;

        _host.Events.VaultChanged += OnVaultChanged;
        Unloaded += (_, _) => _host.Events.VaultChanged -= OnVaultChanged;
        Reload();
    }

    private void OnVaultChanged(VaultSnapshot _) => Dispatcher.BeginInvoke(Reload);

    private void Reload()
    {
        var rootPath = _host.Vault.ActiveVault.RootPath;
        if (string.IsNullOrWhiteSpace(rootPath)) return;
        _rootGroup = LauncherStore.LoadTree(rootPath);
        _globalViewMode = _rootGroup.GlobalViewMode is "grid" or "list" ? _rootGroup.GlobalViewMode : "auto";
        RenderBoard();
    }

    private int ComputeEffectiveBoardColumns()
    {
        if (_rootGroup.BoardColumns > 0)
            return Math.Clamp(_rootGroup.BoardColumns, 1, 6);

        var width = _boardScroll.ActualWidth > 100 ? _boardScroll.ActualWidth : 980;
        return Math.Clamp((int)Math.Floor(width / 320.0), 1, 6);
    }

    private void RenderBoard()
    {
        RenderLayoutBar();

        _boardPanel.Children.Clear();
        var totalCols = ComputeEffectiveBoardColumns();
        _lastComputedCols = totalCols;
        _boardPanel.Columns = totalCols;

        var query = _searchBox.Text.Trim();
        var capsules = new List<(LauncherGroup Group, Border Element, int Span)>();

        if (!string.IsNullOrWhiteSpace(query))
        {
            foreach (var g in _rootGroup.EnumerateAllGroups())
            {
                var matches = g.Items.Where(i =>
                    i.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    i.Target.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    i.Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

                if (matches.Count > 0)
                {
                    var isRoot = g.FullPath.Equals(_rootGroup.FullPath, StringComparison.OrdinalIgnoreCase);
                    capsules.Add((g, BuildCapsule(g, isRoot, matches, forceExpanded: true), Math.Clamp(g.ColumnSpan, 1, totalCols)));
                }
            }
        }
        else
        {
            var ordered = new List<(LauncherGroup Group, bool IsRoot)>();
            if (_rootGroup.Items.Count > 0 || _rootGroup.Subgroups.Count == 0)
                ordered.Add((_rootGroup, true));

            foreach (var sub in _rootGroup.Subgroups)
                ordered.Add((sub, false));

            ordered = ordered
                .OrderBy(x => x.Group.SortOrder == int.MaxValue ? (x.IsRoot ? -1 : int.MaxValue) : x.Group.SortOrder)
                .ThenBy(x => x.Group.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var (g, isRoot) in ordered)
                capsules.Add((g, BuildCapsule(g, isRoot, g.Items, forceExpanded: false), Math.Clamp(g.ColumnSpan, 1, totalCols)));
        }

        _displayedGroups = capsules.Select(c => c.Group).ToList();

        if (capsules.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(query)
                    ? "No apps yet. Drop .exe, .lnk shortcuts, folders, or URLs here — or click ＋ App / Link."
                    : $"No launcher items match \"{query}\".",
                FontSize = 13.5
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            var card = UiKit.Card(empty, new Thickness(20), new Thickness(0));
            MasonryPanel.SetColumnSpan(card, totalCols);
            _boardPanel.Children.Add(card);
            return;
        }

        foreach (var (_, el, span) in capsules)
        {
            MasonryPanel.SetColumnSpan(el, Math.Clamp(span, 1, totalCols));
            _boardPanel.Children.Add(el);
        }
    }

    private void RenderLayoutBar()
    {
        _layoutBar.Children.Clear();
        var modeSummary = _globalViewMode switch
        {
            "grid" => "Grid",
            "list" => "List",
            _ => "Per-Group"
        };
        var colSummary = _rootGroup.BoardColumns <= 0 ? "Auto" : $"{_rootGroup.BoardColumns} col";

        Button? layoutBtn = null;
        layoutBtn = UiKit.SecondaryButton($"⚙ Layout: {modeSummary} · {colSummary} ▾", (_, _) =>
        {
            var menu = new ThemedOverflowMenu(248);
            menu.AddHeader("GROUPS")
                .AddItem("▸  Collapse All Groups", () =>
                {
                    LauncherStore.SetAllGroupsCollapsed(_rootGroup, collapsed: true);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast("Collapsed all launcher groups");
                })
                .AddItem("▾  Expand All Groups", () =>
                {
                    LauncherStore.SetAllGroupsCollapsed(_rootGroup, collapsed: false);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast("Expanded all launcher groups");
                })
                .AddDivider()
                .AddHeader("VIEW MODE");

            var modes = new (string Id, string Label)[]
            {
                ("grid", "⊞  All Grid"),
                ("list", "☰  All List"),
                ("auto", "⚙  Per-Group")
            };
            foreach (var (id, label) in modes)
            {
                var capId = id;
                var active = _globalViewMode == id;
                menu.AddItem(active ? $"✓  {label}" : $"     {label}", () =>
                {
                    _globalViewMode = capId;
                    _rootGroup.GlobalViewMode = capId;
                    LauncherStore.SetGroupMetadata(_rootGroup.FullPath, globalViewMode: capId);
                    RenderBoard();
                }, isSelected: active);
            }

            menu.AddDivider().AddHeader("BOARD COLUMNS");
            var colWrap = new WrapPanel { Margin = new Thickness(8, 2, 8, 6) };
            for (var i = 0; i <= 6; i++)
            {
                var cols = i;
                var active = _rootGroup.BoardColumns == cols;
                var pill = active
                    ? UiKit.PrimaryButton(cols == 0 ? "Auto" : cols.ToString(), (_, _) =>
                    {
                        menu.Close();
                        _rootGroup.BoardColumns = cols;
                        LauncherStore.SetGroupMetadata(_rootGroup.FullPath, boardColumns: cols);
                        RenderBoard();
                    }, new Thickness(0, 0, 4, 4))
                    : UiKit.SecondaryButton(cols == 0 ? "Auto" : cols.ToString(), (_, _) =>
                    {
                        menu.Close();
                        _rootGroup.BoardColumns = cols;
                        LauncherStore.SetGroupMetadata(_rootGroup.FullPath, boardColumns: cols);
                        RenderBoard();
                    }, new Thickness(0, 0, 4, 4));
                pill.Padding = new Thickness(8, 3, 8, 3);
                pill.FontSize = 11.5;
                colWrap.Children.Add(pill);
            }
            menu.AddCustom(colWrap);
            menu.Show(layoutBtn!);
        });
        layoutBtn.Padding = new Thickness(10, 4, 10, 4);
        layoutBtn.FontSize = 11.5;
        layoutBtn.ToolTip = "Board layout, columns, view mode & collapse/expand all";
        _layoutBar.Children.Add(layoutBtn);
    }

    private Border BuildCapsule(LauncherGroup group, bool isRoot, List<LauncherItem> itemsToShow, bool forceExpanded)
    {
        var collapsed = !forceExpanded && group.IsCollapsed;
        var inner = new StackPanel();
        var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, collapsed ? 0 : 10) };

        var effectiveList = _globalViewMode == "list" ||
                            (_globalViewMode == "auto" && group.ViewMode.Equals("list", StringComparison.OrdinalIgnoreCase));

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(MiniHeaderBtn("＋", "Add app or URL to this group", (_, _) => ShowAddOrEditDialog(group.FullPath, null)));

        Button? moreBtn = null;
        moreBtn = MiniHeaderBtn("⋯", "Group display, layout & folder options", (_, _) =>
        {
            var menu = new ThemedOverflowMenu(248);
            menu.AddHeader("DISPLAY")
                .AddItem(effectiveList ? "⊞  Switch to Icon Grid" : "☰  Switch to Compact List", () =>
                {
                    if (_globalViewMode != "auto")
                    {
                        _globalViewMode = "auto";
                        LauncherStore.SetGroupMetadata(_rootGroup.FullPath, globalViewMode: "auto");
                    }
                    LauncherStore.SetGroupMetadata(group.FullPath, viewMode: effectiveList ? "grid" : "list");
                    _host.Vault.RefreshIndex();
                })
                .AddItem("🎨  Color-code Border…", () =>
                {
                    var currentHex = group.BorderColorHex ?? "#6366F1";
                    ColorPickerPopup.Show(moreBtn!, currentHex, newHex =>
                    {
                        LauncherStore.SetGroupMetadata(group.FullPath, borderColorHex: newHex);
                        Reload();
                    });
                });

            var spanLbl = new TextBlock { Text = "Board Span", FontSize = 11, Margin = new Thickness(10, 4, 10, 2) };
            spanLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            menu.AddCustom(spanLbl);

            var spanRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 4) };
            for (var spIdx = 1; spIdx <= 3; spIdx++)
            {
                var spVal = spIdx;
                var active = group.ColumnSpan == spVal;
                var pill = active
                    ? UiKit.PrimaryButton($"{spVal}×", (_, _) =>
                    {
                        menu.Close();
                        LauncherStore.SetGroupMetadata(group.FullPath, columnSpan: spVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 0))
                    : UiKit.SecondaryButton($"{spVal}×", (_, _) =>
                    {
                        menu.Close();
                        LauncherStore.SetGroupMetadata(group.FullPath, columnSpan: spVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 0));
                pill.Padding = new Thickness(8, 2, 8, 2);
                pill.FontSize = 11;
                spanRow.Children.Add(pill);
            }
            menu.AddCustom(spanRow);

            var innerLbl = new TextBlock { Text = "Inner Columns", FontSize = 11, Margin = new Thickness(10, 2, 10, 2) };
            innerLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            menu.AddCustom(innerLbl);

            var innerRow = new WrapPanel { Margin = new Thickness(10, 0, 10, 6) };
            foreach (var ic in new[] { 0, 2, 3, 4, 5, 6 })
            {
                var icVal = ic;
                var active = group.InnerColumns == icVal;
                var lbl = icVal == 0 ? "Auto" : icVal.ToString();
                var pill = active
                    ? UiKit.PrimaryButton(lbl, (_, _) =>
                    {
                        menu.Close();
                        LauncherStore.SetGroupMetadata(group.FullPath, innerColumns: icVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 4))
                    : UiKit.SecondaryButton(lbl, (_, _) =>
                    {
                        menu.Close();
                        LauncherStore.SetGroupMetadata(group.FullPath, innerColumns: icVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 4));
                pill.Padding = new Thickness(7, 2, 7, 2);
                pill.FontSize = 11;
                innerRow.Children.Add(pill);
            }
            menu.AddCustom(innerRow);

            if (!isRoot)
            {
                menu.AddDivider().AddHeader("GROUP")
                    .AddItem("✎  Rename Group…", () =>
                    {
                        var next = ThemedDialog.Prompt(
                            Window.GetWindow(this),
                            "Rename Launcher Group",
                            "New group name",
                            initialValue: group.Name,
                            placeholder: "Group name...",
                            confirmLabel: "Rename");
                        if (!string.IsNullOrWhiteSpace(next) && !next.Equals(group.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            LauncherStore.RenameGroup(group.FullPath, next);
                            _host.Vault.RefreshIndex();
                            _host.ShowToast($"Renamed group to: {next}");
                        }
                    })
                    .AddDivider()
                    .AddItem("🗑  Delete Group…", () =>
                    {
                        var msg = itemsToShow.Count > 0
                            ? $"Delete launcher group \"{group.Name}\" and its {itemsToShow.Count} shortcut(s)?"
                            : $"Delete empty launcher group \"{group.Name}\"?";
                        if (ThemedDialog.Confirm(
                            Window.GetWindow(this),
                            "Delete Launcher Group",
                            msg,
                            confirmLabel: "Delete Group",
                            isDanger: true))
                        {
                            LauncherStore.DeleteGroup(group.FullPath);
                            _host.Vault.RefreshIndex();
                            _host.ShowToast($"Deleted group: {group.Name}");
                        }
                    }, isDanger: true);
            }

            menu.Show(moreBtn!);
        });
        moreBtn.FontWeight = FontWeights.Bold;
        controls.Children.Add(moreBtn);

        DockPanel.SetDock(controls, Dock.Right);
        hdr.Children.Add(controls);

        var leftHeader = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };

        var dragHandle = new TextBlock
        {
            Text = "⋮⋮",
            FontSize = 12.5,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.SizeAll,
            ToolTip = "Drag to reorder this group on the board"
        };
        dragHandle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        DockPanel.SetDock(dragHandle, Dock.Left);
        leftHeader.Children.Add(dragHandle);

        var collapseBtn = MiniHeaderBtn(collapsed ? "▸" : "▾", collapsed ? "Expand group" : "Collapse group", (_, _) =>
        {
            LauncherStore.SetGroupMetadata(group.FullPath, isCollapsed: !group.IsCollapsed);
            _host.Vault.RefreshIndex();
        });
        collapseBtn.Margin = new Thickness(0, 0, 4, 0);
        collapseBtn.Padding = new Thickness(4, 1, 4, 1);
        collapseBtn.FontSize = 12;
        DockPanel.SetDock(collapseBtn, Dock.Left);
        leftHeader.Children.Add(collapseBtn);

        var titleWrap = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrWhiteSpace(group.BorderColorHex))
        {
            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = BrushFromHex(group.BorderColorHex),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(dot, Dock.Left);
            titleWrap.Children.Add(dot);
        }
        if (collapsed)
        {
            var countTb = new TextBlock
            {
                Text = $" ({itemsToShow.Count})",
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            };
            countTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            DockPanel.SetDock(countTb, Dock.Right);
            titleWrap.Children.Add(countTb);
        }
        var titleTb = new TextBlock
        {
            Text = isRoot ? "Quick Launch" : group.Name,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        titleWrap.Children.Add(titleTb);

        leftHeader.Children.Add(titleWrap);
        hdr.Children.Add(leftHeader);
        inner.Children.Add(hdr);

        if (!collapsed)
        {
            if (itemsToShow.Count > 0)
            {
                if (group.InnerColumns > 0)
                {
                    var uGrid = new UniformGrid { Columns = group.InnerColumns };
                    foreach (var item in itemsToShow)
                        uGrid.Children.Add(effectiveList ? BuildListRow(item) : BuildIconTile(item));
                    inner.Children.Add(uGrid);
                }
                else if (effectiveList)
                {
                    var listStack = new StackPanel();
                    foreach (var item in itemsToShow)
                        listStack.Children.Add(BuildListRow(item));
                    inner.Children.Add(listStack);
                }
                else
                {
                    var iconWrap = new WrapPanel { Orientation = Orientation.Horizontal };
                    foreach (var item in itemsToShow)
                        iconWrap.Children.Add(BuildIconTile(item));
                    inner.Children.Add(iconWrap);
                }
            }
            else
            {
                var emptyLbl = new TextBlock
                {
                    Text = "Drop apps, shortcuts, folders, or URLs here — or click ＋",
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 4, 2, 4)
                };
                emptyLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                inner.Children.Add(emptyLbl);
            }
        }

        var topInsertBar = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(4, 0, 4, 6),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        topInsertBar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");

        var bottomInsertBar = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(4, 6, 4, 0),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
        bottomInsertBar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");

        var capsule = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14),
            Margin = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top,
            AllowDrop = true,
            Child = inner
        };
        capsule.SetResourceReference(Border.BackgroundProperty, "CardBrush");

        var defaultBorderBrush = !string.IsNullOrWhiteSpace(group.BorderColorHex)
            ? BrushFromHex(group.BorderColorHex)
            : null;
        var defaultThickness = !string.IsNullOrWhiteSpace(group.BorderColorHex)
            ? new Thickness(1.8)
            : new Thickness(1);

        void RestoreCapsuleBorder()
        {
            topInsertBar.Visibility = Visibility.Collapsed;
            bottomInsertBar.Visibility = Visibility.Collapsed;
            capsule.BorderThickness = defaultThickness;
            if (defaultBorderBrush != null)
                capsule.BorderBrush = defaultBorderBrush;
            else
                capsule.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        }
        RestoreCapsuleBorder();

        var wrapper = new Border
        {
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Children = { topInsertBar, capsule, bottomInsertBar } }
        };

        // Drag capsule header to reorder
        Point? groupDragStart = null;
        hdr.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject dep && FindAncestor<Button>(dep) != null)
                return;
            groupDragStart = e.GetPosition(hdr);
        };
        hdr.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || groupDragStart == null) return;
            var pos = e.GetPosition(hdr);
            if (Math.Abs(pos.X - groupDragStart.Value.X) > 7 || Math.Abs(pos.Y - groupDragStart.Value.Y) > 7)
            {
                groupDragStart = null;
                capsule.Opacity = 0.45;
                try { DragDrop.DoDragDrop(capsule, new DataObject(typeof(LauncherGroup), group), DragDropEffects.Move); }
                finally { capsule.Opacity = 1.0; }
            }
        };

        // Drop targets on capsule: external files/URLs, LauncherItem, or LauncherGroup reorder
        capsule.DragOver += (_, e) =>
        {
            if (e.Data.GetData(typeof(LauncherGroup)) is LauncherGroup draggedGroup)
            {
                if (draggedGroup.FullPath.Equals(group.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    e.Effects = DragDropEffects.None;
                    e.Handled = true;
                    return;
                }
                var relY = e.GetPosition(capsule).Y / Math.Max(1.0, capsule.ActualHeight);
                topInsertBar.Visibility = relY < 0.5 ? Visibility.Visible : Visibility.Collapsed;
                bottomInsertBar.Visibility = relY >= 0.5 ? Visibility.Visible : Visibility.Collapsed;
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
            else if (CanAcceptDrop(e.Data))
            {
                capsule.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                capsule.BorderThickness = new Thickness(2);
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.Move;
                e.Handled = true;
            }
        };
        capsule.DragLeave += (_, _) => RestoreCapsuleBorder();
        capsule.Drop += (_, e) =>
        {
            var relY = e.GetPosition(capsule).Y / Math.Max(1.0, capsule.ActualHeight);
            RestoreCapsuleBorder();

            if (e.Data.GetData(typeof(LauncherGroup)) is LauncherGroup draggedGroup)
            {
                e.Handled = true;
                if (draggedGroup.FullPath.Equals(group.FullPath, StringComparison.OrdinalIgnoreCase)) return;
                ReorderGroup(draggedGroup, group, insertAfter: relY >= 0.5);
                return;
            }

            if (HandleExternalDrop(e.Data, group.FullPath))
            {
                e.Handled = true;
                return;
            }

            if (e.Data.GetData(typeof(LauncherItem)) is LauncherItem draggedItem)
            {
                e.Handled = true;
                var srcDir = Path.GetDirectoryName(draggedItem.FilePath) ?? string.Empty;
                if (!srcDir.Equals(group.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    LauncherStore.MoveItem(draggedItem, group.FullPath);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{draggedItem.Name}\" → {group.Name}");
                }
            }
        };

        return wrapper;
    }

    private void ReorderGroup(LauncherGroup dragged, LauncherGroup target, bool insertAfter)
    {
        var list = _displayedGroups.ToList();
        var srcIdx = list.FindIndex(g => g.FullPath.Equals(dragged.FullPath, StringComparison.OrdinalIgnoreCase));
        if (srcIdx < 0) return;

        var item = list[srcIdx];
        list.RemoveAt(srcIdx);

        var tgtIdx = list.FindIndex(g => g.FullPath.Equals(target.FullPath, StringComparison.OrdinalIgnoreCase));
        if (tgtIdx < 0) tgtIdx = list.Count;
        else if (insertAfter) tgtIdx++;

        list.Insert(Math.Clamp(tgtIdx, 0, list.Count), item);
        for (var i = 0; i < list.Count; i++)
            LauncherStore.SetGroupMetadata(list[i].FullPath, sortOrder: i);

        _host.Vault.RefreshIndex();
    }

    private static bool CanAcceptDrop(IDataObject data) =>
        data.GetDataPresent(typeof(LauncherItem)) ||
        data.GetDataPresent(DataFormats.FileDrop) ||
        data.GetDataPresent("UniformResourceLocatorW") ||
        data.GetDataPresent("UniformResourceLocator") ||
        data.GetDataPresent(DataFormats.UnicodeText) ||
        data.GetDataPresent(DataFormats.Text);

    private bool HandleExternalDrop(IDataObject data, string destGroupDir)
    {
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            var added = 0;
            foreach (var f in files)
            {
                var item = LauncherStore.FromDroppedPath(f);
                if (item != null)
                {
                    LauncherStore.AddItem(destGroupDir, item);
                    added++;
                }
            }
            if (added > 0)
            {
                _host.Vault.RefreshIndex();
                _host.ShowToast($"Added {added} item(s) to launcher");
                return true;
            }
        }

        string? rawText = null;
        if (data.GetDataPresent("UniformResourceLocatorW") && data.GetData("UniformResourceLocatorW") is MemoryStream msW)
        {
            rawText = System.Text.Encoding.Unicode.GetString(msW.ToArray()).TrimEnd('\0');
        }
        else if (data.GetDataPresent("UniformResourceLocator") && data.GetData("UniformResourceLocator") is MemoryStream msA)
        {
            rawText = System.Text.Encoding.ASCII.GetString(msA.ToArray()).TrimEnd('\0');
        }
        rawText ??= (data.GetData(DataFormats.UnicodeText) as string) ?? (data.GetData(DataFormats.Text) as string);

        if (!string.IsNullOrWhiteSpace(rawText))
        {
            var (label, target) = MarkdownParser.NormalizeLinkInput(rawText.Split('\n')[0].Trim());
            target = NormalizeUrlIfDomain(target);
            if (target.Contains("://", StringComparison.Ordinal) ||
                target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                target.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase) ||
                File.Exists(target) ||
                Directory.Exists(target))
            {
                var name = (label == target || string.IsNullOrWhiteSpace(label)) && Uri.TryCreate(target, UriKind.Absolute, out var uri)
                    ? uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase)
                    : label;
                LauncherStore.AddItem(destGroupDir, new LauncherItem { Name = name, Target = target });
                _host.Vault.RefreshIndex();
                _host.ShowToast($"Added \"{name}\" to launcher");
                return true;
            }
        }

        return false;
    }

    private static string NormalizeUrlIfDomain(string target)
    {
        var t = target.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(t)) return t;
        if (!t.Contains("://", StringComparison.Ordinal) &&
            !t.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) &&
            !t.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase) &&
            !Path.IsPathRooted(t) &&
            !t.Contains('\\') &&
            t.Contains('.') &&
            !File.Exists(t) &&
            !Directory.Exists(t))
        {
            return "https://" + t;
        }
        return t;
    }

    private Button BuildIconTile(LauncherItem item)
    {
        var iconHolder = BuildIconBadge(item, 42, 26, 10);

        var label = new TextBlock
        {
            Text = item.Name,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 74,
            Margin = new Thickness(0, 5, 0, 0)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        var tileStack = new StackPanel { Width = 76, HorizontalAlignment = HorizontalAlignment.Center };
        tileStack.Children.Add(iconHolder);
        tileStack.Children.Add(label);

        var btn = new Button
        {
            Content = tileStack,
            Padding = new Thickness(4, 6, 4, 6),
            Margin = new Thickness(0, 0, 6, 6),
            VerticalAlignment = VerticalAlignment.Top,
            VerticalContentAlignment = VerticalAlignment.Top,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = BuildItemTooltip(item),
            ContextMenu = BuildItemContextMenu(item)
        };
        AttachDragSource(btn, item);
        btn.Click += (_, _) => LaunchItem(item);
        return btn;
    }

    private Button BuildListRow(LauncherItem item)
    {
        var iconHolder = BuildIconBadge(item, 24, 16, 6);
        iconHolder.Margin = new Thickness(0, 0, 9, 0);
        iconHolder.VerticalAlignment = VerticalAlignment.Center;

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameTb = new TextBlock
        {
            Text = item.Name,
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        nameTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        textStack.Children.Add(nameTb);

        var subText = !string.IsNullOrWhiteSpace(item.Description) ? item.Description : item.Target;
        var descTb = new TextBlock
        {
            Text = subText,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        descTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        textStack.Children.Add(descTb);

        var row = new DockPanel();
        DockPanel.SetDock(iconHolder, Dock.Left);
        row.Children.Add(iconHolder);
        row.Children.Add(textStack);

        var btn = new Button
        {
            Content = row,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 5, 6, 5),
            Margin = new Thickness(0, 0, 0, 2),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = BuildItemTooltip(item),
            ContextMenu = BuildItemContextMenu(item)
        };
        AttachDragSource(btn, item);
        btn.Click += (_, _) => LaunchItem(item);
        return btn;
    }

    private Border BuildIconBadge(LauncherItem item, double boxSize, double imgSize, double radius)
    {
        var holder = new Border
        {
            Width = boxSize,
            Height = boxSize,
            CornerRadius = new CornerRadius(radius),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        holder.SetResourceReference(Border.BackgroundProperty, "SubtleBrush");

        var fallbackText = item.IsDirectory
            ? "📁"
            : item.Target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || item.Target.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase)
                ? "📧"
                : item.IsWebUrl
                    ? "🌐"
                    : (string.IsNullOrWhiteSpace(item.Name) ? "🚀" : item.Name[0].ToString().ToUpperInvariant());

        var glyph = new TextBlock
        {
            Text = fallbackText,
            FontSize = imgSize * 0.72,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (fallbackText.Length == 1)
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        holder.Child = glyph;

        void ApplyImage(ImageSource img)
        {
            holder.Child = new Image
            {
                Source = img,
                Width = imgSize,
                Height = imgSize,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        if (item.Target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            item.Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            LauncherIconCache.LoadWebFaviconAsync(_host.Vault.ActiveVault.RootPath, item.Target, ApplyImage);
        }
        else if (!item.IsWebUrl && !item.IsDirectory)
        {
            LauncherIconCache.LoadIconAsync(item.Target, ApplyImage);
        }

        return holder;
    }

    private static string BuildItemTooltip(LauncherItem item)
    {
        var lines = new List<string> { item.Name, item.Target };
        if (!string.IsNullOrWhiteSpace(item.Arguments))
            lines.Add($"Args: {item.Arguments}");
        if (!string.IsNullOrWhiteSpace(item.Description))
            lines.Add(item.Description);
        return string.Join("\n", lines);
    }

    private void LaunchItem(LauncherItem item)
    {
        if (item.IsWebUrl || item.IsDirectory)
        {
            _host.OpenLink(item.Target);
            return;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = item.Target,
                Arguments = item.Arguments ?? string.Empty,
                UseShellExecute = true
            };
            if (!string.IsNullOrWhiteSpace(item.WorkingDirectory) && Directory.Exists(item.WorkingDirectory))
                psi.WorkingDirectory = item.WorkingDirectory;
            else if (File.Exists(item.Target))
                psi.WorkingDirectory = Path.GetDirectoryName(item.Target) ?? string.Empty;

            Process.Start(psi);
        }
        catch (Exception ex)
        {
            _host.ShowToast($"Could not launch \"{item.Name}\": {ex.Message}");
        }
    }

    private ContextMenu BuildItemContextMenu(LauncherItem item)
    {
        var menu = new ContextMenu();

        var launchMi = new MenuItem { Header = "🚀 Launch" };
        launchMi.Click += (_, _) => LaunchItem(item);
        menu.Items.Add(launchMi);

        if (!item.IsWebUrl && File.Exists(item.Target))
        {
            var folderMi = new MenuItem { Header = "📂 Open Containing Folder" };
            folderMi.Click += (_, _) =>
            {
                var dir = Path.GetDirectoryName(item.Target);
                if (!string.IsNullOrEmpty(dir)) _host.OpenLink(dir);
            };
            menu.Items.Add(folderMi);
        }

        var copyMi = new MenuItem { Header = "📋 Copy Target Path / URL" };
        copyMi.Click += (_, _) => { Clipboard.SetText(item.Target); _host.ShowToast("Copied target"); };
        menu.Items.Add(copyMi);

        var editMi = new MenuItem { Header = "✎ Edit…" };
        editMi.Click += (_, _) => ShowAddOrEditDialog(Path.GetDirectoryName(item.FilePath) ?? _rootGroup.FullPath, item);
        menu.Items.Add(editMi);

        menu.Items.Add(new Separator());

        var delMi = new MenuItem { Header = "🗑 Delete" };
        delMi.Click += (_, _) =>
        {
            LauncherStore.DeleteItem(item);
            _host.Vault.RefreshIndex();
            _host.ShowToast($"Removed \"{item.Name}\"");
        };
        menu.Items.Add(delMi);

        return menu;
    }

    private static void AttachDragSource(Button btn, LauncherItem item)
    {
        Point? start = null;
        btn.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(btn);
        btn.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || start == null) return;
            var pos = e.GetPosition(btn);
            if (Math.Abs(pos.X - start.Value.X) > 7 || Math.Abs(pos.Y - start.Value.Y) > 7)
            {
                start = null;
                DragDrop.DoDragDrop(btn, new DataObject(typeof(LauncherItem), item), DragDropEffects.Move);
            }
        };
    }

    private void ShowAddOrEditDialog(string groupDir, LauncherItem? existing)
    {
        Window? dlg = null;
        var sp = new StackPanel();

        var nameBox = UiKit.StyledTextBox("e.g. VS Code, Teams Chat, PowerShell...", 220);
        nameBox.Text = existing?.Name ?? string.Empty;
        sp.Children.Add(UiKit.LabeledField("Name", nameBox));

        var targetDock = new DockPanel();
        var targetBox = UiKit.StyledTextBox(@"C:\Path\to\app.exe or https://...", 220);
        targetBox.Text = existing?.Target ?? string.Empty;

        var argsBox = UiKit.StyledTextBox("Optional command-line arguments...", 220);
        argsBox.Text = existing?.Arguments ?? string.Empty;

        var workDirBox = UiKit.StyledTextBox("Optional working directory...", 220);
        workDirBox.Text = existing?.WorkingDirectory ?? string.Empty;

        var browseBtn = UiKit.SecondaryButton("Browse…", (_, _) =>
        {
            var ofd = new OpenFileDialog
            {
                Title = "Select Application, Shortcut, or File",
                Filter = "Applications & Shortcuts (*.exe;*.lnk;*.bat;*.cmd;*.ps1;*.url)|*.exe;*.lnk;*.bat;*.cmd;*.ps1;*.url|All Files (*.*)|*.*",
                DereferenceLinks = false
            };
            if (ofd.ShowDialog() == true)
            {
                var resolved = LauncherStore.FromDroppedPath(ofd.FileName);
                if (resolved != null)
                {
                    if (string.IsNullOrWhiteSpace(nameBox.Text)) nameBox.Text = resolved.Name;
                    targetBox.Text = resolved.Target;
                    if (!string.IsNullOrWhiteSpace(resolved.Arguments)) argsBox.Text = resolved.Arguments;
                    if (!string.IsNullOrWhiteSpace(resolved.WorkingDirectory)) workDirBox.Text = resolved.WorkingDirectory;
                }
            }
        }, new Thickness(6, 0, 0, 0));
        DockPanel.SetDock(browseBtn, Dock.Right);
        targetDock.Children.Add(browseBtn);
        targetDock.Children.Add(targetBox);

        var fTarget = UiKit.LabeledField("Application Path, Folder, or URL", targetDock);
        fTarget.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(fTarget);

        var fArgs = UiKit.LabeledField("Arguments (optional)", argsBox);
        fArgs.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(fArgs);

        var fWorkDir = UiKit.LabeledField("Working Directory (optional)", workDirBox);
        fWorkDir.Margin = new Thickness(0, 8, 0, 0);
        sp.Children.Add(fWorkDir);

        var descBox = UiKit.StyledTextBox("Optional note...", 220);
        descBox.Text = existing?.Description ?? string.Empty;
        var fDesc = UiKit.LabeledField("Description (optional)", descBox);
        fDesc.Margin = new Thickness(0, 8, 0, 14);
        sp.Children.Add(fDesc);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        row.Children.Add(UiKit.PrimaryButton(existing == null ? "Add to Launcher" : "Save", (_, _) =>
        {
            var (normLabel, normTarget) = MarkdownParser.NormalizeLinkInput(targetBox.Text, nameBox.Text);
            normTarget = NormalizeUrlIfDomain(normTarget);
            if (string.IsNullOrWhiteSpace(normTarget)) return;

            var finalName = string.IsNullOrWhiteSpace(nameBox.Text)
                ? (normLabel == normTarget && Uri.TryCreate(normTarget, UriKind.Absolute, out var uri)
                    ? uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase)
                    : normLabel)
                : nameBox.Text.Trim();
            if (existing == null)
            {
                LauncherStore.AddItem(groupDir, new LauncherItem
                {
                    Name = finalName,
                    Target = normTarget,
                    Arguments = argsBox.Text.Trim(),
                    WorkingDirectory = workDirBox.Text.Trim(),
                    Description = descBox.Text.Trim()
                });
                _host.ShowToast($"Added \"{finalName}\"");
            }
            else
            {
                existing.Name = finalName;
                existing.Target = normTarget;
                existing.Arguments = argsBox.Text.Trim();
                existing.WorkingDirectory = workDirBox.Text.Trim();
                existing.Description = descBox.Text.Trim();
                LauncherStore.UpdateItem(existing);
                _host.ShowToast($"Updated \"{finalName}\"");
            }

            _host.Vault.RefreshIndex();
            dlg?.Close();
        }));
        sp.Children.Add(row);

        dlg = ThemedDialog.CreateModal(
            Window.GetWindow(this),
            existing == null ? "Add App or Shortcut" : $"Edit \"{existing.Name}\"",
            sp,
            width: 480);
        dlg.Loaded += (_, _) => nameBox.Focus();
        dlg.ShowDialog();
    }

    private void PromptNewGroup(string parentDir)
    {
        var name = ThemedDialog.Prompt(
            Window.GetWindow(this),
            "New Launcher Group",
            "Group name (e.g. Dev Tools, Daily Apps, Work Links)",
            placeholder: "Group name...",
            confirmLabel: "Create Group");
        if (string.IsNullOrWhiteSpace(name)) return;

        LauncherStore.EnsureGroupFolder(parentDir, name);
        _host.Vault.RefreshIndex();
        _host.ShowToast($"Created group: {name}");
    }

    private static Button MiniHeaderBtn(string text, string tip, RoutedEventHandler onClick)
    {
        var btn = UiKit.SecondaryButton(text, onClick, new Thickness(4, 0, 0, 0));
        btn.Padding = new Thickness(7, 2, 7, 2);
        btn.FontSize = 11.5;
        btn.ToolTip = tip;
        return btn;
    }

    private static Brush BrushFromHex(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { return UiKit.ResBrush("BorderBrush", "#334155"); }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current != null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
