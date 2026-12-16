using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Bookmarks;

public sealed class BookmarksView : UserControl
{
    private readonly IPluginHost _host;
    private readonly TextBox _searchBox;
    private readonly StackPanel _breadcrumbBar;
    private readonly StackPanel _globalViewBar;
    private readonly MasonryPanel _boardPanel;
    private readonly ScrollViewer _boardScroll;
    private BookmarkFolder _rootFolder = new();
    private List<BookmarkFolder> _displayedCapsuleFolders = new();
    private string? _focusedFolderPath;
    private string _globalViewMode = "auto"; // "auto" | "grid" | "list"
    private int _lastComputedCols = -1;

    public BookmarksView(IPluginHost host)
    {
        _host = host;

        var root = new Grid { Margin = new Thickness(24, 18, 24, 18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _searchBox = UiKit.StyledTextBox("Search bookmarks, domains, or folders...", 230);
        _searchBox.TextChanged += (_, _) => RenderBoard();

        var headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        headerRight.Children.Add(_searchBox);
        headerRight.Children.Add(UiKit.PrimaryButton("＋ Link", (_, _) => ShowAddBookmarkDialog(GetFocusedFolder().FullPath), new Thickness(8, 0, 0, 0)));
        headerRight.Children.Add(UiKit.OverflowButton(btn =>
        {
            new ThemedOverflowMenu(210)
                .AddHeader("BOOKMARKS")
                .AddItem("📁  New Folder…", () => PromptNewFolder(GetFocusedFolder().FullPath))
                .AddDivider()
                .AddHeader("BROWSER SYNC")
                .AddItem("⬇  Import Bookmarks…", ShowImportDialog)
                .AddItem("⬆  Export Bookmarks…", ShowExportDialog)
                .Show(btn);
        }, "Folder & Import/Export options", new Thickness(6, 0, 0, 0)));

        var header = UiKit.PageHeader(
            "Bookmarks",
            "Click a subfolder chip to drill in · Drag any link onto a capsule or subfolder chip to move it.",
            headerRight);
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // Sub-bar: Left = Drill-down Breadcrumbs, Right = Global View Switcher (All Grid / All List / Auto)
        var subBar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };

        _globalViewBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(_globalViewBar, Dock.Right);
        subBar.Children.Add(_globalViewBar);

        _breadcrumbBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        subBar.Children.Add(_breadcrumbBar);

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
            if (e.Data.GetDataPresent(typeof(BookmarkFolder)) || e.Data.GetDataPresent(typeof(BookmarkItem)))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        };
        _boardScroll.Drop += (_, e) =>
        {
            if (e.Handled) return;
            var focusedTarget = GetFocusedFolder();
            if (e.Data.GetData(typeof(BookmarkFolder)) is BookmarkFolder draggedFolder)
            {
                e.Handled = true;
                if (draggedFolder.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase)) return;
                var moved = BookmarkStore.MoveFolder(draggedFolder.FullPath, focusedTarget.FullPath);
                if (moved != null)
                {
                    _host.Vault.RefreshIndex();
                    var destName = string.IsNullOrEmpty(focusedTarget.RelativePath) ? "All Bookmarks" : focusedTarget.Name;
                    _host.ShowToast($"Moved folder \"{draggedFolder.Name}\" → {destName}");
                }
            }
            else if (e.Data.GetData(typeof(BookmarkItem)) is BookmarkItem draggedLink)
            {
                e.Handled = true;
                var srcDir = Path.GetDirectoryName(draggedLink.FilePath) ?? string.Empty;
                if (!srcDir.Equals(focusedTarget.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    BookmarkStore.MoveBookmark(draggedLink, focusedTarget.FullPath);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{draggedLink.Name}\" → {(string.IsNullOrEmpty(focusedTarget.RelativePath) ? "Bookmarks Bar" : focusedTarget.Name)}");
                }
            }
        };
        _boardScroll.SizeChanged += (_, _) =>
        {
            if (_rootFolder.BoardColumns == 0)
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

    private BookmarkFolder GetFocusedFolder()
    {
        if (string.IsNullOrWhiteSpace(_focusedFolderPath)) return _rootFolder;
        return _rootFolder.EnumerateAllFolders()
            .FirstOrDefault(f => f.FullPath.Equals(_focusedFolderPath, StringComparison.OrdinalIgnoreCase))
            ?? _rootFolder;
    }

    private void OnVaultChanged(VaultSnapshot _) => Dispatcher.BeginInvoke(Reload);

    private void Reload()
    {
        _rootFolder = BookmarkStore.LoadTree(_host.Vault.ActiveVault.RootPath);
        _globalViewMode = _rootFolder.GlobalViewMode;
        RenderBoard();
    }

    private int ComputeEffectiveBoardColumns()
    {
        if (_rootFolder.BoardColumns > 0)
            return Math.Clamp(_rootFolder.BoardColumns, 1, 6);

        var width = _boardScroll.ActualWidth > 100 ? _boardScroll.ActualWidth : 980;
        return Math.Clamp((int)Math.Floor(width / 320.0), 1, 6);
    }

    private void RenderBoard()
    {
        RenderGlobalViewBar();
        RenderBreadcrumbs();

        _boardPanel.Children.Clear();
        var totalCols = ComputeEffectiveBoardColumns();
        _lastComputedCols = totalCols;
        _boardPanel.Columns = totalCols;

        var query = _searchBox.Text.Trim();
        var focused = GetFocusedFolder();
        var isRootFocus = focused.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase);

        var capsules = new List<(BookmarkFolder Folder, Border Element, int Span)>();

        if (!string.IsNullOrWhiteSpace(query))
        {
            foreach (var f in _rootFolder.EnumerateAllFolders())
            {
                var matches = f.Links.Where(l =>
                    l.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    l.Url.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    l.Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    f.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

                if (matches.Count > 0)
                {
                    var isRoot = f.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase);
                    capsules.Add((f, BuildCapsule(f, isRoot, matches, showSubfolderChips: false, forceExpanded: true), Math.Clamp(f.ColumnSpan, 1, totalCols)));
                }
            }
        }
        else
        {
            var orderedFolders = new List<(BookmarkFolder Folder, bool IsRoot, bool ShowChips)>();
            if (focused.Links.Count > 0 || focused.Subfolders.Count == 0)
                orderedFolders.Add((focused, isRootFocus, false));

            foreach (var sub in focused.Subfolders)
                orderedFolders.Add((sub, false, true));

            // Respect user's custom drag-and-drop capsule order (while keeping Root first by default if unordered)
            orderedFolders = orderedFolders
                .OrderBy(x => x.Folder.SortOrder == int.MaxValue ? (x.IsRoot ? -1 : int.MaxValue) : x.Folder.SortOrder)
                .ThenBy(x => x.Folder.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var (f, isRoot, showChips) in orderedFolders)
                capsules.Add((f, BuildCapsule(f, isRoot, f.Links, showSubfolderChips: showChips, forceExpanded: false), Math.Clamp(f.ColumnSpan, 1, totalCols)));
        }

        _displayedCapsuleFolders = capsules.Select(c => c.Folder).ToList();

        if (capsules.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(query)
                    ? "No bookmarks yet. Click ＋ Folder or ＋ Link above to start your board."
                    : $"No bookmarks match \"{query}\".",
                FontSize = 13.5
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            var card = UiKit.Card(empty, new Thickness(20), new Thickness(0));
            MasonryPanel.SetColumnSpan(card, totalCols);
            _boardPanel.Children.Add(card);
            return;
        }

        // Rowless Masonry packing: every capsule automatically tucks into the shortest available column slot!
        foreach (var (_, el, span) in capsules)
        {
            MasonryPanel.SetColumnSpan(el, Math.Clamp(span, 1, totalCols));
            _boardPanel.Children.Add(el);
        }
    }

