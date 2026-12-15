using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MindMapper.Services;

namespace MindMapper.Controls;

public static class ColorPickerHelper
{
    private static readonly string[] QuickSwatches =
    {
        "#FFFFFF", "#F4F5F7", "#B5B0A1", "#1E222A", "#0D0D14", "#111827",
        "#EF4444", "#F97316", "#EAB308", "#22C55E", "#14B8A6", "#3B82F6",
        "#6366F1", "#8B5CF6", "#EC4899", "#5F8E9B", "#82987E", "#4A626D"
    };

    public static void ShowColorPickerPopup(UIElement anchor, string initialHex, Action<string> onColorChanged)
    {
        var initialColor = TryParseColor(initialHex);
        var (h, s, l) = RgbToHsl(initialColor);
        var suppress = false;

        var previewSwatch = new Border
        {
            Height = 42,
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(initialColor),
            BorderBrush = (Brush)Application.Current.Resources["UiBorderBrush"],
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var hexLabel = new TextBlock
        {
            Text = ColorToHex(initialColor),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["UiTextPrimary"],
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        };

        // Rainbow Hue bar
        var hueBar = new Border
        {
            Height = 10,
            CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 0, 0, 2),
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromRgb(255, 0, 0), 0.00),
                new(Color.FromRgb(255, 255, 0), 0.17),
                new(Color.FromRgb(0, 255, 0), 0.33),
                new(Color.FromRgb(0, 255, 255), 0.50),
                new(Color.FromRgb(0, 0, 255), 0.67),
                new(Color.FromRgb(255, 0, 255), 0.83),
                new(Color.FromRgb(255, 0, 0), 1.00)
            }, 0)
        };

        var sldHue = new Slider { Minimum = 0, Maximum = 360, Value = h, Margin = new Thickness(0, 0, 0, 6) };
        var sldSat = new Slider { Minimum = 0, Maximum = 100, Value = s * 100.0, Margin = new Thickness(0, 0, 0, 6) };
        var sldLit = new Slider { Minimum = 0, Maximum = 100, Value = l * 100.0, Margin = new Thickness(0, 0, 0, 8) };

        var harmonyPanel = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };

        void PickHex(string targetHex)
        {
            var c = TryParseColor(targetHex);
            var (nh, ns, nl) = RgbToHsl(c);
            suppress = true;
            sldHue.Value = nh;
            sldSat.Value = ns * 100.0;
            sldLit.Value = nl * 100.0;
            suppress = false;
            previewSwatch.Background = new SolidColorBrush(c);
            hexLabel.Text = targetHex;
            RebuildHarmonyRows(harmonyPanel, nh, ns, nl, PickHex);
            onColorChanged(targetHex);
        }

        void EmitFromSliders()
        {
            if (suppress) return;
            var curH = sldHue.Value;
            var curS = sldSat.Value / 100.0;
            var curL = sldLit.Value / 100.0;
            var hex = ThemeService.HslToHex(curH, curS, curL);
            previewSwatch.Background = new SolidColorBrush(TryParseColor(hex));
            hexLabel.Text = hex;
            RebuildHarmonyRows(harmonyPanel, curH, curS, curL, PickHex);
            onColorChanged(hex);
        }

        sldHue.ValueChanged += (_, _) => EmitFromSliders();
        sldSat.ValueChanged += (_, _) => EmitFromSliders();
        sldLit.ValueChanged += (_, _) => EmitFromSliders();

        RebuildHarmonyRows(harmonyPanel, h, s, l, PickHex);

        var quickWrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        foreach (var qHex in QuickSwatches)
        {
            var captured = qHex;
            var qBtn = new Button
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(2.5),
                Cursor = Cursors.Hand,
                ToolTip = captured,
                Background = new SolidColorBrush(TryParseColor(captured)),
                BorderBrush = (Brush)Application.Current.Resources["UiBorderBrush"],
                BorderThickness = new Thickness(1)
            };
            qBtn.Click += (_, _) => PickHex(captured);
            quickWrap.Children.Add(qBtn);
        }

        TextBlock MakeLabel(string text) => new()
        {
            Text = text,
            FontSize = 10.5,
            Foreground = (Brush)Application.Current.Resources["UiTextMuted"],
            Margin = new Thickness(0, 0, 0, 2)
        };

        var body = new StackPanel { Width = 264 };
        body.Children.Add(previewSwatch);
        body.Children.Add(hexLabel);
        body.Children.Add(MakeLabel("Hue"));
        body.Children.Add(hueBar);
        body.Children.Add(sldHue);
        body.Children.Add(MakeLabel("Saturation"));
        body.Children.Add(sldSat);
        body.Children.Add(MakeLabel("Lightness"));
        body.Children.Add(sldLit);
        body.Children.Add(MakeLabel("Color Theory Harmonies (click to apply)"));
        body.Children.Add(harmonyPanel);
        body.Children.Add(MakeLabel("Quick Swatches"));
        body.Children.Add(quickWrap);

        var popupBorder = new Border
        {
            Margin = new Thickness(10),
            Background = (Brush)Application.Current.Resources["UiSurfaceBg"],
            BorderBrush = (Brush)Application.Current.Resources["UiBorderBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(12),
            Effect = (System.Windows.Media.Effects.Effect)Application.Current.Resources["PillShadow"],
            Child = body
        };

        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Top,
            VerticalOffset = -4,
            AllowsTransparency = true,
            StaysOpen = false,
            PopupAnimation = PopupAnimation.Fade,
            Child = popupBorder
        };

        popup.IsOpen = true;
    }

    private static void RebuildHarmonyRows(StackPanel panel, double h, double s, double l, Action<string> onPick)
    {
        panel.Children.Clear();
        var sat = Math.Max(0.25, s);
        var lit = Math.Clamp(l, 0.22, 0.78);

        var groups = new (string Label, string[] Hexes)[]
        {
            ("Complement", new[] { ThemeService.HslToHex(h + 180, sat, lit) }),
            ("Analogous", new[] { ThemeService.HslToHex(h - 30, sat, lit), ThemeService.HslToHex(h + 30, sat, lit) }),
            ("Triadic", new[] { ThemeService.HslToHex(h + 120, sat, lit), ThemeService.HslToHex(h + 240, sat, lit) }),
            ("Split-Comp", new[] { ThemeService.HslToHex(h + 150, sat, lit), ThemeService.HslToHex(h + 210, sat, lit) }),
            ("Shade / Tint", new[] { ThemeService.HslToHex(h, s, Math.Max(0.08, l - 0.18)), ThemeService.HslToHex(h, s, Math.Min(0.95, l + 0.18)) })
        };

        foreach (var (label, hexes) in groups)
        {
            var row = new Grid { Margin = new Thickness(0, 1, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var lbl = new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["UiTextMuted"],
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);

            var swatches = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var hex in hexes)
            {
                var captured = hex;
                var btn = new Button
                {
                    Width = 30,
                    Height = 20,
                    Margin = new Thickness(0, 0, 5, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = $"{label}: {captured}",
                    Background = new SolidColorBrush(TryParseColor(captured)),
                    BorderBrush = (Brush)Application.Current.Resources["UiBorderBrush"],
                    BorderThickness = new Thickness(1)
                };
                btn.Click += (_, _) => onPick(captured);
                swatches.Children.Add(btn);
            }
            Grid.SetColumn(swatches, 1);

            row.Children.Add(lbl);
            row.Children.Add(swatches);
            panel.Children.Add(row);
        }
    }

    private static Color TryParseColor(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return Colors.SlateGray;
        }
    }

    private static string ColorToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static (double H, double S, double L) RgbToHsl(Color c)
    {
        var r = c.R / 255.0;
        var g = c.G / 255.0;
        var b = c.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2.0;

        if (Math.Abs(max - min) < 0.0001) return (0, 0, l);

        var d = max - min;
        var s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

        double h;
        if (Math.Abs(max - r) < 0.0001) h = (g - b) / d + (g < b ? 6.0 : 0.0);
        else if (Math.Abs(max - g) < 0.0001) h = (b - r) / d + 2.0;
        else h = (r - g) / d + 4.0;

        return (h * 60.0, s, l);
    }
}
