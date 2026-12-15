using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lighthouse.Core.Plugins;
using Lighthouse.Core.Themes;
using Lighthouse.UI;

namespace Lighthouse.Plugin.Themes;

public sealed class ThemeStudioView : UserControl
{
    private readonly IPluginHost _host;
    private readonly IThemeService? _themes;

    private readonly WrapPanel _builtInGallery;
    private readonly WrapPanel _customGallery;
    private readonly TextBlock _customHeader;

    private readonly Slider _hueSlider;
    private readonly Border _hueSwatch;
    private readonly TextBlock _hueLabel;
    private readonly ComboBox _harmonyCombo;
    private readonly CheckBox _darkModeCheck;
    private readonly TextBox _themeNameBox;
    private readonly WrapPanel _previewSwatches;

    private AppTheme _draftTheme;
    private bool _suppressControls;

    public ThemeStudioView(IPluginHost host)
    {
        _host = host;
        _themes = host.GetService<IThemeService>();
        _draftTheme = (_themes?.ActiveTheme ?? AppTheme.BuiltIn[0]).Clone();

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(24, 20, 24, 24)
        };

        var sp = new StackPanel { MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };

        sp.Children.Add(UiKit.PageHeader(
            "Theme Studio — Color Theory & Palettes",
            "Consistent 60-30-10 color palettes across Lighthouse's title bar, sidebar, cards, and plugins."));