    private void RenderGlobalViewBar()
    {
        _globalViewBar.Children.Clear();

        var modeSummary = _globalViewMode switch
        {
            "grid" => "Grid",
            "list" => "List",
            _ => "Per-Folder"
        };
        var colSummary = _rootFolder.BoardColumns <= 0 ? "Auto" : $"{_rootFolder.BoardColumns} col";

        Button? layoutBtn = null;
        layoutBtn = UiKit.SecondaryButton($"⚙ Layout: {modeSummary} · {colSummary} ▾", (_, _) =>
        {
            var menu = new ThemedOverflowMenu(248);
            menu.AddHeader("FOLDERS")
                .AddItem("▸  Collapse All Folders", () =>
                {
                    BookmarkStore.SetAllFoldersCollapsed(_rootFolder, collapsed: true);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast("Collapsed all bookmark folders");
                })
                .AddItem("▾  Expand All Folders", () =>
                {
                    BookmarkStore.SetAllFoldersCollapsed(_rootFolder, collapsed: false);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast("Expanded all bookmark folders");
                })
                .AddDivider()
                .AddHeader("VIEW MODE");

            var modes = new (string Id, string Label)[]
            {
                ("grid", "⊞  All Grid"),
                ("list", "☰  All List"),
                ("auto", "⚙  Per-Folder")
            };
            foreach (var (id, label) in modes)
            {
                var capId = id;
                var active = _globalViewMode == id;
                menu.AddItem(active ? $"✓  {label}" : $"     {label}", () => SetGlobalViewMode(capId), isSelected: active);
            }

            menu.AddDivider().AddHeader("BOARD COLUMNS");
            var colWrap = new WrapPanel { Margin = new Thickness(8, 2, 8, 6) };
            for (var i = 0; i <= 6; i++)
            {
                var cols = i;
                var active = _rootFolder.BoardColumns == cols;
                var pill = active
                    ? UiKit.PrimaryButton(cols == 0 ? "Auto" : cols.ToString(), (_, _) =>
                    {
                        menu.Close();
                        _rootFolder.BoardColumns = cols;
                        BookmarkStore.SetFolderMetadata(_rootFolder.FullPath, boardColumns: cols);
                        RenderBoard();
                    }, new Thickness(0, 0, 4, 4))
                    : UiKit.SecondaryButton(cols == 0 ? "Auto" : cols.ToString(), (_, _) =>
                    {
                        menu.Close();
                        _rootFolder.BoardColumns = cols;
                        BookmarkStore.SetFolderMetadata(_rootFolder.FullPath, boardColumns: cols);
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
        _globalViewBar.Children.Add(layoutBtn);
    }

    private void SetGlobalViewMode(string mode)
    {
        _globalViewMode = mode;
        _rootFolder.GlobalViewMode = mode;
        BookmarkStore.SetFolderMetadata(_rootFolder.FullPath, globalViewMode: mode);
        RenderBoard();
    }

    private void RenderBreadcrumbs()
    {
        _breadcrumbBar.Children.Clear();
        var focused = GetFocusedFolder();

        void AddCrumb(string label, string? targetPath, bool isCurrent)
        {
            var resolvedTarget = targetPath ?? _rootFolder.FullPath;
            var btn = new Button
            {
                Content = label,
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 12.5,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Transparent,
                Background = Brushes.Transparent,
                Cursor = isCurrent ? Cursors.Arrow : Cursors.Hand,
                ToolTip = isCurrent ? label : $"Click to open · Drop a folder or link here to move it into {label}"
            };
            btn.SetResourceReference(Control.ForegroundProperty, isCurrent ? "AccentBrush" : "TextMutedBrush");
            if (!isCurrent)
            {
                btn.Click += (_, _) =>
                {
                    _focusedFolderPath = targetPath;
                    RenderBoard();
                };

                // Allow dropping a folder or bookmark onto any parent breadcrumb to move it OUT of the current folder!
                btn.AllowDrop = true;
                btn.DragOver += (_, e) =>
                {
                    if (e.Data.GetDataPresent(typeof(BookmarkItem)) || e.Data.GetDataPresent(typeof(BookmarkFolder)))
                    {
                        e.Effects = DragDropEffects.Move;
                        btn.SetResourceReference(Control.BorderBrushProperty, "AccentBrush");
                        e.Handled = true;
                    }
                };
                btn.DragLeave += (_, _) => btn.BorderBrush = Brushes.Transparent;
                btn.Drop += (_, e) =>
                {
                    btn.BorderBrush = Brushes.Transparent;
                    if (e.Data.GetData(typeof(BookmarkItem)) is BookmarkItem link)
                    {
                        e.Handled = true;
                        BookmarkStore.MoveBookmark(link, resolvedTarget);
                        _host.Vault.RefreshIndex();
                        _host.ShowToast($"Moved \"{link.Name}\" → {label}");
                    }
                    else if (e.Data.GetData(typeof(BookmarkFolder)) is BookmarkFolder folder)
                    {
                        e.Handled = true;
                        if (folder.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase)) return;
                        var moved = BookmarkStore.MoveFolder(folder.FullPath, resolvedTarget);
                        if (moved != null)
                        {
                            _host.Vault.RefreshIndex();
                            _host.ShowToast($"Moved folder \"{folder.Name}\" → {label}");
                        }
                    }
                };
            }
            _breadcrumbBar.Children.Add(btn);
        }

        var isAtRoot = string.IsNullOrEmpty(focused.RelativePath);
        AddCrumb("🔖 All Bookmarks", null, isAtRoot);

        if (!isAtRoot)
        {
            var parts = focused.RelativePath.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var running = _rootFolder.FullPath;
            for (var i = 0; i < parts.Length; i++)
            {
                var sep = new TextBlock { Text = "›", FontSize = 14, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
                sep.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                _breadcrumbBar.Children.Add(sep);

                running = Path.Combine(running, parts[i]);
                var capPath = running;
                AddCrumb(parts[i], capPath, i == parts.Length - 1);
            }
        }
    }

    private Border BuildCapsule(BookmarkFolder folder, bool isRoot, List<BookmarkItem> linksToShow, bool showSubfolderChips, bool forceExpanded)
    {
        var collapsed = !forceExpanded && folder.IsCollapsed;
        var inner = new StackPanel();
        var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, collapsed ? 0 : 10) };

        var effectiveList = _globalViewMode == "list" ||
                            (_globalViewMode == "auto" && folder.ViewMode.Equals("list", StringComparison.OrdinalIgnoreCase));

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(MiniHeaderBtn("＋", "Add bookmark to this folder", (_, _) => ShowAddBookmarkDialog(folder.FullPath)));

        Button? moreBtn = null;
        moreBtn = MiniHeaderBtn("⋯", "Capsule display, layout & folder options", (_, _) =>
        {
            var menu = new ThemedOverflowMenu(248);
            menu.AddHeader("DISPLAY")
                .AddItem(
                    effectiveList ? "⊞  Switch to Icon Grid" : "☰  Switch to Compact List",
                    () =>
                    {
                        if (_globalViewMode != "auto")
                        {
                            _globalViewMode = "auto";
                            BookmarkStore.SetFolderMetadata(_rootFolder.FullPath, globalViewMode: "auto");
                        }
                        BookmarkStore.SetFolderMetadata(folder.FullPath, viewMode: effectiveList ? "grid" : "list");
                        _host.Vault.RefreshIndex();
                    })
                .AddItem("🎨  Color-code Border…", () =>
                {
                    var currentHex = folder.BorderColorHex ?? "#6366F1";
                    ColorPickerPopup.Show(moreBtn!, currentHex, newHex =>
                    {
                        BookmarkStore.SetFolderMetadata(folder.FullPath, borderColorHex: newHex);
                        Reload();
                    });
                });

            // Board Column Span pills (1x, 2x, 3x)
            var spanLbl = new TextBlock
            {
                Text = "Board Span",
                FontSize = 11,
                Margin = new Thickness(10, 4, 10, 2)
            };
            spanLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            menu.AddCustom(spanLbl);

            var spanRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 4) };
            for (var spIdx = 1; spIdx <= 3; spIdx++)
            {
                var spVal = spIdx;
                var active = folder.ColumnSpan == spVal;
                var pill = active
                    ? UiKit.PrimaryButton($"{spVal}×", (_, _) =>
                    {
                        menu.Close();
                        BookmarkStore.SetFolderMetadata(folder.FullPath, columnSpan: spVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 0))
                    : UiKit.SecondaryButton($"{spVal}×", (_, _) =>
                    {
                        menu.Close();
                        BookmarkStore.SetFolderMetadata(folder.FullPath, columnSpan: spVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 0));
                pill.Padding = new Thickness(8, 2, 8, 2);
                pill.FontSize = 11;
                spanRow.Children.Add(pill);
            }
            menu.AddCustom(spanRow);

            // Inner Columns pills (Auto, 2..6)
            var innerLbl = new TextBlock
            {
                Text = "Inner Columns",
                FontSize = 11,
                Margin = new Thickness(10, 2, 10, 2)
            };
            innerLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            menu.AddCustom(innerLbl);

            var innerRow = new WrapPanel { Margin = new Thickness(10, 0, 10, 6) };
            foreach (var ic in new[] { 0, 2, 3, 4, 5, 6 })
            {
                var icVal = ic;
                var active = folder.InnerColumns == icVal;
                var lbl = icVal == 0 ? "Auto" : icVal.ToString();
                var pill = active
                    ? UiKit.PrimaryButton(lbl, (_, _) =>
                    {
                        menu.Close();
                        BookmarkStore.SetFolderMetadata(folder.FullPath, innerColumns: icVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 4))
                    : UiKit.SecondaryButton(lbl, (_, _) =>
                    {
                        menu.Close();
                        BookmarkStore.SetFolderMetadata(folder.FullPath, innerColumns: icVal);
                        _host.Vault.RefreshIndex();
                    }, new Thickness(0, 0, 4, 4));
                pill.Padding = new Thickness(7, 2, 7, 2);
                pill.FontSize = 11;
                innerRow.Children.Add(pill);
            }
            menu.AddCustom(innerRow);

            menu.AddDivider().AddHeader("FOLDER")
                .AddItem("📁  New Subfolder…", () => PromptNewFolder(folder.FullPath));

            if (!isRoot)
            {
                var parentDir = Path.GetDirectoryName(folder.FullPath);
                if (!string.IsNullOrEmpty(parentDir) && !parentDir.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    var grandParent = Path.GetDirectoryName(parentDir);
                    if (!string.IsNullOrEmpty(grandParent))
                    {
                        menu.AddItem("↖  Move Up One Level", () =>
                        {
                            var moved = BookmarkStore.MoveFolder(folder.FullPath, grandParent);
                            if (moved != null)
                            {
                                if (_focusedFolderPath?.Equals(folder.FullPath, StringComparison.OrdinalIgnoreCase) == true)
                                    _focusedFolderPath = moved;
                                _host.Vault.RefreshIndex();
                                _host.ShowToast($"Moved \"{folder.Name}\" up one level");
                            }
                        });
                    }
                }

                menu.AddItem("📁  Move to Folder…", () => ShowMoveFolderDialog(folder));

                menu.AddItem("✎  Rename Folder…", () =>
                {
                    var next = ThemedDialog.Prompt(
                        Window.GetWindow(this),
                        "Rename Bookmark Folder",
                        "New folder name",
                        initialValue: folder.Name,
                        placeholder: "Folder name...",
                        confirmLabel: "Rename");
                    if (!string.IsNullOrWhiteSpace(next) && !next.Equals(folder.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        BookmarkStore.RenameFolder(folder.FullPath, next);
                        _host.Vault.RefreshIndex();
                        _host.ShowToast($"Renamed folder to: {next}");
                    }
                });

                menu.AddDivider();
                menu.AddItem("🗑  Delete Folder…", () =>
                {
                    var subCount = folder.EnumerateAllFolders().Count() - 1;
                    var msgLines = new List<string> { $"Permanently delete bookmark folder \"{folder.Name}\"?" };
                    if (folder.TotalLinkCount > 0 || subCount > 0)
                    {
                        msgLines.Add(string.Empty);
                        msgLines.Add("This will permanently remove:");
                        if (folder.TotalLinkCount > 0)
                            msgLines.Add($"• {folder.TotalLinkCount} bookmark link(s)");
                        if (subCount > 0)
                        {
                            var subNames = string.Join(", ", folder.Subfolders.Take(4).Select(s => s.Name));
                            if (folder.Subfolders.Count > 4) subNames += $", +{folder.Subfolders.Count - 4} more";
                            msgLines.Add($"• {subCount} nested subfolder(s) ({subNames})");
                        }
                    }
                    if (ThemedDialog.Confirm(
                        Window.GetWindow(this),
                        "Delete Bookmark Folder",
                        string.Join("\n", msgLines),
                        confirmLabel: "Delete Folder",
                        isDanger: true))
                    {
                        BookmarkStore.DeleteFolder(folder.FullPath);
                        if (_focusedFolderPath?.Equals(folder.FullPath, StringComparison.OrdinalIgnoreCase) == true)
                            _focusedFolderPath = null;
                        _host.Vault.RefreshIndex();
                        _host.ShowToast($"Deleted folder: {folder.Name}");
                    }
                }, isDanger: true);
            }

            menu.Show(moreBtn!);
        });
        moreBtn.FontWeight = FontWeights.Bold;
        controls.Children.Add(moreBtn);

        DockPanel.SetDock(controls, Dock.Right);
        hdr.Children.Add(controls);

        // Left side of header: Drag Handle (⋮⋮) + Collapse/Expand (▾/▸) + Color Dot + Title (+ count when collapsed)
        var leftHeader = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };

        var dragHandle = new TextBlock
        {
            Text = "⋮⋮",
            FontSize = 12.5,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.SizeAll,
            ToolTip = "Drag to reposition this folder capsule on the board"
        };
        dragHandle.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        DockPanel.SetDock(dragHandle, Dock.Left);
        leftHeader.Children.Add(dragHandle);

        var collapseBtn = MiniHeaderBtn(collapsed ? "▸" : "▾", collapsed ? "Expand folder" : "Collapse folder", (_, _) =>
        {
            BookmarkStore.SetFolderMetadata(folder.FullPath, isCollapsed: !folder.IsCollapsed);
            _host.Vault.RefreshIndex();
        });
        collapseBtn.Margin = new Thickness(0, 0, 4, 0);
        collapseBtn.Padding = new Thickness(4, 1, 4, 1);
        collapseBtn.FontSize = 12;
        DockPanel.SetDock(collapseBtn, Dock.Left);
        leftHeader.Children.Add(collapseBtn);

        var titleWrap = new DockPanel
        {
            LastChildFill = true,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = folder.Subfolders.Count > 0 ? Cursors.Hand : Cursors.SizeAll
        };
        if (folder.Subfolders.Count > 0 && showSubfolderChips)
        {
            titleWrap.ToolTip = "Click to open this folder and its subfolders · Drag to reposition";
            titleWrap.MouseLeftButtonUp += (_, _) => { _focusedFolderPath = folder.FullPath; RenderBoard(); };
        }
        if (!string.IsNullOrWhiteSpace(folder.BorderColorHex))
        {
            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = BrushFromHex(folder.BorderColorHex),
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
                Text = $" ({linksToShow.Count}{(folder.Subfolders.Count > 0 ? $" · {folder.Subfolders.Count} sub" : "")})",
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            };
            countTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            DockPanel.SetDock(countTb, Dock.Right);
            titleWrap.Children.Add(countTb);
        }
        var displayName = isRoot
            ? "Bookmarks Bar"
            : (!string.IsNullOrWhiteSpace(_searchBox.Text) && !string.IsNullOrEmpty(folder.RelativePath)
                ? folder.RelativePath.Replace('\\', '/')
                : folder.Name);
        var titleTb = new TextBlock
        {
            Text = displayName,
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

        // Links & Subfolder Chips (hidden when collapsed)
        if (!collapsed)
        {
            if (linksToShow.Count > 0)
            {
                if (folder.InnerColumns > 0)
                {
                    var uGrid = new UniformGrid { Columns = folder.InnerColumns };
                    foreach (var link in linksToShow)
                        uGrid.Children.Add(effectiveList ? BuildListRow(link) : BuildIconTile(link));
                    inner.Children.Add(uGrid);
                }
                else if (effectiveList)
                {
                    var listStack = new StackPanel();
                    foreach (var link in linksToShow)
                        listStack.Children.Add(BuildListRow(link));
                    inner.Children.Add(listStack);
                }
                else
                {
                    var iconWrap = new WrapPanel { Orientation = Orientation.Horizontal };
                    foreach (var link in linksToShow)
                        iconWrap.Children.Add(BuildIconTile(link));
                    inner.Children.Add(iconWrap);
                }
            }
            else if (!showSubfolderChips || folder.Subfolders.Count == 0)
            {
                var emptyLbl = new TextBlock { Text = "Empty folder — click ＋ to add a link", FontSize = 11.5, Margin = new Thickness(2, 4, 2, 4) };
                emptyLbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                inner.Children.Add(emptyLbl);
            }

            if (showSubfolderChips && folder.Subfolders.Count > 0)
            {
                var chipWrap = new WrapPanel { Margin = new Thickness(0, linksToShow.Count > 0 ? 10 : 2, 0, 0) };
                foreach (var sub in folder.Subfolders)
                    chipWrap.Children.Add(BuildSubfolderChip(sub));
                inner.Children.Add(chipWrap);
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
            Child = inner
        };
        capsule.SetResourceReference(Border.BackgroundProperty, "CardBrush");

        if (!string.IsNullOrWhiteSpace(folder.BorderColorHex))
        {
            capsule.BorderBrush = BrushFromHex(folder.BorderColorHex);
            capsule.BorderThickness = new Thickness(1.8);
        }
        else
        {
            capsule.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            capsule.BorderThickness = new Thickness(1);
        }

        // Wrap capsule with top/bottom insertion bars so folder drag shows clear "before / after" placement
        var wrapperStack = new StackPanel();
        wrapperStack.Children.Add(topInsertBar);
        wrapperStack.Children.Add(capsule);
        wrapperStack.Children.Add(bottomInsertBar);

        var outerHost = new Border { Background = Brushes.Transparent, Child = wrapperStack };
        AttachCapsuleDragSource(dragHandle, folder, capsule);
        AttachCapsuleDragSource(titleWrap, folder, capsule);
        AttachDropTarget(outerHost, capsule, topInsertBar, bottomInsertBar, folder.FullPath, isRoot ? "Bookmarks Bar" : folder.Name, folder.BorderColorHex);
        return outerHost;
    }

    private Button BuildSubfolderChip(BookmarkFolder sub)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrWhiteSpace(sub.BorderColorHex))
        {
            row.Children.Add(new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = BrushFromHex(sub.BorderColorHex),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var lbl = new TextBlock
        {
            Text = $"📁 {sub.Name} ({sub.TotalLinkCount}) ›",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        row.Children.Add(lbl);

        var chip = new Button
        {
            Content = row,
            Padding = new Thickness(9, 5, 9, 5),
            Margin = new Thickness(0, 0, 6, 6),
            BorderThickness = new Thickness(1.2),
            Cursor = Cursors.Hand,
            ToolTip = $"Open \"{sub.Name}\" ({sub.TotalLinkCount} link(s)) · Drop a bookmark here to move it inside"
        };
        chip.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
        if (!string.IsNullOrWhiteSpace(sub.BorderColorHex))
            chip.BorderBrush = BrushFromHex(sub.BorderColorHex);
        else
            chip.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");

        chip.ToolTip = $"Click to open \"{sub.Name}\" ({sub.TotalLinkCount} link(s)) · Drag onto board or another capsule to move · Right-click for options";
        chip.ContextMenu = BuildFolderChipContextMenu(sub);

        chip.Click += (_, _) =>
        {
            _focusedFolderPath = sub.FullPath;
            RenderBoard();
        };

        // Allow dragging a subfolder chip OUT of its parent onto another capsule or breadcrumb!
        AttachChipDragSource(chip, sub);

        // Allow dropping a bookmark OR another folder directly onto a subfolder chip!
        chip.AllowDrop = true;
        var targetPath = sub.FullPath;
        var targetName = sub.Name;
        chip.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(typeof(BookmarkItem)) ||
                (e.Data.GetData(typeof(BookmarkFolder)) is BookmarkFolder df &&
                 !df.FullPath.Equals(targetPath, StringComparison.OrdinalIgnoreCase) &&
                 !df.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase)))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        };
        chip.Drop += (_, e) =>
        {
            if (e.Data.GetData(typeof(BookmarkItem)) is BookmarkItem dragged)
            {
                e.Handled = true;
                var srcDir = Path.GetDirectoryName(dragged.FilePath) ?? string.Empty;
                if (!srcDir.Equals(targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    BookmarkStore.MoveBookmark(dragged, targetPath);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{dragged.Name}\" → {targetName}");
                }
            }
            else if (e.Data.GetData(typeof(BookmarkFolder)) is BookmarkFolder draggedFolder)
            {
                e.Handled = true;
                if (draggedFolder.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase)) return;
                var moved = BookmarkStore.MoveFolder(draggedFolder.FullPath, targetPath);
                if (moved != null)
                {
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved folder \"{draggedFolder.Name}\" inside \"{targetName}\"");
                }
            }
        };

        return chip;
    }

    private ContextMenu BuildFolderChipContextMenu(BookmarkFolder folder)
    {
        var menu = new ContextMenu();

        var openMi = new MenuItem { Header = "📂 Open Folder" };
        openMi.Click += (_, _) => { _focusedFolderPath = folder.FullPath; RenderBoard(); };
        menu.Items.Add(openMi);

        var parentDir = Path.GetDirectoryName(folder.FullPath);
        var grandParent = !string.IsNullOrEmpty(parentDir) ? Path.GetDirectoryName(parentDir) : null;
        if (!string.IsNullOrEmpty(grandParent) && !parentDir!.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            var upMi = new MenuItem { Header = "↖ Move Out to Parent" };
            upMi.Click += (_, _) =>
            {
                if (BookmarkStore.MoveFolder(folder.FullPath, grandParent) != null)
                {
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{folder.Name}\" out to parent");
                }
            };
            menu.Items.Add(upMi);
        }

        var moveToMi = new MenuItem { Header = "📁 Move to Folder…" };
        moveToMi.Click += (_, _) => ShowMoveFolderDialog(folder);
        menu.Items.Add(moveToMi);

        var renameMi = new MenuItem { Header = "✎ Rename…" };
        renameMi.Click += (_, _) =>
        {
            var next = ThemedDialog.Prompt(Window.GetWindow(this), "Rename Bookmark Folder", "New folder name", folder.Name, "Folder name...", "Rename");
            if (!string.IsNullOrWhiteSpace(next) && !next.Equals(folder.Name, StringComparison.OrdinalIgnoreCase))
            {
                BookmarkStore.RenameFolder(folder.FullPath, next);
                _host.Vault.RefreshIndex();
                _host.ShowToast($"Renamed folder to: {next}");
            }
        };
        menu.Items.Add(renameMi);

        return menu;
    }

