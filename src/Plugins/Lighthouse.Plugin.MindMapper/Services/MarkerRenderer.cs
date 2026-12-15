using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace MindMapper.Services;

public static class MarkerRenderer
{
    public static readonly (string Name, string? Hex)[] ColorOverrides =
    {
        ("Default Colors", null),
        ("Red", "#EF4444"),
        ("Orange", "#F97316"),
        ("Amber", "#EAB308"),
        ("Green", "#22C55E"),
        ("Teal", "#14B8A6"),
        ("Blue", "#3B82F6"),
        ("Purple", "#8B5CF6"),
        ("Pink", "#EC4899"),
        ("Slate", "#475569")
    };

    public static readonly (string Category, string[] Keys)[] Categories =
    {
        ("Priority", new[] { "1️⃣", "2️⃣", "3️⃣", "4️⃣", "5️⃣", "6️⃣", "7️⃣" }),
        ("Task Progress", new[] { "○", "◔", "◑", "◕", "✅", "⏸️", "❌" }),
        ("Flags", new[] { "flag:#EF4444", "flag:#F97316", "flag:#EAB308", "flag:#22C55E", "flag:#3B82F6", "flag:#8B5CF6", "flag:#475569" }),
        ("Stars", new[] { "star:#EAB308", "star:#EF4444", "star:#F97316", "star:#22C55E", "star:#3B82F6", "star:#8B5CF6", "star:#EC4899" }),
        ("Color Tags", new[] { "dot:#EF4444", "dot:#F97316", "dot:#EAB308", "dot:#22C55E", "dot:#14B8A6", "dot:#3B82F6", "dot:#8B5CF6" }),
        ("Symbols & Status", new[] { "⚠️", "❓", "❗", "💡", "📌", "🎯", "🐞", "🔥", "🚀", "👤", "🔒", "📅", "⚡", "🏆" })
    };

    public static string EncodeMarker(string baseKey, string? overrideColorHex)
    {
        if (string.IsNullOrWhiteSpace(overrideColorHex)) return baseKey;
        // If key already has explicit color (flag:#...), replace its color
        var colon = baseKey.IndexOf(':');
        if (colon > 0 && (baseKey.StartsWith("flag:") || baseKey.StartsWith("star:") || baseKey.StartsWith("dot:")))
        {
            return $"{baseKey[..colon]}:{overrideColorHex}";
        }
        return $"{baseKey}|{overrideColorHex}";
    }

    public static (string BaseKey, string? CustomColor) DecodeMarker(string token)
    {
        var pipe = token.IndexOf('|');
        if (pipe > 0 && pipe < token.Length - 1)
        {
            return (token[..pipe], token[(pipe + 1)..]);
        }
        return (token, null);
    }

