using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using System.Windows.Threading;
using Lighthouse.App.Plugins;
using Lighthouse.App.Themes;
using Lighthouse.Core.Models;
using Lighthouse.Core.Plugins;
using Lighthouse.Core.Themes;
using Lighthouse.Core.Updates;
using Lighthouse.Core.Vault;
using Lighthouse.Plugin.Gtd;
using Lighthouse.Plugin.Para;
using lighthouse.plugin.MindMapper;
using Lighthouse.Plugin.Bookmarks;
using Lighthouse.Plugin.Launcher;
using Lighthouse.Plugin.Themes;
using Lighthouse.UI;
using Microsoft.Win32;

namespace Lighthouse.App.Shell;

public sealed class MainWindow : Window
{
    private readonly VaultEventBus _events;
    private readonly VaultService _vault;
    private readonly PluginHost _host;
    private readonly ThemeServiceHost _themeService;

    private readonly Button _hamburgerBtn;
    private readonly TextBlock _vaultPillText;
    private readonly StackPanel _navPanel;
    private readonly ContentControl _contentHost;
    private readonly Border _toastBanner;
    private readonly TextBlock _toastText;
    private readonly Button _toastUndoBtn;
    private readonly Button _toastUpdateBtn;
    private readonly DispatcherTimer _toastTimer;
    private ReleaseInfo? _availableUpdate;
    private readonly Button _maxRestoreBtn;
    private readonly Border _windowFrame;

    private string _activeViewId = "gtd.inbox";