    private void ShowMoveFolderDialog(BookmarkFolder folder)
    {
        Window? dlg = null;
        var sp = new StackPanel();
        var combo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
        var srcFull = Path.GetFullPath(folder.FullPath).TrimEnd('\\', '/');

        foreach (var candidate in _rootFolder.EnumerateAllFolders())
        {
            var candFull = Path.GetFullPath(candidate.FullPath).TrimEnd('\\', '/');
            if (candFull.Equals(srcFull, StringComparison.OrdinalIgnoreCase)) continue;
            if (candFull.StartsWith(srcFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;

            var label = string.IsNullOrEmpty(candidate.RelativePath) ? "🔖 All Bookmarks (Root)" : candidate.RelativePath.Replace('\\', '/');
            combo.Items.Add(new ComboBoxItem { Content = label, Tag = candidate.FullPath });
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;

        var field = UiKit.LabeledField($"Move \"{folder.Name}\" into:", combo);
        field.Margin = new Thickness(0, 0, 0, 14);
        sp.Children.Add(field);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        row.Children.Add(UiKit.PrimaryButton("Move Folder", (_, _) =>
        {
            if (combo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string destParent)
            {
                if (BookmarkStore.MoveFolder(folder.FullPath, destParent) != null)
                {
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{folder.Name}\"");
                }
            }
            dlg?.Close();
        }));
        sp.Children.Add(row);

        dlg = ThemedDialog.CreateModal(Window.GetWindow(this), "Move Bookmark Folder", sp, width: 420);
        dlg.ShowDialog();
    }

    private static void AttachChipDragSource(Button chip, BookmarkFolder folder)
    {
        Point? dragStart = null;
        chip.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(chip);
        chip.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || dragStart == null) return;
            var pos = e.GetPosition(chip);
            if (Math.Abs(pos.X - dragStart.Value.X) > 7 || Math.Abs(pos.Y - dragStart.Value.Y) > 7)
            {
                dragStart = null;
                chip.Opacity = 0.45;
                try { DragDrop.DoDragDrop(chip, new DataObject(typeof(BookmarkFolder), folder), DragDropEffects.Move); }
                finally { chip.Opacity = 1.0; }
            }
        };
    }