    public static ImageSource CreatePreviewImage(string markerToken, double size = 20.0)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            DrawMarker(dc, markerToken, new Rect(0, 0, size, size), 1.0);
        }
        group.Freeze();
        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    public static void DrawMarker(DrawingContext dc, string markerToken, Rect bounds, double dpi)
    {
        var (key, customHex) = DecodeMarker(markerToken);
        var cx = bounds.X + bounds.Width / 2.0;
        var cy = bounds.Y + bounds.Height / 2.0;
        var r = Math.Min(bounds.Width, bounds.Height) / 2.0 - 0.8;

        // 1. Priority 1..7 -> vibrant colored circle badges
        var prioNum = key switch
        {
            "1️⃣" => (1, "#EF4444"),
            "2️⃣" => (2, "#F97316"),
            "3️⃣" => (3, "#EAB308"),
            "4️⃣" => (4, "#22C55E"),
            "5️⃣" => (5, "#14B8A6"),
            "6️⃣" => (6, "#3B82F6"),
            "7️⃣" => (7, "#8B5CF6"),
            _ => (0, string.Empty)
        };
        if (prioNum.Item1 > 0)
        {
            var col = customHex ?? prioNum.Item2;
            dc.DrawEllipse(BrushOf(col), null, new Point(cx, cy), r, r);
            DrawCenteredGlyph(dc, prioNum.Item1.ToString(CultureInfo.InvariantCulture), bounds.Height * 0.62, true, "#FFFFFF", cx, cy, dpi);
            return;
        }

        // 2. Task progress rings
        switch (key)
        {
            case "○":
                dc.DrawEllipse(BrushOf("#FFFFFF"), PenOf(customHex ?? "#3B82F6", 1.8), new Point(cx, cy), r - 0.5, r - 0.5);
                return;
            case "◔":
                DrawPieBadge(dc, cx, cy, r - 0.5, 90, customHex ?? "#3B82F6");
                return;
            case "◑":
                DrawPieBadge(dc, cx, cy, r - 0.5, 180, customHex ?? "#3B82F6");
                return;
            case "◕":
                DrawPieBadge(dc, cx, cy, r - 0.5, 270, customHex ?? "#14B8A6");
                return;
            case "✅":
                dc.DrawEllipse(BrushOf(customHex ?? "#22C55E"), null, new Point(cx, cy), r, r);
                DrawCenteredGlyph(dc, "✓", bounds.Height * 0.64, true, "#FFFFFF", cx, cy, dpi);
                return;
            case "⏸️":
                dc.DrawEllipse(BrushOf(customHex ?? "#F59E0B"), null, new Point(cx, cy), r, r);
                DrawCenteredGlyph(dc, "‖", bounds.Height * 0.58, true, "#FFFFFF", cx, cy, dpi);
                return;
            case "❌":
                dc.DrawEllipse(BrushOf(customHex ?? "#EF4444"), null, new Point(cx, cy), r, r);
                DrawCenteredGlyph(dc, "✕", bounds.Height * 0.58, true, "#FFFFFF", cx, cy, dpi);
                return;
        }

        // 3. Colored Flags (flag:#HEX or legacy 🚩)
        if (key.StartsWith("flag:", StringComparison.OrdinalIgnoreCase) || key == "🚩")
        {
            var col = customHex ?? (key.StartsWith("flag:") ? key[5..] : "#EF4444");
            var polePen = PenOf("#475569", 1.6);
            dc.DrawLine(polePen, new Point(cx - r * 0.45, cy - r * 0.78), new Point(cx - r * 0.45, cy + r * 0.82));
            var flagGeo = new PathGeometry(new[]
            {
                new PathFigure(new Point(cx - r * 0.42, cy - r * 0.75), new PathSegment[]
                {
                    new LineSegment(new Point(cx + r * 0.78, cy - r * 0.35), true),
                    new LineSegment(new Point(cx - r * 0.42, cy + r * 0.12), true)
                }, true)
            });
            flagGeo.Freeze();
            dc.DrawGeometry(BrushOf(col), null, flagGeo);
            return;
        }

        // 4. Colored Stars (star:#HEX or legacy ⭐)
        if (key.StartsWith("star:", StringComparison.OrdinalIgnoreCase) || key == "⭐")
        {
            var col = customHex ?? (key.StartsWith("star:") ? key[5..] : "#EAB308");
            DrawStar(dc, cx, cy, r, r * 0.44, col);
            return;
        }

        // 5. Colored Dots / Tags (dot:#HEX)
        if (key.StartsWith("dot:", StringComparison.OrdinalIgnoreCase))
        {
            var col = customHex ?? key[4..];
            dc.DrawRoundedRectangle(BrushOf(col), PenOf("#FFFFFF", 1.0),
                new Rect(cx - r * 0.85, cy - r * 0.6, r * 1.7, r * 1.2), 4, 4);
            return;
        }

        // 6. Vibrant colored symbol badges
        var (bg, glyph, fg) = key switch
        {
            "⚠️" => ("#F59E0B", "!", "#FFFFFF"),
            "❓" => ("#3B82F6", "?", "#FFFFFF"),
            "❗" => ("#EF4444", "!", "#FFFFFF"),
            "💡" => ("#EAB308", "★", "#FFFFFF"),
            "📌" => ("#F43F5E", "●", "#FFFFFF"),
            "🎯" => ("#EF4444", "◎", "#FFFFFF"),
            "🐞" => ("#DC2626", "B", "#FFFFFF"),
            "🔥" => ("#F97316", "▲", "#FFFFFF"),
            "🚀" => ("#6366F1", "↗", "#FFFFFF"),
            "👤" => ("#0EA5E9", "●", "#FFFFFF"),
            "🔒" => ("#475569", "L", "#FFFFFF"),
            "📅" => ("#14B8A6", "D", "#FFFFFF"),
            "⚡" => ("#F59E0B", "⚡", "#FFFFFF"),
            "🏆" => ("#D97706", "★", "#FFFFFF"),
            _ => ("#64748B", key.Length > 0 ? key[..1] : "•", "#FFFFFF")
        };

        var finalBg = customHex ?? bg;
        if (key == "⚠️")
        {
            // Amber warning triangle
            var tri = new PathGeometry(new[]
            {
                new PathFigure(new Point(cx, cy - r), new PathSegment[]
                {
                    new LineSegment(new Point(cx + r, cy + r * 0.8), true),
                    new LineSegment(new Point(cx - r, cy + r * 0.8), true)
                }, true)
            });
            tri.Freeze();
            dc.DrawGeometry(BrushOf(finalBg), null, tri);
            DrawCenteredGlyph(dc, "!", bounds.Height * 0.52, true, fg, cx, cy + r * 0.16, dpi);
            return;
        }

        dc.DrawRoundedRectangle(BrushOf(finalBg), null, new Rect(cx - r, cy - r, r * 2, r * 2), r * 0.45, r * 0.45);
        DrawCenteredGlyph(dc, glyph, bounds.Height * 0.56, true, fg, cx, cy, dpi);
    }

    private static void DrawPieBadge(DrawingContext dc, double cx, double cy, double r, double sweepDeg, string colorHex)
    {
        dc.DrawEllipse(BrushOf("#FFFFFF"), PenOf(colorHex, 1.6), new Point(cx, cy), r, r);
        var rad = (sweepDeg - 90.0) * Math.PI / 180.0;
        var startPt = new Point(cx, cy - r);
        var endPt = new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        var isLarge = sweepDeg > 180.0;

        var fig = new PathFigure(new Point(cx, cy), new PathSegment[]
        {
            new LineSegment(startPt, true),
            new ArcSegment(endPt, new Size(r, r), 0, isLarge, SweepDirection.Clockwise, true)
        }, true);
        var geo = new PathGeometry(new[] { fig });
        geo.Freeze();
        dc.DrawGeometry(BrushOf(colorHex), null, geo);
    }

    private static void DrawStar(DrawingContext dc, double cx, double cy, double outerR, double innerR, string colorHex)
    {
        var pts = new List<Point>(10);
        for (var i = 0; i < 10; i++)
        {
            var angle = (-90 + i * 36) * Math.PI / 180.0;
            var rad = i % 2 == 0 ? outerR : innerR;
            pts.Add(new Point(cx + rad * Math.Cos(angle), cy + rad * Math.Sin(angle)));
        }
        var segs = new PathSegmentCollection();
        for (var i = 1; i < pts.Count; i++) segs.Add(new LineSegment(pts[i], true));
        var geo = new PathGeometry(new[] { new PathFigure(pts[0], segs, true) });
        geo.Freeze();
        dc.DrawGeometry(BrushOf(colorHex), null, geo);
    }

    private static void DrawCenteredGlyph(DrawingContext dc, string text, double fontSize, bool bold, string colorHex, double cx, double cy, double dpi)
    {
        var tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, Math.Max(6, fontSize), BrushOf(colorHex), dpi > 0 ? dpi : 1.0);
        dc.DrawText(ft, new Point(cx - ft.Width / 2.0, cy - ft.Height / 2.0));
    }

    private static Brush BrushOf(string hex)
    {
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
        catch
        {
            return Brushes.SlateGray;
        }
    }

    private static Pen PenOf(string hex, double thickness)
    {
        var p = new Pen(BrushOf(hex), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }
}