    public MainWindow(VaultService vault, VaultEventBus events)
    {
        _events = events;
        _vault = vault;
        Title = "Lighthouse — GTD · PARA · MindMapper";
        Width = 1320;
        Height = 840;
        MinWidth = 960;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Icon = CreateLighthouseWindowIcon();
        SetResourceReference(BackgroundProperty, "SurfaceBrush");

        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });

        _host = new PluginHost(_vault, _events);

        // Initialize Theme Service
        _themeService = new ThemeServiceHost(_vault);
        _host.RegisterService<IThemeService>(_themeService);
        _themeService.ApplyTheme(_themeService.ActiveTheme, persist: false);

        // Register Core Shell Commands & Plugins Manager View
        _host.RegisterView(new PluginViewDescriptor
        {
            Id = "core.plugins",
            Title = "Plugins",
            Icon = "🔌",
            Section = NavSection.Tools,
            Order = 99,
            BadgeProvider = _ => _host.LoadedPlugins.Count.ToString(),
            CreateView = _ => new PluginsView(_host)
        });

        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.quick-capture",
            Title = "Quick Capture to Inbox",
            Category = "Core",
            ShortcutHint = "Ctrl+N",
            Execute = OpenQuickCapture
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.open-vscode",
            Title = "Open Active Vault in VS Code",
            Category = "Core",
            Execute = () => _host.OpenInVsCode(_vault.ActiveVault.RootPath)
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.toggle-theme",
            Title = "Toggle Light / Dark Theme",
            Category = "Core",
            Execute = ToggleTheme
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.refresh-vault",
            Title = "Refresh Vault Markdown Index",
            Category = "Core",
            ShortcutHint = "F5",
            Execute = () => { _vault.RefreshIndex(); _host.ShowToast("Vault index refreshed"); }
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.undo",
            Title = "Undo Last Committed Vault Action",
            Category = "Core",
            ShortcutHint = "Ctrl+Z",
            Execute = TryUndoVaultAction
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.global-search",
            Title = "Search Vault & All Enabled Plugins",
            Category = "Core",
            ShortcutHint = "Ctrl+F",
            Execute = OpenGlobalSearch
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.seed-starter",
            Title = "Seed Starter Example Items into Active Vault",
            Category = "Core",
            Execute = ConfirmAndSeedStarter
        });
        _host.RegisterCommand(new PluginCommand
        {
            Id = "core.check-updates",
            Title = "Check for Lighthouse Updates",
            Category = "Core",
            Execute = () => _ = CheckForUpdatesAsync(silent: false)
        });

        // Load Built-in Plugins + External DLL Plugins from /plugins
        _host.LoadPlugin(new GtdPlugin());
        _host.LoadPlugin(new ParaPlugin());
        _host.LoadPlugin(new MindMapperPlugin());
        _host.LoadPlugin(new BookmarksPlugin());
        _host.LoadPlugin(new LauncherPlugin());
        _host.LoadPlugin(new ThemePlugin());
        _host.LoadExternalPlugins();

        // Build Shell Layout (wrapped in frame border so maximized padding prevents clipping)
        var rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Integrated Custom Titlebar + Top Toolbar
        var topBorder = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 0, 6, 0)
        };
        topBorder.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        topBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        var topDock = new DockPanel { LastChildFill = false, VerticalAlignment = VerticalAlignment.Center };

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        _hamburgerBtn = HeaderBtn("☰", (_, _) => OpenHamburgerMenu(), "Menu — Vaults, VS Code, Appearance & Plugins");
        _hamburgerBtn.Margin = new Thickness(0, 0, 10, 0);
        _hamburgerBtn.Padding = new Thickness(9, 4, 9, 4);
        _hamburgerBtn.FontSize = 15;
        _hamburgerBtn.BorderThickness = new Thickness(0);
        _hamburgerBtn.Background = Brushes.Transparent;
        brand.Children.Add(_hamburgerBtn);

        brand.Children.Add(CreateLighthouseMark(22));
        var logo = new TextBlock { Text = "Lighthouse", FontSize = 17, FontWeight = FontWeights.Bold, Margin = new Thickness(7, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        logo.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        brand.Children.Add(logo);

        var verLabel = new TextBlock
        {
            Text = $"v{GitHubReleaseUpdater.GetCurrentVersion().ToString(3)}",
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Margin = new Thickness(0, 2, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        verLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        brand.Children.Add(verLabel);

        _vaultPillText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _vaultPillText.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        var vaultPillBtn = new Button
        {
            Content = _vaultPillText,
            Padding = new Thickness(9, 3, 9, 3),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            ToolTip = "Active vault (click to switch or manage)"
        };
        WindowChrome.SetIsHitTestVisibleInChrome(vaultPillBtn, true);
        vaultPillBtn.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
        vaultPillBtn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        vaultPillBtn.Click += (_, _) => OpenHamburgerMenu();
        brand.Children.Add(vaultPillBtn);

        DockPanel.SetDock(brand, Dock.Left);
        topDock.Children.Add(brand);

        var rightBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var capBtn = HeaderBtn("＋ Capture", (_, _) => OpenQuickCapture(), "Quick Capture to Inbox (Ctrl+N)");
        capBtn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
        capBtn.Foreground = Brushes.White;
        capBtn.BorderThickness = new Thickness(0);
        capBtn.FontWeight = FontWeights.SemiBold;
        rightBar.Children.Add(capBtn);
        rightBar.Children.Add(HeaderBtn("🔍 Search", (_, _) => OpenGlobalSearch(), "Global Search across enabled plugins (Ctrl+F)"));
        rightBar.Children.Add(HeaderBtn("⌘ Commands", (_, _) => OpenCommandPalette(), "Command Palette (Ctrl+K)"));

        // Visual separator before window controls
        var sep = new Border { Width = 1, Height = 20, Margin = new Thickness(10, 0, 4, 0) };
        sep.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
        rightBar.Children.Add(sep);

        rightBar.Children.Add(WindowCtrlBtn("─", (_, _) => WindowState = WindowState.Minimized, "Minimize"));
        _maxRestoreBtn = WindowCtrlBtn("☐", (_, _) => ToggleMaximize(), "Maximize / Restore");
        rightBar.Children.Add(_maxRestoreBtn);
        var closeBtn = WindowCtrlBtn("✕", (_, _) => Close(), "Close");
        closeBtn.MouseEnter += (_, _) => { closeBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DC2626")); closeBtn.Foreground = Brushes.White; };
        closeBtn.MouseLeave += (_, _) => { closeBtn.Background = Brushes.Transparent; closeBtn.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush"); };
        rightBar.Children.Add(closeBtn);

        DockPanel.SetDock(rightBar, Dock.Right);
        topDock.Children.Add(rightBar);

        topBorder.Child = topDock;
        Grid.SetRow(topBorder, 0);
        rootGrid.Children.Add(topBorder);

        // Body: Left Sidebar + Main Content
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sidebarBorder = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(10, 14, 10, 14) };
        sidebarBorder.SetResourceReference(Border.BackgroundProperty, "SidebarBrush");
        sidebarBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        _navPanel = new StackPanel();
        sidebarBorder.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _navPanel };
        Grid.SetColumn(sidebarBorder, 0);
        body.Children.Add(sidebarBorder);

        var contentOverlay = new Grid();
        _contentHost = new ContentControl();
        contentOverlay.Children.Add(_contentHost);

        // Toast Banner (with inline ↶ Undo button when a vault action is undoable)
        _toastText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
        _toastUndoBtn = new Button
        {
            Content = "↶ Undo",
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(12, 0, 0, 0),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Visibility = Visibility.Collapsed
        };
        _toastUndoBtn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
        _toastUndoBtn.Click += (_, _) => TryUndoVaultAction();

        _toastUpdateBtn = new Button
        {
            Content = "⬆ Upgrade",
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(10, 0, 0, 0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Visibility = Visibility.Collapsed
        };
        _toastUpdateBtn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
        _toastUpdateBtn.Click += (_, _) =>
        {
            if (_toastBanner != null) _toastBanner.Visibility = Visibility.Collapsed;
            var update = _availableUpdate;
            if (update != null) ShowUpdateDialog(update);
        };

        var toastRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        toastRow.Children.Add(_toastText);
        toastRow.Children.Add(_toastUndoBtn);
        toastRow.Children.Add(_toastUpdateBtn);

        _toastBanner = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B")),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 8, 12, 8),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 20, 20),
            Visibility = Visibility.Collapsed,
            Child = toastRow
        };
        contentOverlay.Children.Add(_toastBanner);

        Grid.SetColumn(contentOverlay, 1);
        body.Children.Add(contentOverlay);

        Grid.SetRow(body, 1);
        rootGrid.Children.Add(body);

        _windowFrame = new Border { BorderThickness = new Thickness(1), Child = rootGrid };
        _windowFrame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Content = _windowFrame;

        Loaded += async (_, _) =>
        {
            await Task.Delay(2000);
            await CheckForUpdatesAsync(silent: true);
        };

        StateChanged += (_, _) =>
        {
            var isMax = WindowState == WindowState.Maximized;
            _windowFrame.BorderThickness = isMax ? new Thickness(0) : new Thickness(1);
            _maxRestoreBtn.Content = isMax ? "❐" : "☐";
        };

        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        };

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _toastTimer.Tick += (_, _) => { _toastBanner.Visibility = Visibility.Collapsed; _toastTimer.Stop(); };

        // Wire Event Bus (non-blocking BeginInvoke prevents background FileSystemWatcher threads from deadlocking the UI)
        _events.VaultChanged += snap => Dispatcher.BeginInvoke(() => RenderSidebar(snap));
        _events.ActiveVaultSwitched += _ => Dispatcher.BeginInvoke(() =>
        {
            RefreshVaultSwitcher();
            NavigateTo(_activeViewId);
        });
        _events.NavigateRequested += (id, param) => Dispatcher.BeginInvoke(() => NavigateTo(id, param));
        _events.ToastRequested += msg => Dispatcher.BeginInvoke(() => ShowToast(msg));
        _host.PluginsChanged += () => Dispatcher.BeginInvoke(() =>
        {
            RenderSidebar(_vault.CurrentSnapshot);
            if (!_host.Views.Any(v => v.Id.Equals(_activeViewId, StringComparison.OrdinalIgnoreCase)))
                NavigateTo("core.plugins");
        });

        PreviewKeyDown += OnGlobalKeyDown;
        Closed += (_, _) => _vault.Dispose();

        RefreshVaultSwitcher();
        RenderSidebar(_vault.CurrentSnapshot);
        NavigateTo(_host.Views.Any(v => v.Id == "gtd.inbox") ? "gtd.inbox" : "core.plugins");
    }

    private void OnGlobalKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (ctrl && e.Key == Key.N) { OpenQuickCapture(); e.Handled = true; }
        else if (ctrl && e.Key == Key.F) { OpenGlobalSearch(); e.Handled = true; }
        else if (ctrl && e.Key == Key.K) { OpenCommandPalette(); e.Handled = true; }
        else if (e.Key == Key.F5) { _vault.RefreshIndex(); ShowToast("Vault refreshed"); e.Handled = true; }
        else if (ctrl && e.Key == Key.Z)
        {
            // Respect local text-editing undo inside TextBoxes and MindMapper's own canvas undo
            if (Keyboard.FocusedElement is TextBoxBase || _activeViewId == "tools.mindmapper")
                return;
            if (_vault.CanUndo)
            {
                TryUndoVaultAction();
                e.Handled = true;
            }
        }
    }

    private void TryUndoVaultAction()
    {
        if (!_vault.UndoLastAction())
            ShowToast("Nothing to undo");
    }

    private void ConfirmAndSeedStarter()
    {
        if (ThemedDialog.Confirm(
            this,
            "Seed Starter Examples",
            $"Add sample starter items (Core Responsibilities area, Set Up Lighthouse Workflow project, and 2 Inbox items) into \"{_vault.ActiveVault.Name}\"?",
            confirmLabel: "Seed Examples",
            isDanger: false))
        {
            _vault.SeedStarterContentIntoActiveVault();
        }
    }

    private void NavigateTo(string viewId, object? parameter = null)
    {
        var desc = _host.Views.FirstOrDefault(v => v.Id.Equals(viewId, StringComparison.OrdinalIgnoreCase));
        if (desc == null) return;

        if (!viewId.Equals(_activeViewId, StringComparison.OrdinalIgnoreCase) &&
            _contentHost.Content is Lighthouse.Plugin.Para.Views.ParaExplorerView para &&
            !para.CanNavigateAway())
        {
            return;
        }
        _activeViewId = desc.Id;
        _contentHost.Content = desc.CreateView(parameter);
        RenderSidebar(_vault.CurrentSnapshot);
    }

    private void RenderSidebar(VaultSnapshot snap)
    {
        _navPanel.Children.Clear();
        var sections = new (NavSection Sec, string Label)[]
        {
            (NavSection.Gtd, "GETTING THINGS DONE"),
            (NavSection.Para, "P.A.R.A. VAULT"),
            (NavSection.Tools, "TOOLS & PLUGINS")
        };

        foreach (var (sec, label) in sections)
        {
            var views = _host.Views.Where(v => v.Section == sec).OrderBy(v => v.Order).ToList();
            if (views.Count == 0) continue;

            var hdr = new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(10, 10, 6, 5)
            };
            hdr.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _navPanel.Children.Add(hdr);

            foreach (var v in views)
            {
                var isActive = v.Id.Equals(_activeViewId, StringComparison.OrdinalIgnoreCase);
                var badge = v.BadgeProvider?.Invoke(snap);

                var row = new DockPanel();
                if (!string.IsNullOrEmpty(badge))
                {
                    var pill = new Border
                    {
                        Background = isActive
                            ? new SolidColorBrush(Color.FromArgb(60, 255, 255, 255))
                            : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0")),
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(7, 1, 7, 1),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = badge,
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = isActive ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"))
                        }
                    };
                    DockPanel.SetDock(pill, Dock.Right);
                    row.Children.Add(pill);
                }

                var lbl = new TextBlock
                {
                    Text = $"{v.Icon}  {v.Title}",
                    FontSize = 13,
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (isActive) lbl.Foreground = Brushes.White;
                else lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                row.Children.Add(lbl);

                var btn = new Button
                {
                    Content = row,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 1, 0, 1),
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                if (isActive) btn.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                else btn.Background = Brushes.Transparent;

                var viewId = v.Id;
                btn.Click += (_, _) => NavigateTo(viewId);
                _navPanel.Children.Add(btn);
            }
        }
    }

    private void RefreshVaultSwitcher()
    {
        _vaultPillText.Text = _vault.ActiveVault.Name;
        Title = $"Lighthouse — {_vault.ActiveVault.Name}";
    }

    private void OpenHamburgerMenu()
    {
        Popup? popup = null;
        var sp = new StackPanel { Width = 250 };

        void AddSectionHeader(string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(8, 8, 8, 4)
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(tb);
        }

        void AddDivider()
        {
            var d = new Border { Height = 1, Margin = new Thickness(4, 6, 4, 4) };
            d.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
            sp.Children.Add(d);
        }

        void AddMenuItem(string label, Action action, bool bold = false)
        {
            var tb = new TextBlock
            {
                Text = label,
                FontSize = 13,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, bold ? "AccentBrush" : "TextPrimaryBrush");

            var btn = new Button
            {
                Content = tb,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 1, 0, 1),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            btn.Click += (_, _) =>
            {
                if (popup != null) popup.IsOpen = false;
                action();
            };
            sp.Children.Add(btn);
        }

        AddSectionHeader("VAULTS");
        foreach (var v in _vault.Settings.Vaults)
        {
            var isCurrent = v.Id == _vault.ActiveVault.Id;
            var isLocked = !isCurrent && _vault.IsVaultLockedByAnotherInstance(v.RootPath);
            var vid = v.Id;
            var vName = v.Name;
            var label = isCurrent
                ? $"✓  {v.Name}"
                : isLocked
                    ? $"🔒  {v.Name} (In Use)"
                    : $"     {v.Name}";
            AddMenuItem(label, () =>
            {
                if (isLocked || !_vault.TrySwitchVault(vid))
                    ShowToast($"Workspace \"{vName}\" is already open in another Lighthouse window.");
            }, bold: isCurrent);
        }
        AddMenuItem("✎  Rename Active Vault…", RenameActiveVault);
        AddMenuItem("＋  Add / Open Vault Folder…", AddNewVault);

        AddDivider();
        AddSectionHeader("WORKSPACE");
        if (_vault.CanUndo)
            AddMenuItem($"↶  Undo: {_vault.LastUndoDescription}", TryUndoVaultAction, bold: true);
        AddMenuItem("🏷  Manage @Contexts…", ManageVaultContexts);
        AddMenuItem("📝  Open Vault in VS Code", () => _host.OpenInVsCode(_vault.ActiveVault.RootPath));
        AddMenuItem("🔄  Refresh Vault Index (F5)", () => { _vault.RefreshIndex(); ShowToast("Vault refreshed"); });
        AddMenuItem("🌱  Seed Starter Examples…", ConfirmAndSeedStarter);

        AddDivider();
        AddSectionHeader("APPEARANCE & SYSTEM");
        AddMenuItem(_themeService.ActiveTheme.IsDark ? "☀  Switch to Light Mode" : "🌙  Switch to Dark Mode", ToggleTheme);
        if (_host.IsPluginEnabled(ThemePlugin.PluginId))
            AddMenuItem("🎨  Theme Studio", () => NavigateTo("tools.themes"));
        AddMenuItem("🔌  Manage Plugins", () => NavigateTo("core.plugins"));
        var curVerStr = GitHubReleaseUpdater.GetCurrentVersion().ToString(3);
        AddMenuItem(
            _availableUpdate != null ? $"⬆  Update Available (v{_availableUpdate.Version})…" : $"🔄  Check for Updates… (v{curVerStr})",
            () =>
            {
                if (_availableUpdate != null) ShowUpdateDialog(_availableUpdate);
                else _ = CheckForUpdatesAsync(silent: false);
            },
            bold: _availableUpdate != null);

        var verFooter = new TextBlock
        {
            Text = $"Lighthouse v{curVerStr}",
            FontSize = 11,
            Margin = new Thickness(10, 6, 10, 2)
        };
        verFooter.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(verFooter);

        var border = new Border
        {
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            Margin = new Thickness(8),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.28, Color = Colors.Black },
            Child = sp
        };
        border.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        popup = new Popup
        {
            PlacementTarget = _hamburgerBtn,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = border
        };
        popup.IsOpen = true;
    }

    internal static VaultEntry? ShowWorkspaceLockedDialog(VaultService vault, VaultEntry lockedVault)
    {
        VaultEntry? chosen = null;
        Window? dlg = null;
        var sp = new StackPanel();

        var msg = new TextBlock
        {
            Text = $"The workspace \"{lockedVault.Name}\" is already open in another Lighthouse window:\n{lockedVault.RootPath}\n\nTwo instances of Lighthouse cannot share the same workspace simultaneously. Choose an inactive workspace, create a new one, or exit.",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        };
        msg.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        sp.Children.Add(msg);

        var otherVaults = vault.Settings.Vaults
            .Where(v => !v.Id.Equals(lockedVault.Id, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (otherVaults.Count > 0)
        {
            var lbl = new TextBlock
            {
                Text = "OTHER CONFIGURED WORKSPACES",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(lbl);

            foreach (var v in otherVaults)
            {
                var inUse = vault.IsVaultLockedByAnotherInstance(v.RootPath);
                var rowContent = new StackPanel();
                var titleTb = new TextBlock
                {
                    Text = inUse ? $"🔒  {v.Name} (In Use)" : $"📁  {v.Name}",
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold
                };
                titleTb.SetResourceReference(TextBlock.ForegroundProperty, inUse ? "TextMutedBrush" : "TextPrimaryBrush");
                var pathTb = new TextBlock
                {
                    Text = v.RootPath,
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                pathTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                rowContent.Children.Add(titleTb);
                rowContent.Children.Add(pathTb);

                var capVault = v;
                var vBtn = new Button
                {
                    Content = rowContent,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 6),
                    BorderThickness = new Thickness(1),
                    IsEnabled = !inUse,
                    Opacity = inUse ? 0.5 : 1.0,
                    Cursor = inUse ? Cursors.Arrow : Cursors.Hand
                };
                vBtn.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
                vBtn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
                vBtn.Click += (_, _) =>
                {
                    chosen = capVault;
                    dlg?.Close();
                };
                sp.Children.Add(vBtn);
            }
        }

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        btnRow.Children.Add(UiKit.SecondaryButton("Exit", (_, _) =>
        {
            chosen = null;
            dlg?.Close();
        }, new Thickness(0, 0, 8, 0)));

        btnRow.Children.Add(UiKit.PrimaryButton("＋ Create New Workspace…", (_, _) =>
        {
            var folderDlg = new OpenFolderDialog { Title = "Choose folder for new Lighthouse workspace" };
            if (folderDlg.ShowDialog() != true) return;
            if (vault.IsVaultLockedByAnotherInstance(folderDlg.FolderName))
            {
                ThemedDialog.Confirm(dlg, "Workspace In Use", "That folder is already open in another Lighthouse window.", confirmLabel: "OK");
                return;
            }
            var defaultName = System.IO.Path.GetFileName(folderDlg.FolderName.TrimEnd('\\', '/'));
            if (string.IsNullOrWhiteSpace(defaultName)) defaultName = "Workspace";
            var name = ThemedDialog.Prompt(
                dlg,
                "New Workspace Name",
                "Display name for this workspace",
                initialValue: defaultName,
                placeholder: "e.g. Personal, Client, Sandbox...",
                confirmLabel: "Create & Open");
            if (string.IsNullOrWhiteSpace(name)) return;

            chosen = vault.AddVault(name, folderDlg.FolderName);
            dlg?.Close();
        }));
        sp.Children.Add(btnRow);

        dlg = ThemedDialog.CreateModal(null, "Workspace Already Open", sp, width: 500);
        dlg.ShowDialog();
        return chosen;
    }

    private void RenameActiveVault()
    {
        var current = _vault.ActiveVault;
        var next = ThemedDialog.Prompt(
            this,
            "Rename Vault",
            "New display name for this vault",
            initialValue: current.Name,
            placeholder: "e.g. Work, Personal, Client...",
            confirmLabel: "Save");

        if (!string.IsNullOrWhiteSpace(next))
            _vault.RenameVault(current.Id, next);
    }

    private void ManageVaultContexts()
    {
        Window? dlg = null;
        var sp = new StackPanel();
        var hint = new TextBlock
        {
            Text = "Customize the default @Contexts suggested in dropdowns for this vault (comma or newline separated). Any custom @context you type on a task is also auto-discovered.",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(hint);

        var tb = UiKit.StyledTextBox("@deepwork, @comms, @1on1, @review...", 300);
        tb.AcceptsReturn = true;
        tb.TextWrapping = TextWrapping.Wrap;
        tb.MinHeight = 85;
        tb.VerticalContentAlignment = VerticalAlignment.Top;
        tb.Text = string.Join("\n", _vault.CurrentSnapshot.Config.Contexts);
        var field = UiKit.LabeledField($"Saved @Contexts for {_vault.ActiveVault.Name}", tb);
        field.Margin = new Thickness(0, 0, 0, 14);
        sp.Children.Add(field);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        btnRow.Children.Add(UiKit.SecondaryButton("Cancel", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0)));
        btnRow.Children.Add(UiKit.PrimaryButton("💾 Save @Contexts", (_, _) =>
        {
            var entries = tb.Text.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            _vault.UpdateVaultContexts(entries);
            dlg?.Close();
        }));
        sp.Children.Add(btnRow);

        dlg = ThemedDialog.CreateModal(this, "Manage Vault @Contexts", sp, width: 450);
        dlg.Loaded += (_, _) => tb.Focus();
        dlg.ShowDialog();
    }

    private void AddNewVault()
    {
        var dlg = new OpenFolderDialog { Title = "Select or Create a Folder for the New Markdown Vault" };
        if (dlg.ShowDialog(this) != true) return;
        if (_vault.IsVaultLockedByAnotherInstance(dlg.FolderName))
        {
            ShowToast("That workspace is already open in another Lighthouse window.");
            return;
        }
        var name = System.IO.Path.GetFileName(dlg.FolderName.TrimEnd('\\', '/'));
        if (string.IsNullOrWhiteSpace(name)) name = "Vault";
        _vault.AddVault(name, dlg.FolderName);
        RefreshVaultSwitcher();
        ShowToast($"Switched to vault: {name}");
    }

    private void OpenQuickCapture()
    {
        var dlg = new QuickCaptureDialog(_vault, this);
        dlg.ShowDialog();
    }

    private void OpenGlobalSearch()
    {
        var dlg = new GlobalSearchDialog(_host, this);
        dlg.ShowDialog();
    }

    private void OpenCommandPalette()
    {
        var dlg = new CommandPaletteDialog(_host.Commands, this);
        dlg.ShowDialog();
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ToggleTheme()
    {
        var next = _themeService.ActiveTheme.IsDark ? "Clean Light" : "Dark Studio";
        _themeService.ApplyThemeByName(next);
        ShowToast($"Theme: {_themeService.ActiveTheme.Name}");
    }

    private void ShowToast(string message, bool showUpdateAction = false)
    {
        _toastText.Text = message;
        var showUndo = !showUpdateAction && _vault.CanUndo && !message.StartsWith("Undid:", StringComparison.OrdinalIgnoreCase);
        _toastUndoBtn.Visibility = showUndo ? Visibility.Visible : Visibility.Collapsed;
        _toastUpdateBtn.Visibility = showUpdateAction && _availableUpdate != null ? Visibility.Visible : Visibility.Collapsed;
        _toastBanner.Visibility = Visibility.Visible;
        _toastTimer.Interval = TimeSpan.FromSeconds(showUpdateAction ? 7.0 : (showUndo ? 5.0 : 2.8));
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        try
        {
            if (!silent)
                ShowToast("Checking for updates…");

            var release = await GitHubReleaseUpdater.CheckForUpdateAsync();
            if (release != null)
            {
                _availableUpdate = release;
                if (silent)
                    ShowToast($"Lighthouse v{release.Version} is available", showUpdateAction: true);
                else
                    ShowUpdateDialog(release);
            }
            else if (!silent)
            {
                var cur = GitHubReleaseUpdater.GetCurrentVersion();
                ShowToast($"You're up to date (v{cur.ToString(3)})");
            }
        }
        catch (Exception ex)
        {
            if (!silent)
                ShowToast($"Update check failed: {ex.Message}");
        }
    }

    private void ShowUpdateDialog(ReleaseInfo release)
    {
        Window? dlg = null;
        var cur = GitHubReleaseUpdater.GetCurrentVersion();
        var sp = new StackPanel();

        var summary = new TextBlock
        {
            Text = $"A new version of Lighthouse is available: v{release.Version} (current: v{cur.ToString(3)}).",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        summary.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        sp.Children.Add(summary);

        if (!string.IsNullOrWhiteSpace(release.Notes))
        {
            var notesBox = new TextBox
            {
                Text = release.Notes.Trim(),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = 180,
                Padding = new Thickness(10, 8, 10, 8),
                BorderThickness = new Thickness(1),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 12)
            };
            notesBox.SetResourceReference(Control.BackgroundProperty, "InputBrush");
            notesBox.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
            notesBox.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
            sp.Children.Add(notesBox);
        }

        var statusTb = new TextBlock
        {
            Text = string.Empty,
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 8),
            Visibility = Visibility.Collapsed
        };
        statusTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        sp.Children.Add(statusTb);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Button? upgradeBtn = null;
        Button? laterBtn = null;

        if (!string.IsNullOrWhiteSpace(release.HtmlUrl))
        {
            row.Children.Add(UiKit.SecondaryButton("🌐 View on GitHub", (_, _) => _host.OpenLink(release.HtmlUrl), new Thickness(0, 0, 8, 0)));
        }

        laterBtn = UiKit.SecondaryButton("Later", (_, _) => dlg?.Close(), new Thickness(0, 0, 8, 0));
        row.Children.Add(laterBtn);

        upgradeBtn = UiKit.PrimaryButton($"⬆ Upgrade to v{release.Version}", async (_, _) =>
        {
            upgradeBtn!.IsEnabled = false;
            laterBtn!.IsEnabled = false;
            statusTb.Visibility = Visibility.Visible;
            statusTb.Text = "Preparing update…";

            try
            {
                var shouldShutdown = await GitHubReleaseUpdater.DownloadAndLaunchUpgradeAsync(
                    release,
                    msg => Dispatcher.BeginInvoke(() => statusTb.Text = msg));

                if (shouldShutdown)
                {
                    dlg?.Close();
                    Application.Current?.Shutdown();
                }
                else
                {
                    dlg?.Close();
                }
            }
            catch (Exception ex)
            {
                statusTb.Text = $"Upgrade failed: {ex.Message}";
                upgradeBtn.IsEnabled = true;
                laterBtn.IsEnabled = true;
            }
        });
        row.Children.Add(upgradeBtn);
        sp.Children.Add(row);

        dlg = ThemedDialog.CreateModal(this, $"Update Available — {release.Title}", sp, width: 500);
        dlg.ShowDialog();
    }

    private static Button HeaderBtn(string text, RoutedEventHandler onClick, string? tip = null)
    {
        var btn = new Button
        {
            Content = text,
            Padding = new Thickness(11, 5, 11, 5),
            Margin = new Thickness(6, 0, 0, 0),
            FontSize = 12.5,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(1),
            ToolTip = tip
        };
        WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        btn.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
        btn.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        btn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        btn.Click += onClick;
        return btn;
    }

    private static Button WindowCtrlBtn(string symbol, RoutedEventHandler onClick, string tip)
    {
        var btn = new Button
        {
            Content = symbol,
            Width = 36,
            Height = 32,
            Margin = new Thickness(2, 0, 0, 0),
            FontSize = 13,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            ToolTip = tip
        };
        WindowChrome.SetIsHitTestVisibleInChrome(btn, true);
        btn.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        btn.Click += onClick;
        return btn;
    }

    private static Viewbox CreateLighthouseMark(double size)
    {
        var canvas = new Canvas { Width = 32, Height = 32 };

        // Light beams (amber glow)
        var beamBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
        canvas.Children.Add(new System.Windows.Shapes.Polygon
        {
            Points = new PointCollection { new(12, 8), new(2, 4), new(2, 12) },
            Fill = beamBrush,
            Opacity = 0.75
        });
        canvas.Children.Add(new System.Windows.Shapes.Polygon
        {
            Points = new PointCollection { new(20, 8), new(30, 4), new(30, 12) },
            Fill = beamBrush,
            Opacity = 0.75
        });

        // Lantern dome & room
        var accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4F46E5"));
        canvas.Children.Add(new System.Windows.Shapes.Polygon
        {
            Points = new PointCollection { new(16, 2), new(11.5, 6), new(20.5, 6) },
            Fill = accent
        });
        canvas.Children.Add(new System.Windows.Shapes.Rectangle
        {
            Width = 7,
            Height = 4.5,
            Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE68A")),
            Stroke = accent,
            StrokeThickness = 1
        });
        Canvas.SetLeft(canvas.Children[^1], 12.5);
        Canvas.SetTop(canvas.Children[^1], 6);

        // Tower body
        canvas.Children.Add(new System.Windows.Shapes.Polygon
        {
            Points = new PointCollection { new(12.5, 10.5), new(19.5, 10.5), new(22, 27), new(10, 27) },
            Fill = accent
        });

        // White stripe on tower
        canvas.Children.Add(new System.Windows.Shapes.Polygon
        {
            Points = new PointCollection { new(11.8, 16), new(20.2, 16), new(20.8, 20.5), new(11.2, 20.5) },
            Fill = Brushes.White
        });

        // Base
        var baseRect = new System.Windows.Shapes.Rectangle
        {
            Width = 18,
            Height = 3,
            RadiusX = 1.5,
            RadiusY = 1.5,
            Fill = accent
        };
        Canvas.SetLeft(baseRect, 7);
        Canvas.SetTop(baseRect, 27);
        canvas.Children.Add(baseRect);

        return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    private static ImageSource CreateLighthouseWindowIcon()
    {
        var group = new DrawingGroup();
        var accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4F46E5"));
        var amber = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
        var lantern = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE68A"));

        group.Children.Add(new GeometryDrawing(amber, null, Geometry.Parse("M 12,8 L 2,4 L 2,12 Z")));
        group.Children.Add(new GeometryDrawing(amber, null, Geometry.Parse("M 20,8 L 30,4 L 30,12 Z")));
        group.Children.Add(new GeometryDrawing(accent, null, Geometry.Parse("M 16,2 L 11.5,6 L 20.5,6 Z")));
        group.Children.Add(new GeometryDrawing(lantern, new Pen(accent, 1), new RectangleGeometry(new Rect(12.5, 6, 7, 4.5))));
        group.Children.Add(new GeometryDrawing(accent, null, Geometry.Parse("M 12.5,10.5 L 19.5,10.5 L 22,27 L 10,27 Z")));
        group.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse("M 11.8,16 L 20.2,16 L 20.8,20.5 L 11.2,20.5 Z")));
        group.Children.Add(new GeometryDrawing(accent, null, new RectangleGeometry(new Rect(7, 27, 18, 3), 1.5, 1.5)));

        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    // ==================== WM_GETMINMAXINFO (Taskbar-Safe Maximize) ====================

    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmGetMinMaxInfo)
        {
            var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    var rcWork = info.rcWork;
                    var rcMonitor = info.rcMonitor;
                    mmi.ptMaxPosition.x = Math.Abs(rcWork.left - rcMonitor.left);
                    mmi.ptMaxPosition.y = Math.Abs(rcWork.top - rcMonitor.top);
                    mmi.ptMaxSize.x = Math.Abs(rcWork.right - rcWork.left);
                    mmi.ptMaxSize.y = Math.Abs(rcWork.bottom - rcWork.top);
                    Marshal.StructureToPtr(mmi, lParam, true);
                    handled = true;
                }
            }
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect { public int left; public int top; public int right; public int bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public WinPoint ptReserved;
        public WinPoint ptMaxSize;
        public WinPoint ptMaxPosition;
        public WinPoint ptMinTrackSize;
        public WinPoint ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int cbSize;
        public WinRect rcMonitor;
        public WinRect rcWork;
        public uint dwFlags;
    }
}