    private static void AttachCapsuleDragSource(UIElement element, BookmarkFolder folder, Border visualCapsule)
    {
        Point? dragStart = null;
        element.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(element);
        element.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || dragStart == null) return;
            var pos = e.GetPosition(element);
            if (Math.Abs(pos.X - dragStart.Value.X) > 7 || Math.Abs(pos.Y - dragStart.Value.Y) > 7)
            {
                dragStart = null;
                visualCapsule.Opacity = 0.45;
                try
                {
                    DragDrop.DoDragDrop(element, new DataObject(typeof(BookmarkFolder), folder), DragDropEffects.Move);
                }
                finally
                {
                    visualCapsule.Opacity = 1.0;
                }
            }
        };
    }

    private void AttachDropTarget(
        Border outerHost,
        Border capsule,
        Border topInsertBar,
        Border bottomInsertBar,
        string targetFolderPath,
        string displayName,
        string? originalColorHex)
    {
        void ResetVisuals()
        {
            topInsertBar.Visibility = Visibility.Collapsed;
            bottomInsertBar.Visibility = Visibility.Collapsed;
            if (!string.IsNullOrWhiteSpace(originalColorHex))
            {
                capsule.BorderBrush = BrushFromHex(originalColorHex);
                capsule.BorderThickness = new Thickness(1.8);
            }
            else
            {
                capsule.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                capsule.BorderThickness = new Thickness(1);
            }
        }

        outerHost.AllowDrop = true;
        outerHost.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(typeof(BookmarkItem)))
            {
                e.Effects = DragDropEffects.Move;
                topInsertBar.Visibility = Visibility.Collapsed;
                bottomInsertBar.Visibility = Visibility.Collapsed;
                capsule.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                capsule.BorderThickness = new Thickness(2.4);
                e.Handled = true;
            }
            else if (e.Data.GetData(typeof(BookmarkFolder)) is BookmarkFolder draggedFolder &&
                     !draggedFolder.FullPath.Equals(targetFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                e.Effects = DragDropEffects.Move;
                var pos = e.GetPosition(outerHost);
                var h = Math.Max(1.0, outerHost.ActualHeight);
                var canNestInside = !draggedFolder.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase);

                if (canNestInside && pos.Y >= h * 0.25 && pos.Y <= h * 0.75)
                {
                    // Middle 50%: nest dragged folder INSIDE this target folder
                    topInsertBar.Visibility = Visibility.Collapsed;
                    bottomInsertBar.Visibility = Visibility.Collapsed;
                    capsule.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                    capsule.BorderThickness = new Thickness(2.4);
                }
                else
                {
                    // Top 25% = insert before, Bottom 25% = insert after
                    var insertAfter = pos.Y >= h * 0.5;
                    topInsertBar.Visibility = insertAfter ? Visibility.Collapsed : Visibility.Visible;
                    bottomInsertBar.Visibility = insertAfter ? Visibility.Visible : Visibility.Collapsed;
                    if (!string.IsNullOrWhiteSpace(originalColorHex))
                    {
                        capsule.BorderBrush = BrushFromHex(originalColorHex);
                        capsule.BorderThickness = new Thickness(1.8);
                    }
                    else
                    {
                        capsule.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                        capsule.BorderThickness = new Thickness(1);
                    }
                }
                e.Handled = true;
            }
        };
        outerHost.DragLeave += (_, _) => ResetVisuals();
        outerHost.Drop += (_, e) =>
        {
            var pos = e.GetPosition(outerHost);
            var h = Math.Max(1.0, outerHost.ActualHeight);
            var isMiddleNest = pos.Y >= h * 0.25 && pos.Y <= h * 0.75;
            var insertAfter = pos.Y >= h * 0.5;
            ResetVisuals();

            if (e.Data.GetData(typeof(BookmarkItem)) is BookmarkItem draggedLink)
            {
                e.Handled = true;
                var srcDir = Path.GetDirectoryName(draggedLink.FilePath) ?? string.Empty;
                if (!srcDir.Equals(targetFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    BookmarkStore.MoveBookmark(draggedLink, targetFolderPath);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{draggedLink.Name}\" → {displayName}");
                }
            }
            else if (e.Data.GetData(typeof(BookmarkFolder)) is BookmarkFolder draggedFolder)
            {
                e.Handled = true;
                if (draggedFolder.FullPath.Equals(targetFolderPath, StringComparison.OrdinalIgnoreCase))
                    return;

                var isRootDragged = draggedFolder.FullPath.Equals(_rootFolder.FullPath, StringComparison.OrdinalIgnoreCase);
                if (isMiddleNest && !isRootDragged)
                {
                    var moved = BookmarkStore.MoveFolder(draggedFolder.FullPath, targetFolderPath);
                    if (moved != null)
                    {
                        _host.Vault.RefreshIndex();
                        _host.ShowToast($"Moved folder \"{draggedFolder.Name}\" inside \"{displayName}\"");
                    }
                }
                else
                {
                    BookmarkStore.ReorderCapsules(_displayedCapsuleFolders, draggedFolder.FullPath, targetFolderPath, insertAfter);
                    _host.Vault.RefreshIndex();
                    _host.ShowToast($"Moved \"{draggedFolder.Name}\" {(insertAfter ? "after" : "before")} \"{displayName}\"");
                }
            }
        };
    }

    private Button BuildIconTile(BookmarkItem item)
    {
        var iconHolder = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(11),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };
        iconHolder.SetResourceReference(Border.BackgroundProperty, "SubtleBrush");

        var letter = string.IsNullOrWhiteSpace(item.Name) ? "?" : item.Name[0].ToString().ToUpperInvariant();
        var monogram = new TextBlock
        {
            Text = letter,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        monogram.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        iconHolder.Child = monogram;

        FaviconCache.LoadFaviconAsync(_host.Vault.ActiveVault.RootPath, item.Url, img =>
        {
            iconHolder.Child = new Image
            {
                Source = img,
                Width = 28,
                Height = 28,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        });

        var label = new TextBlock
        {
            Text = item.Name,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 66,
            Margin = new Thickness(0, 5, 0, 0)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        var tileStack = new StackPanel { Width = 68, HorizontalAlignment = HorizontalAlignment.Center };
        tileStack.Children.Add(iconHolder);
        tileStack.Children.Add(label);

        var tooltip = string.IsNullOrWhiteSpace(item.Description)
            ? $"{item.Name}\n{item.Url}"
            : $"{item.Name}\n{item.Description}\n{item.Url}";

        var btn = new Button
        {
            Content = tileStack,
            Padding = new Thickness(4, 6, 4, 6),
            Margin = new Thickness(0, 0, 6, 6),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            ContextMenu = BuildItemContextMenu(item)
        };
        AttachDragSource(btn, item);
        btn.Click += (_, _) => _host.OpenLink(item.Url);
        return btn;
    }

    private Button BuildListRow(BookmarkItem item)
    {
        var iconHolder = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        iconHolder.SetResourceReference(Border.BackgroundProperty, "SubtleBrush");

        var letter = string.IsNullOrWhiteSpace(item.Name) ? "?" : item.Name[0].ToString().ToUpperInvariant();
        var monogram = new TextBlock
        {
            Text = letter,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        monogram.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        iconHolder.Child = monogram;

        FaviconCache.LoadFaviconAsync(_host.Vault.ActiveVault.RootPath, item.Url, img =>
        {
            iconHolder.Child = new Image
            {
                Source = img,
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        });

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

        if (!string.IsNullOrWhiteSpace(item.Description))
        {
            var descTb = new TextBlock
            {
                Text = item.Description,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            descTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            textStack.Children.Add(descTb);
        }

        var row = new DockPanel();
        DockPanel.SetDock(iconHolder, Dock.Left);
        row.Children.Add(iconHolder);
        row.Children.Add(textStack);

        var tooltip = string.IsNullOrWhiteSpace(item.Description)
            ? $"{item.Name}\n{item.Url}"
            : $"{item.Name}\n{item.Description}\n{item.Url}";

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
            ToolTip = tooltip,
            ContextMenu = BuildItemContextMenu(item)
        };
        AttachDragSource(btn, item);
        btn.Click += (_, _) => _host.OpenLink(item.Url);
        return btn;
    }

    private ContextMenu BuildItemContextMenu(BookmarkItem item)
    {
        var menu = new ContextMenu();

        var openMi = new MenuItem { Header = "↗ Open in Browser" };
        openMi.Click += (_, _) => _host.OpenLink(item.Url);
        menu.Items.Add(openMi);

        var copyMi = new MenuItem { Header = "📋 Copy URL" };
        copyMi.Click += (_, _) => { Clipboard.SetText(item.Url); _host.ShowToast("Copied URL"); };
        menu.Items.Add(copyMi);

        if (_host.IsPluginEnabled("lighthouse.plugin.launcher"))
        {
            var addToLauncherMi = new MenuItem { Header = "🚀 Add to App Launcher" };
            addToLauncherMi.Click += (_, _) => AddBookmarkToAppLauncher(item);
            menu.Items.Add(addToLauncherMi);
        }

        var editMi = new MenuItem { Header = "✎ Edit / Move..." };
        editMi.Click += (_, _) => ShowBookmarkDialog(item, Path.GetDirectoryName(item.FilePath) ?? _rootFolder.FullPath);
        menu.Items.Add(editMi);

        var moveUpMi = new MenuItem { Header = "↑ Move Earlier" };
        moveUpMi.Click += (_, _) => { if (BookmarkStore.ReorderBookmark(item, -1)) _host.Vault.RefreshIndex(); };
        menu.Items.Add(moveUpMi);

        var moveDownMi = new MenuItem { Header = "↓ Move Later" };
        moveDownMi.Click += (_, _) => { if (BookmarkStore.ReorderBookmark(item, 1)) _host.Vault.RefreshIndex(); };
        menu.Items.Add(moveDownMi);

        menu.Items.Add(new Separator());

        var delMi = new MenuItem { Header = "🗑 Delete" };
        delMi.Click += (_, _) =>
        {
            BookmarkStore.DeleteBookmark(item);
            _host.Vault.RefreshIndex();
            _host.ShowToast($"Deleted bookmark: {item.Name}");
        };
        menu.Items.Add(delMi);

        return menu;
    }

    private void AddBookmarkToAppLauncher(BookmarkItem item)
    {
        var rootPath = _host.Vault.ActiveVault.RootPath;
        if (string.IsNullOrWhiteSpace(rootPath)) return;

        var launcherRoot = Path.Combine(rootPath, "_launcher");
        var groups = new List<(string Label, string Dir)> { ("Quick Launch (Root)", launcherRoot) };
        if (Directory.Exists(launcherRoot))
        {
            foreach (var sub in Directory.GetDirectories(launcherRoot).OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(sub);
                if (name.StartsWith('.') || name.StartsWith('_')) continue;
                groups.Add((name, sub));
            }
        }

        string destDir = launcherRoot;
        string destName = "Quick Launch";
        if (groups.Count > 1)
        {
            Window? dlg = null;
            var sp = new StackPanel();
            var combo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
            foreach (var (lbl, dir) in groups)
                combo.Items.Add(new ComboBoxItem { Content = lbl, Tag = dir });
            combo.SelectedIndex = 0;

            var field = UiKit.LabeledField($"Add \"{item.Name}\" to Launcher group:", combo);
            field.Margin = new Thickness(0, 0, 0, 14);
            sp.Children.Add(field);

            var confirmed = false;
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
            row.Children.Add(UiKit.PrimaryButton("Add to Launcher", (_, _) =>
            {
                if (combo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string d)
                {
                    destDir = d;
                    destName = cbi.Content?.ToString() ?? "Quick Launch";
                    confirmed = true;
                }
                dlg?.Close();
            }));
            sp.Children.Add(row);

            dlg = ThemedDialog.CreateModal(Window.GetWindow(this), "Add to App Launcher", sp, width: 400);
            dlg.ShowDialog();
            if (!confirmed) return;
        }

        Directory.CreateDirectory(destDir);
        var appsFile = Path.Combine(destDir, "_apps.md");
        var descPart = string.IsNullOrWhiteSpace(item.Description) ? "" : $" | {item.Description.Trim()}";
        var line = $"- [{item.Name.Trim()}]({item.Url.Trim()}){descPart}";
        if (!File.Exists(appsFile))
        {
            var title = Path.GetFileName(destDir) == "_launcher" ? "Quick Launch" : Path.GetFileName(destDir);
            File.WriteAllText(appsFile, $"---\nview: grid\n---\n\n# {title}\n\n{line}\n");
        }
        else
        {
            var existing = File.ReadAllText(appsFile);
            if (!existing.EndsWith('\n')) existing += "\n";
            File.WriteAllText(appsFile, existing + line + "\n");
        }

        _host.Vault.RefreshIndex();
        _host.ShowToast($"Added \"{item.Name}\" to App Launcher ({destName})");
    }

    private void PromptNewFolder(string parentPath)
    {
        var name = ThemedDialog.Prompt(
            Window.GetWindow(this),
            "New Bookmark Folder",
            "Folder name",
            placeholder: "e.g. Cloud & Ops, Social, Reading...",
            confirmLabel: "Create Folder");

        if (string.IsNullOrWhiteSpace(name)) return;
        BookmarkStore.CreateSubfolder(parentPath, name);
        _host.Vault.RefreshIndex();
        _host.ShowToast($"Created folder: {name}");
    }

    private void ShowAddBookmarkDialog(string defaultFolderPath) =>
        ShowBookmarkDialog(existing: null, defaultFolderPath);

    private void ShowBookmarkDialog(BookmarkItem? existing, string defaultFolderPath)
    {
        Window? dlg = null;
        var sp = new StackPanel();

        var nameBox = UiKit.StyledTextBox("Link name (e.g. Azure Portal)...", 240);
        if (existing != null) nameBox.Text = existing.Name;
        var f1 = UiKit.LabeledField("Name", nameBox);
        f1.Margin = new Thickness(0, 0, 0, 8);
        sp.Children.Add(f1);

        var urlBox = UiKit.StyledTextBox("https://...", 240);
        if (existing != null) urlBox.Text = existing.Url;
        var f2 = UiKit.LabeledField("URL", urlBox);
        f2.Margin = new Thickness(0, 0, 0, 8);
        sp.Children.Add(f2);

        var descBox = UiKit.StyledTextBox("Short description (optional)...", 240);
        if (existing != null) descBox.Text = existing.Description;
        var f3 = UiKit.LabeledField("Description", descBox);
        f3.Margin = new Thickness(0, 0, 0, 8);
        sp.Children.Add(f3);

        var folderCombo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
        foreach (var f in _rootFolder.EnumerateAllFolders())
        {
            var label = string.IsNullOrEmpty(f.RelativePath) ? "Bookmarks Bar (Root)" : f.RelativePath.Replace('\\', '/');
            var cbi = new ComboBoxItem { Content = label, Tag = f.FullPath };
            folderCombo.Items.Add(cbi);
            if (f.FullPath.Equals(defaultFolderPath, StringComparison.OrdinalIgnoreCase))
                folderCombo.SelectedItem = cbi;
        }
        var f4 = UiKit.LabeledField("Folder Capsule", folderCombo);
        f4.Margin = new Thickness(0, 0, 0, 16);
        sp.Children.Add(f4);

        void Save()
        {
            var url = urlBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url)) return;
            var name = string.IsNullOrWhiteSpace(nameBox.Text) ? url : nameBox.Text.Trim();
            var targetFolder = (folderCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? defaultFolderPath;

            if (existing == null)
            {
                BookmarkStore.AddBookmark(targetFolder, name, url, descBox.Text);
                _host.ShowToast($"Added bookmark: {name}");
            }
            else
            {
                var currentFolder = Path.GetDirectoryName(existing.FilePath) ?? _rootFolder.FullPath;
                if (!targetFolder.Equals(currentFolder, StringComparison.OrdinalIgnoreCase))
                {
                    BookmarkStore.AddBookmark(targetFolder, name, url, descBox.Text);
                    BookmarkStore.DeleteBookmark(existing);
                }
                else
                {
                    BookmarkStore.UpdateBookmark(existing, name, url, descBox.Text);
                }
                _host.ShowToast($"Updated bookmark: {name}");
            }

            _host.Vault.RefreshIndex();
            dlg?.Close();
        }

        descBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        row.Children.Add(UiKit.PrimaryButton(existing == null ? "＋ Add Link" : "Save", (_, _) => Save()));
        sp.Children.Add(row);

        dlg = ThemedDialog.CreateModal(Window.GetWindow(this), existing == null ? "Add Bookmark" : "Edit Bookmark", sp, width: 450);
        dlg.Loaded += (_, _) => nameBox.Focus();
        dlg.ShowDialog();
    }

    private static void AttachDragSource(Button btn, BookmarkItem item)
    {
        Point? dragStart = null;
        btn.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(btn);
        btn.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || dragStart == null) return;
            var pos = e.GetPosition(btn);
            if (Math.Abs(pos.X - dragStart.Value.X) > 6 || Math.Abs(pos.Y - dragStart.Value.Y) > 6)
            {
                dragStart = null;
                DragDrop.DoDragDrop(btn, new DataObject(typeof(BookmarkItem), item), DragDropEffects.Move);
            }
        };
    }

    private void ShowImportDialog()
    {
        Window? dlg = null;
        var detected = BrowserBookmarkImporter.DetectInstalledBrowsers();

        var sp = new StackPanel();
        var intro = new TextBlock
        {
            Text = "Confirm the browser bookmarks file location below before importing. Folder hierarchy is preserved in _bookmarks/**/_links.md (duplicate URLs are skipped).",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        intro.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(intro);

        var sourceCombo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
        foreach (var src in detected)
            sourceCombo.Items.Add(new ComboBoxItem { Content = $"{src.BrowserName} ({src.ProfileName})", Tag = src.FilePath });
        sourceCombo.Items.Add(new ComboBoxItem { Content = "Custom Bookmarks file (JSON or HTML)...", Tag = "" });

        var pathBox = UiKit.StyledTextBox(@"C:\Users\...\Bookmarks or exported bookmarks.html", 300);
        var previewText = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 12), TextWrapping = TextWrapping.Wrap };
        previewText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        ImportedFolderNode? parsedPreview = null;

        void ValidateAndPreview()
        {
            parsedPreview = null;
            var p = pathBox.Text.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(p) || !File.Exists(p))
            {
                previewText.Text = "⚠ File not found at this location. Verify the path or pick a detected browser above.";
                return;
            }
            try
            {
                parsedPreview = BrowserBookmarkImporter.ParseFile(p);
                previewText.Text = $"✓ Verified: Found {parsedPreview.TotalLinks} link(s) across {parsedPreview.TotalFolders} folder(s).";
            }
            catch (Exception ex)
            {
                previewText.Text = $"⚠ Could not parse bookmarks file: {ex.Message}";
            }
        }

        sourceCombo.SelectionChanged += (_, _) =>
        {
            if (sourceCombo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string path && !string.IsNullOrEmpty(path))
                pathBox.Text = path;
        };
        pathBox.TextChanged += (_, _) => ValidateAndPreview();

        var srcField = UiKit.LabeledField("Detected Browser Profiles", sourceCombo);
        srcField.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(srcField);

        var pathRow = new DockPanel();
        var browseBtn = UiKit.SecondaryButton("Browse...", (_, _) =>
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Browser Bookmarks File (Chromium JSON or Exported HTML)",
                Filter = "Bookmarks files (Bookmarks;*.json;*.html;*.htm)|Bookmarks;*.json;*.html;*.htm|All files (*.*)|*.*"
            };
            if (ofd.ShowDialog(dlg) == true)
                pathBox.Text = ofd.FileName;
        }, new Thickness(8, 0, 0, 0));
        DockPanel.SetDock(browseBtn, Dock.Right);
        pathRow.Children.Add(browseBtn);
        pathRow.Children.Add(pathBox);

        var pathField = UiKit.LabeledField("Confirm Bookmarks File Location", pathRow);
        sp.Children.Add(pathField);
        sp.Children.Add(previewText);

        var destBox = UiKit.StyledTextBox("Leave blank for Root, or enter subfolder (e.g. Imported)", 240);
        var destField = UiKit.LabeledField("Import Into Subfolder (optional)", destBox);
        destField.Margin = new Thickness(0, 0, 0, 16);
        sp.Children.Add(destField);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        btnRow.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        btnRow.Children.Add(UiKit.PrimaryButton("⬇ Confirm & Import", (_, _) =>
        {
            if (parsedPreview == null)
            {
                ValidateAndPreview();
                if (parsedPreview == null) return;
            }
            var target = string.IsNullOrWhiteSpace(destBox.Text)
                ? _rootFolder.FullPath
                : BookmarkStore.CreateSubfolder(_rootFolder.FullPath, destBox.Text.Trim());

            var count = BrowserBookmarkImporter.WriteIntoVault(parsedPreview, target);
            _host.Vault.RefreshIndex();
            _host.ShowToast($"Imported {count} bookmark(s)!");
            dlg?.Close();
        }));
        sp.Children.Add(btnRow);

        sourceCombo.SelectedIndex = 0;
        ValidateAndPreview();

        dlg = ThemedDialog.CreateModal(Window.GetWindow(this), "Import Browser Bookmarks", sp, width: 520);
        dlg.ShowDialog();
    }

    private void ShowExportDialog()
    {
        Window? dlg = null;
        var detected = BrowserBookmarkImporter.DetectInstalledBrowsers();

        var sp = new StackPanel();
        var summary = new TextBlock
        {
            Text = $"Export all {_rootFolder.TotalLinkCount} bookmark(s) and nested folders from this vault back to your browser.",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        summary.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(summary);

        var targetCombo = new ComboBox { Padding = new Thickness(6, 5, 6, 5) };
        var defaultHtmlPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            $"Lighthouse-Bookmarks-{DateTime.Now:yyyyMMdd}.html");
        targetCombo.Items.Add(new ComboBoxItem { Content = "Universal Browser HTML (.html) — Edge, Chrome, Firefox, Brave, Safari", Tag = "html|" + defaultHtmlPath });
        foreach (var src in detected)
            targetCombo.Items.Add(new ComboBoxItem { Content = $"Direct Sync → {src.BrowserName} ({src.ProfileName}) [creates .bak backup]", Tag = "json|" + src.FilePath });

        var pathBox = UiKit.StyledTextBox(@"Path to export bookmarks (.html or Chromium Bookmarks file)...", 300);
        var noteText = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 6, 0, 14) };
        noteText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        var isDirectJson = false;

        void SyncMode()
        {
            if (targetCombo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
            {
                var parts = tag.Split('|', 2);
                isDirectJson = parts[0] == "json";
                pathBox.Text = parts[1];
                noteText.Text = isDirectJson
                    ? "⚠ Close the browser before direct sync so it doesn't overwrite the file. A timestamped .bak backup is created automatically."
                    : "✓ Recommended: Import this .html file via your browser's Bookmark Manager → Import Bookmarks.";
            }
        }

        targetCombo.SelectionChanged += (_, _) => SyncMode();

        var modeField = UiKit.LabeledField("Export Format / Target", targetCombo);
        modeField.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(modeField);

        var pathRow = new DockPanel();
        var browseBtn = UiKit.SecondaryButton("Browse...", (_, _) =>
        {
            var sfd = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Choose Export Location",
                FileName = Path.GetFileName(pathBox.Text),
                Filter = isDirectJson
                    ? "Chromium Bookmarks (Bookmarks;*.json)|Bookmarks;*.json|All files (*.*)|*.*"
                    : "Bookmarks HTML (*.html)|*.html|All files (*.*)|*.*"
            };
            if (sfd.ShowDialog(dlg) == true)
                pathBox.Text = sfd.FileName;
        }, new Thickness(8, 0, 0, 0));
        DockPanel.SetDock(browseBtn, Dock.Right);
        pathRow.Children.Add(browseBtn);
        pathRow.Children.Add(pathBox);

        sp.Children.Add(UiKit.LabeledField("Confirm Destination Path", pathRow));
        sp.Children.Add(noteText);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        btnRow.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        btnRow.Children.Add(UiKit.PrimaryButton("⬆ Confirm & Export", (_, _) =>
        {
            var dest = pathBox.Text.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(dest)) return;
            try
            {
                if (isDirectJson || !dest.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && !dest.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
                {
                    var backup = BrowserBookmarkImporter.WriteChromiumJsonWithBackup(_rootFolder, dest);
                    _host.ShowToast(backup != null
                        ? $"Exported to browser (backup saved: {Path.GetFileName(backup)})"
                        : $"Exported Chromium JSON to {Path.GetFileName(dest)}");
                }
                else
                {
                    var dir = Path.GetDirectoryName(dest);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(dest, BrowserBookmarkImporter.ExportToNetscapeHtml(_rootFolder));
                    _host.ShowToast($"Exported {_rootFolder.TotalLinkCount} bookmark(s) to {Path.GetFileName(dest)}");
                }
                dlg?.Close();
            }
            catch (Exception ex)
            {
                _host.ShowToast("Export failed: " + ex.Message);
            }
        }));
        sp.Children.Add(btnRow);

        targetCombo.SelectedIndex = 0;
        SyncMode();

        dlg = ThemedDialog.CreateModal(Window.GetWindow(this), "Export Bookmarks to Browser", sp, width: 530);
        dlg.ShowDialog();
    }

    private static Button MiniHeaderBtn(string symbol, string tip, RoutedEventHandler onClick)
    {
        var btn = new Button
        {
            Content = symbol,
            Padding = new Thickness(5, 2, 5, 2),
            Margin = new Thickness(2, 0, 0, 0),
            FontSize = 11.5,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tip
        };
        btn.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
        btn.Click += onClick;
        return btn;
    }

    private static Brush BrushFromHex(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { return Brushes.SteelBlue; }
    }
}