        // --- Section 1: Color Theory Generator ---
        var genStack = new StackPanel();
        var genTitle = new TextBlock { Text = "✨ Color-Theory Theme Generator", FontSize = 15.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
        genTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        genStack.Children.Add(genTitle);

        // Hue rainbow bar + slider
        var hueRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        hueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _hueSwatch = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 10, 0) };
        Grid.SetColumn(_hueSwatch, 0);
        hueRow.Children.Add(_hueSwatch);

        var sliderStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var rainbow = new Border
        {
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(4, 0, 4, 4),
            Background = CreateRainbowBrush()
        };
        sliderStack.Children.Add(rainbow);

        _hueSlider = new Slider
        {
            Minimum = 0,
            Maximum = 359,
            Value = _draftTheme.BaseHue ?? 225,
            TickFrequency = 1,
            IsSnapToTickEnabled = true
        };
        _hueSlider.ValueChanged += (_, _) => UpdateHueReadoutAndPreview();
        sliderStack.Children.Add(_hueSlider);
        Grid.SetColumn(sliderStack, 1);
        hueRow.Children.Add(sliderStack);

        _hueLabel = new TextBlock { MinWidth = 110, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
        _hueLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(_hueLabel, 2);
        hueRow.Children.Add(_hueLabel);
        genStack.Children.Add(hueRow);

        // Harmony + Dark Mode + Action buttons
        var controlsRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 12), VerticalAlignment = VerticalAlignment.Center };

        _harmonyCombo = new ComboBox { Width = 175, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 12, 6) };
        foreach (var h in new[]
                 {
                     ColorHarmony.Analogous,
                     ColorHarmony.Monochromatic,
                     ColorHarmony.Complementary,
                     ColorHarmony.SplitComplementary,
                     ColorHarmony.Triadic,
                     ColorHarmony.Tetradic
                 })
            _harmonyCombo.Items.Add(h);
        _harmonyCombo.SelectedItem = _draftTheme.Harmony ?? ColorHarmony.Analogous;
        _harmonyCombo.SelectionChanged += (_, _) => GenerateFromControls(applyLive: true);
        controlsRow.Children.Add(UiKit.LabeledField("Color Harmony", _harmonyCombo));

        _darkModeCheck = new CheckBox
        {
            Content = "Dark Mode (softened saturation)",
            IsChecked = _draftTheme.IsDark,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 14, 11)
        };
        _darkModeCheck.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        _darkModeCheck.Click += (_, _) => GenerateFromControls(applyLive: true);
        controlsRow.Children.Add(_darkModeCheck);

        var randomizeHarmonyBtn = UiKit.PrimaryButton("🎲 Randomize in Harmony", (_, _) =>
        {
            _suppressControls = true;
            _hueSlider.Value = Random.Shared.Next(0, 360);
            _suppressControls = false;
            UpdateHueReadoutOnly();
            GenerateFromControls(applyLive: true);
        }, new Thickness(0, 14, 8, 6));
        randomizeHarmonyBtn.ToolTip = "Pick a new random palette constrained to the selected Color Harmony space";
        controlsRow.Children.Add(randomizeHarmonyBtn);

        var surpriseBtn = UiKit.SecondaryButton("✨ Surprise Me (Any Harmony)", (_, _) =>
        {
            var rng = Random.Shared;
            _suppressControls = true;
            _hueSlider.Value = rng.Next(0, 360);
            _harmonyCombo.SelectedIndex = rng.Next(0, _harmonyCombo.Items.Count);
            _suppressControls = false;
            UpdateHueReadoutOnly();
            GenerateFromControls(applyLive: true);
        }, new Thickness(0, 14, 8, 6));
        controlsRow.Children.Add(surpriseBtn);

        genStack.Children.Add(controlsRow);

        var swatchHint = new TextBlock
        {
            Text = "CLICK ANY COLOR BELOW TO CUSTOMIZE IT (HSL + HARMONY PICKER)",
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 2, 0, 6)
        };
        swatchHint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        genStack.Children.Add(swatchHint);

        // Interactive clickable color token swatches
        _previewSwatches = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        genStack.Children.Add(_previewSwatches);

        // Name + Save Custom Theme
        var saveRow = new DockPanel();
        var saveBtn = UiKit.PrimaryButton("💾 Save & Apply Custom Theme", (_, _) => SaveDraft(), new Thickness(8, 0, 0, 0));
        DockPanel.SetDock(saveBtn, Dock.Right);
        saveRow.Children.Add(saveBtn);

        _themeNameBox = UiKit.StyledTextBox("Custom theme name...", 220);
        _themeNameBox.Text = _draftTheme.Name;
        saveRow.Children.Add(_themeNameBox);
        genStack.Children.Add(saveRow);

        sp.Children.Add(UiKit.Card(genStack, new Thickness(16), new Thickness(0, 0, 0, 18)));

        // --- Section 2: Built-In Presets ---
        var builtInTitle = new TextBlock { Text = "Built-In Palettes (Inspired by MindMapper)", FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
        builtInTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        sp.Children.Add(builtInTitle);

        _builtInGallery = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        sp.Children.Add(_builtInGallery);

        // --- Section 3: Saved Custom Themes ---
        _customHeader = new TextBlock { Text = "Saved Custom Themes (Documents\\Lighthouse\\themes.json)", FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 10) };
        _customHeader.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        sp.Children.Add(_customHeader);

        _customGallery = new WrapPanel();
        sp.Children.Add(_customGallery);

        scroll.Content = sp;
        Content = scroll;

        if (_themes != null)
        {
            _themes.ThemeChanged += OnThemeChanged;
            Unloaded += (_, _) => _themes.ThemeChanged -= OnThemeChanged;
        }

        UpdateHueReadoutOnly();
        RenderDraftSwatches();
        RenderGalleries();
    }

    private void OnThemeChanged(AppTheme _) => Dispatcher.BeginInvoke(RenderGalleries);

    private void UpdateHueReadoutOnly()
    {
        var h = _hueSlider.Value;
        _hueSwatch.Background = BrushFromHex(ColorTheoryEngine.HslToHex(h, 0.72, 0.50));
        _hueLabel.Text = $"{ColorTheoryEngine.GetHueFamilyName(h)} ({(int)h}°)";
    }

    private void UpdateHueReadoutAndPreview()
    {
        if (_suppressControls) return;
        UpdateHueReadoutOnly();
        GenerateFromControls(applyLive: true);
    }

    private void GenerateFromControls(bool applyLive)
    {
        if (_suppressControls) return;
        var scheme = _harmonyCombo.SelectedItem is ColorHarmony h ? h : ColorHarmony.Analogous;
        var dark = _darkModeCheck.IsChecked == true;
        _draftTheme = ColorTheoryEngine.Generate(scheme, dark, baseHueOverride: _hueSlider.Value);
        _themeNameBox.Text = _draftTheme.Name;
        RenderDraftSwatches();

        if (applyLive)
            _themes?.ApplyTheme(_draftTheme, persist: false);
    }

    private void SaveDraft()
    {
        if (_themes == null) return;
        _draftTheme.Name = string.IsNullOrWhiteSpace(_themeNameBox.Text) ? _draftTheme.Name : _themeNameBox.Text.Trim();
        var saved = _themes.SaveCustomTheme(_draftTheme);
        _themes.ApplyTheme(saved, persist: true);
        _host.ShowToast($"Saved & applied theme: {saved.Name}");
        RenderGalleries();
    }

    private void RenderDraftSwatches()
    {
        _previewSwatches.Children.Clear();
        var tokens = new (string Label, Func<string> Get, Action<string> Set)[]
        {
            ("Surface (60%)", () => _draftTheme.SurfaceHex, v => _draftTheme.SurfaceHex = v),
            ("Sidebar", () => _draftTheme.SidebarHex, v => _draftTheme.SidebarHex = v),
            ("Card", () => _draftTheme.CardHex, v => _draftTheme.CardHex = v),
            ("Subtle", () => _draftTheme.SubtleHex, v => _draftTheme.SubtleHex = v),
            ("Input", () => _draftTheme.InputHex, v => _draftTheme.InputHex = v),
            ("Border", () => _draftTheme.BorderHex, v => _draftTheme.BorderHex = v),
            ("Accent (30%)", () => _draftTheme.AccentHex, v => _draftTheme.AccentHex = v),
            ("Secondary (10%)", () => _draftTheme.AccentSecondaryHex, v => _draftTheme.AccentSecondaryHex = v),
            ("Text Primary", () => _draftTheme.TextPrimaryHex, v => _draftTheme.TextPrimaryHex = v),
            ("Text Muted", () => _draftTheme.TextMutedHex, v => _draftTheme.TextMutedHex = v),
            ("Success", () => _draftTheme.SuccessHex, v => _draftTheme.SuccessHex = v),
            ("Warning", () => _draftTheme.WarningHex, v => _draftTheme.WarningHex = v),
            ("Danger", () => _draftTheme.DangerHex, v => _draftTheme.DangerHex = v)
        };

        foreach (var (label, getter, setter) in tokens)
        {
            var colorBox = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(4),
                Background = BrushFromHex(getter()),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0.75),
                Margin = new Thickness(0, 0, 7, 0)
            };
            var hexText = new TextBlock { Text = $"{label}  {getter()}", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            hexText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(colorBox);
            row.Children.Add(hexText);

            var pillBtn = new Button
            {
                Content = row,
                Padding = new Thickness(8, 5, 10, 5),
                Margin = new Thickness(0, 0, 8, 6),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = $"Click to customize {label}"
            };
            pillBtn.SetResourceReference(Control.BackgroundProperty, "SubtleBrush");
            pillBtn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");

            var capLabel = label;
            var capGetter = getter;
            var capSetter = setter;
            pillBtn.Click += (_, _) =>
            {
                ColorPickerPopup.Show(pillBtn, capGetter(), newHex =>
                {
                    capSetter(newHex);
                    colorBox.Background = BrushFromHex(newHex);
                    hexText.Text = $"{capLabel}  {newHex}";
                    _themes?.ApplyTheme(_draftTheme, persist: false);
                });
            };
            _previewSwatches.Children.Add(pillBtn);
        }
    }

    private void RenderGalleries()
    {
        var activeName = _themes?.ActiveTheme.Name ?? string.Empty;

        _builtInGallery.Children.Clear();
        foreach (var t in AppTheme.BuiltIn)
            _builtInGallery.Children.Add(BuildThemeCard(t, t.Name.Equals(activeName, StringComparison.OrdinalIgnoreCase)));

        _customGallery.Children.Clear();
        var custom = _themes?.GetCustomThemes() ?? Array.Empty<AppTheme>();
        _customHeader.Visibility = custom.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var t in custom)
            _customGallery.Children.Add(BuildThemeCard(t, t.Name.Equals(activeName, StringComparison.OrdinalIgnoreCase)));
    }

    private Border BuildThemeCard(AppTheme theme, bool isActive)
    {
        var inner = new StackPanel { Width = 205 };

        // Mini visual preview strip
        var preview = new Border
        {
            Height = 46,
            CornerRadius = new CornerRadius(7),
            Background = BrushFromHex(theme.SurfaceHex),
            BorderBrush = BrushFromHex(theme.BorderHex),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 8),
            ClipToBounds = true
        };
        var pGrid = new Grid();
        pGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        pGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var side = new Border { Background = BrushFromHex(theme.SidebarHex), Padding = new Thickness(6) };
        side.Child = new Border { Height = 8, CornerRadius = new CornerRadius(3), Background = BrushFromHex(theme.AccentHex), VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumn(side, 0);
        pGrid.Children.Add(side);

        var main = new StackPanel { Margin = new Thickness(8, 7, 8, 6) };
        main.Children.Add(new Border
        {
            Height = 14,
            CornerRadius = new CornerRadius(4),
            Background = BrushFromHex(theme.CardHex),
            BorderBrush = BrushFromHex(theme.BorderHex),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 5)
        });
        var dots = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var hex in new[] { theme.AccentHex, theme.AccentSecondaryHex, theme.TextPrimaryHex, theme.TextMutedHex })
            dots.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = BrushFromHex(hex), Margin = new Thickness(0, 0, 5, 0) });
        main.Children.Add(dots);
        Grid.SetColumn(main, 1);
        pGrid.Children.Add(main);
        preview.Child = pGrid;
        inner.Children.Add(preview);

        var topRow = new DockPanel();
        if (theme.IsCustom)
        {
            var del = new Button
            {
                Content = "✕",
                Padding = new Thickness(5, 1, 5, 1),
                FontSize = 11,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Delete custom theme"
            };
            del.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
            del.Click += (_, e) =>
            {
                e.Handled = true;
                _themes?.DeleteCustomTheme(theme.Name);
                RenderGalleries();
            };
            DockPanel.SetDock(del, Dock.Right);
            topRow.Children.Add(del);
        }

        var nameTb = new TextBlock
        {
            Text = isActive ? $"✓ {theme.Name}" : theme.Name,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        nameTb.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "AccentBrush" : "TextPrimaryBrush");
        topRow.Children.Add(nameTb);
        inner.Children.Add(topRow);

        var sub = new TextBlock
        {
            Text = (theme.IsDark ? "Dark" : "Light") + (theme.Harmony.HasValue ? $" · {theme.Harmony}" : ""),
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 0)
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        inner.Children.Add(sub);

        var card = UiKit.Card(inner, new Thickness(10), new Thickness(0, 0, 10, 10));
        card.Cursor = Cursors.Hand;
        if (isActive)
        {
            card.BorderThickness = new Thickness(2);
            card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        }
        card.MouseLeftButtonUp += (_, _) =>
        {
            _themes?.ApplyTheme(theme, persist: true);
            _draftTheme = theme.Clone();
            _suppressControls = true;
            _darkModeCheck.IsChecked = theme.IsDark;
            if (theme.BaseHue.HasValue) _hueSlider.Value = theme.BaseHue.Value;
            if (theme.Harmony.HasValue) _harmonyCombo.SelectedItem = theme.Harmony.Value;
            _themeNameBox.Text = theme.IsCustom ? theme.Name : $"{theme.Name} (Custom)";
            _suppressControls = false;
            UpdateHueReadoutOnly();
            RenderDraftSwatches();
            _host.ShowToast($"Applied theme: {theme.Name}");
        };
        return card;
    }

    private static Brush BrushFromHex(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { return Brushes.Gray; }
    }

    private static LinearGradientBrush CreateRainbowBrush()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        for (var i = 0; i <= 6; i++)
        {
            var hex = ColorTheoryEngine.HslToHex(i * 60.0, 0.78, 0.52);
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(hex), i / 6.0));
        }
        return g;
    }
}
