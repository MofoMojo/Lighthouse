using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lighthouse.Core.Themes;

namespace Lighthouse.UI;

/// <summary>
/// Reusable HSL + Color-Theory Harmony + Hex + Quick-Swatches popup color picker
/// shared via Lighthouse.UI for all plugins.
/// </summary>
public static class ColorPickerPopup
{
    private static readonly string[] QuickSwatches =
    {
        "#FFFFFF", "#F5F6F8", "#EFECE3", "#1E2430", "#0F172A", "#0D1021",
        "#EF4444", "#F97316", "#F59E0B", "#22C55E", "#14B8A6", "#3B82F6",
        "#4F46E5", "#8B5CF6", "#EC4899", "#5F8E9B", "#627760", "#3D5A6C"
    };

    public static void Show(UIElement anchor, string initialHex, Action<string> onColorChanged)
    {
        var initialColor = TryParseColor(initialHex);
        var (h, s, l) = RgbToHsl(initialColor);
        var suppress = false;

        var previewSwatch = new Border
        {
            Height = 38,
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(initialColor),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 8)
        };
        previewSwatch.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        var hexBox = new TextBox
        {
            Text = ColorToHex(initialColor),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(8, 5, 8, 5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),
            Tag = "#RRGGBB"
        };
        hexBox.SetResourceReference(Control.BackgroundProperty, "InputBrush");
        hexBox.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        hexBox.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");

        var hueBar = new Border
        {
            Height = 9,
            CornerRadius = new CornerRadius(4.5),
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

        var harmonyPanel = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };

        void PickHex(string targetHex, bool updateHexBox = true)
        {
            var c = TryParseColor(targetHex);
            var normalized = ColorToHex(c);
            var (nh, ns, nl) = RgbToHsl(c);
            suppress = true;
            sldHue.Value = nh;
            sldSat.Value = ns * 100.0;
            sldLit.Value = nl * 100.0;
            if (updateHexBox) hexBox.Text = normalized;
            suppress = false;
            previewSwatch.Background = new SolidColorBrush(c);
            RebuildHarmonyRows(harmonyPanel, nh, ns, nl, hex => PickHex(hex));
            onColorChanged(normalized);
        }

        void EmitFromSliders()
        {
            if (suppress) return;
            var curH = sldHue.Value;
            var curS = sldSat.Value / 100.0;
            var curL = sldLit.Value / 100.0;
            var hex = ColorTheoryEngine.HslToHex(curH, curS, curL);
            suppress = true;
            hexBox.Text = hex;
            suppress = false;
            previewSwatch.Background = new SolidColorBrush(TryParseColor(hex));
            RebuildHarmonyRows(harmonyPanel, curH, curS, curL, hx => PickHex(hx));
            onColorChanged(hex);
        }

        sldHue.ValueChanged += (_, _) => EmitFromSliders();
        sldSat.ValueChanged += (_, _) => EmitFromSliders();
        sldLit.ValueChanged += (_, _) => EmitFromSliders();

        hexBox.TextChanged += (_, _) =>
        {
            if (suppress) return;
            var txt = hexBox.Text.Trim();
            if (txt.Length == 7 && txt.StartsWith('#') && TryParseExact(txt, out _))
                PickHex(txt, updateHexBox: false);
        };

        RebuildHarmonyRows(harmonyPanel, h, s, l, hx => PickHex(hx));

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
                BorderThickness = new Thickness(1)
            };
            qBtn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
            qBtn.Click += (_, _) => PickHex(captured);
            quickWrap.Children.Add(qBtn);
        }

        static TextBlock MakeLabel(string text)
        {
            var tb = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            return tb;
        }

        var body = new StackPanel { Width = 268 };
        body.Children.Add(previewSwatch);
        body.Children.Add(hexBox);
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
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(12),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.28, Color = Colors.Black },
            Child = body
        };
        popupBorder.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        popupBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = popupBorder
        };

        popup.IsOpen = true;
    }

    private static void RebuildHarmonyRows(StackPanel panel, double h, double s, double l, Action<string> onPick)
    {
        panel.Children.Clear();
        var sat = Math.Max(s, 0.35);
        var lit = Math.Clamp(l, 0.22, 0.78);

        var groups = new (string Label, double[] Offsets)[]
        {
            ("Comp", new[] { 180.0 }),
            ("Analog", new[] { -30.0, 30.0 }),
            ("Triad", new[] { 120.0, 240.0 }),
            ("Split", new[] { 150.0, 210.0 })
        };

        var row = new WrapPanel();
        foreach (var (label, offsets) in groups)
        {
            var grp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 10, 2), VerticalAlignment = VerticalAlignment.Center };
            var lbl = new TextBlock { Text = label, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            grp.Children.Add(lbl);

            foreach (var off in offsets)
            {
                var hex = ColorTheoryEngine.HslToHex(h + off, sat, lit);
                var btn = new Button
                {
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(1.5, 0, 1.5, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = $"{label}: {hex}",
                    Background = new SolidColorBrush(TryParseColor(hex)),
                    BorderThickness = new Thickness(1)
                };
                btn.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
                btn.Click += (_, _) => onPick(hex);
                grp.Children.Add(btn);
            }
            row.Children.Add(grp);
        }
        panel.Children.Add(row);
    }

    private static bool TryParseExact(string hex, out Color color)
    {
        try
        {
            color = (Color)ColorConverter.ConvertFromString(hex);
            return true;
        }
        catch
        {
            color = Colors.Gray;
            return false;
        }
    }

    private static Color TryParseColor(string hex) =>
        TryParseExact(hex, out var c) ? c : Colors.SteelBlue;

    private static string ColorToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static (double H, double S, double L) RgbToHsl(Color c)
    {
        var r = c.R / 255.0;
        var g = c.G / 255.0;
        var b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2.0;
        var d = max - min;
        if (d < 1e-6) return (0, 0, l);

        var s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        double h;
        if (max == r) h = ((g - b) / d + (g < b ? 6 : 0)) * 60.0;
        else if (max == g) h = ((b - r) / d + 2) * 60.0;
        else h = ((r - g) / d + 4) * 60.0;

        return (h, s, l);
    }
}
