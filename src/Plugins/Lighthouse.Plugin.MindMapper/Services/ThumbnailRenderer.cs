using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MindMapper.Models;

namespace MindMapper.Services;

public static class ThumbnailRenderer
{
    private static readonly Dictionary<(string Key, long Ticks), ImageSource> MemoryCache = new();

    private static string DiskCacheDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MindMapper", "thumbs");

    public static ImageSource Render(MindMapDocument doc, string cacheKey, DateTime lastModifiedUtc, double thumbW = 236, double thumbH = 112)
    {
        var key = (cacheKey, lastModifiedUtc.Ticks);
        if (MemoryCache.TryGetValue(key, out var cached)) return cached;

        // 1. Check persistent disk PNG cache (keyed by path hash + LastWriteTimeUtc.Ticks)
        var pathHash = ComputePathHash(cacheKey);
        var diskFile = Path.Combine(DiskCacheDir, $"{pathHash}_{lastModifiedUtc.Ticks}.png");
        if (File.Exists(diskFile))
        {
            var fromDisk = TryLoadBitmap(diskFile);
            if (fromDisk != null)
            {
                StoreInMemory(key, fromDisk);
                return fromDisk;
            }
        }

        // 2. Render crisp 2x DPI thumbnail and persist to disk cache
        var drawingGroup = BuildDrawingGroup(doc, thumbW, thumbH);
        const double scale2x = 2.0;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale2x, scale2x));
            dc.DrawDrawing(drawingGroup);
            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(thumbW * scale2x),
            (int)Math.Ceiling(thumbH * scale2x),
            96, 96,
            PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();

        SaveToDiskCache(pathHash, diskFile, rtb);
        StoreInMemory(key, rtb);
        return rtb;
    }

    private static void StoreInMemory((string Key, long Ticks) key, ImageSource img)
    {
        if (MemoryCache.Count > 120) MemoryCache.Clear();
        MemoryCache[key] = img;
    }

    private static string ComputePathHash(string path)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
        return Convert.ToHexString(bytes)[..16];
    }

    private static ImageSource? TryLoadBitmap(string filePath)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(filePath, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static void SaveToDiskCache(string pathHash, string diskFile, BitmapSource bmp)
    {
        try
        {
            Directory.CreateDirectory(DiskCacheDir);

            // Remove stale cached thumbnails for earlier versions of this same file
            foreach (var old in Directory.EnumerateFiles(DiskCacheDir, $"{pathHash}_*.png"))
            {
                if (!string.Equals(old, diskFile, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(old); } catch { }
                }
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(diskFile);
            encoder.Save(fs);
        }
        catch
        {
            // Non-fatal: memory cache still works
        }
    }

    private static DrawingGroup BuildDrawingGroup(MindMapDocument doc, double thumbW, double thumbH)
    {
        var engine = new LayoutEngine();
        var bounds = engine.Layout(doc);
        if (bounds.Width <= 1 || bounds.Height <= 1)
        {
            bounds = new LayoutRect(-100, -50, 200, 100);
        }

        var padded = bounds.Inflate(28, 28);
        var scale = Math.Min((thumbW - 12) / padded.Width, (thumbH - 12) / padded.Height);
        scale = Math.Clamp(scale, 0.02, 0.65);

        var offsetX = thumbW / 2.0 - padded.CenterX * scale;
        var offsetY = thumbH / 2.0 - padded.CenterY * scale;

        var theme = MindMapTheme.GetByName(doc.ThemeName);
        var bgHex = !string.IsNullOrWhiteSpace(doc.CustomBackgroundColor)
            ? doc.CustomBackgroundColor!
            : theme.CanvasBackground;

        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, thumbW, thumbH)));
            dc.DrawRectangle(BrushOf(bgHex), null, new Rect(0, 0, thumbW, thumbH));

            dc.PushTransform(new TranslateTransform(offsetX, offsetY));
            dc.PushTransform(new ScaleTransform(scale, scale));

            var strokeW = Math.Max(1.2 / scale, 2.2);
            var subStrokeW = Math.Max(0.85 / scale, 1.3);

            // 1. Document boundaries
            var visibleMap = TreeOperations.EnumerateVisibleNodes(doc).ToDictionary(n => n.Id);
            foreach (var b in doc.Boundaries)
            {
                LayoutRect? union = null;
                foreach (var id in b.NodeIds)
                {
                    if (!visibleMap.TryGetValue(id, out var n)) continue;
                    union = union.HasValue ? LayoutRect.Union(union.Value, n.SubtreeBounds) : n.SubtreeBounds;
                }
                if (union != null)
                {
                    var r = union.Value.Inflate(10, 10);
                    dc.DrawRoundedRectangle(BrushOf(b.FillColor), PenOf(b.BorderColor, subStrokeW), new Rect(r.X, r.Y, r.Width, r.Height), 10, 10);
                }
            }

            // 2. Connectors
            DrawConnectors(dc, doc.Root, doc, theme, strokeW, subStrokeW);
            foreach (var f in doc.FloatingTopics) DrawConnectors(dc, f, doc, theme, strokeW, subStrokeW);

            // 3. Relationships
            foreach (var rel in doc.Relationships)
            {
                if (!visibleMap.TryGetValue(rel.SourceId, out var src) || !visibleMap.TryGetValue(rel.TargetId, out var dst)) continue;
                var p0 = new Point(src.Bounds.CenterX, src.Bounds.CenterY);
                var p2 = new Point(dst.Bounds.CenterX, dst.Bounds.CenterY);
                var mid = new Point((p0.X + p2.X) / 2.0, (p0.Y + p2.Y) / 2.0);
                var dx = p2.X - p0.X;
                var dy = p2.Y - p0.Y;
                var dist = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy));
                var ctrl = new Point(mid.X - (dy / dist) * Math.Min(70, dist * 0.25), mid.Y + (dx / dist) * Math.Min(70, dist * 0.25));
                var fig = new PathFigure(p0, new PathSegment[] { new QuadraticBezierSegment(ctrl, p2, true) }, false);
                var geo = new PathGeometry(new[] { fig });
                geo.Freeze();
                var pen = PenOf(rel.Color, subStrokeW, dashed: true);
                dc.DrawGeometry(null, pen, geo);
            }

            // 4. Nodes
            DrawNodes(dc, doc.Root, doc, theme, subStrokeW);
            foreach (var f in doc.FloatingTopics) DrawNodes(dc, f, doc, theme, subStrokeW);

            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        group.Freeze();
        return group;
    }

    private static void DrawConnectors(DrawingContext dc, TopicNode parent, MindMapDocument doc, MindMapTheme theme, double rootW, double subW)
    {
        if (parent.IsCollapsed || parent.Children.Count == 0) return;

        if (doc.Layout == LayoutMode.OrgChart)
        {
            var pen = PenOf(theme.LineColor, parent.Depth == 0 ? rootW : subW);
            var sx = parent.Bounds.CenterX;
            var sy = parent.Bounds.Bottom;
            var midY = sy + LayoutEngine.OrgVerticalGap * 0.48;
            dc.DrawLine(pen, new Point(sx, sy), new Point(sx, midY));
            if (parent.Children.Count > 1)
            {
                dc.DrawLine(pen, new Point(parent.Children.Min(c => c.Bounds.CenterX), midY), new Point(parent.Children.Max(c => c.Bounds.CenterX), midY));
            }
            foreach (var c in parent.Children)
            {
                dc.DrawLine(pen, new Point(c.Bounds.CenterX, midY), new Point(c.Bounds.CenterX, c.Bounds.Top));
                DrawConnectors(dc, c, doc, theme, rootW, subW);
            }
            return;
        }

        if (parent.Depth == 0)
        {
            var rootCenter = new Point(parent.Bounds.CenterX, parent.Bounds.CenterY);
            foreach (var child in parent.Children)
            {
                var col = doc.ColoredBranches && theme.BranchPalette.Length > 0
                    ? theme.BranchPalette[Math.Abs(child.BranchIndex) % theme.BranchPalette.Length]
                    : theme.LineColor;
                var pen = PenOf(col, rootW);
                var tx = child.EffectiveSide == BranchSide.Right ? child.Bounds.Left : child.Bounds.Right;
                var ty = child.Bounds.CenterY;
                var dx = tx - rootCenter.X;
                var dy = ty - rootCenter.Y;
                var c1 = new Point(rootCenter.X + dx * 0.14, rootCenter.Y + dy * 0.72);
                var c2 = new Point(rootCenter.X + dx * 0.42, ty);
                var geo = new PathGeometry(new[] { new PathFigure(rootCenter, new PathSegment[] { new BezierSegment(c1, c2, new Point(tx, ty), true) }, false) });
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
                DrawConnectors(dc, child, doc, theme, rootW, subW);
            }
            return;
        }

        var bCol = doc.ColoredBranches && theme.BranchPalette.Length > 0
            ? theme.BranchPalette[Math.Abs(parent.BranchIndex) % theme.BranchPalette.Length]
            : theme.LineColor;
        var bPen = PenOf(bCol, subW);
        var side = parent.EffectiveSide;
        var px = side == BranchSide.Right ? parent.Bounds.Right : parent.Bounds.Left;
        var py = parent.Bounds.CenterY;
        var busX = side == BranchSide.Right ? px + 14 : px - 14;
        dc.DrawLine(bPen, new Point(px, py), new Point(busX, py));

        var ys = new List<double>(parent.Children.Count);
        foreach (var c in parent.Children)
        {
            var cx = side == BranchSide.Right ? c.Bounds.Left : c.Bounds.Right;
            var cy = c.Bounds.CenterY;
            ys.Add(cy);
            dc.DrawLine(bPen, new Point(busX, cy), new Point(cx, cy));
            DrawConnectors(dc, c, doc, theme, rootW, subW);
        }
        dc.DrawLine(bPen, new Point(busX, Math.Min(py, ys.Min())), new Point(busX, Math.Max(py, ys.Max())));
    }

    private static void DrawNodes(DrawingContext dc, TopicNode node, MindMapDocument doc, MindMapTheme theme, double lineW)
    {
        var rect = new Rect(node.X, node.Y, Math.Max(8, node.Width), Math.Max(6, node.Height));
        if (node.Depth == 0)
        {
            var fill = node.Style.FillColor ?? theme.RootFillStart;
            dc.DrawRoundedRectangle(BrushOf(fill), null, rect, 10, 10);
        }
        else if (node.Depth == 1)
        {
            var branchCol = doc.ColoredBranches && theme.BranchPalette.Length > 0
                ? theme.BranchPalette[Math.Abs(node.BranchIndex) % theme.BranchPalette.Length]
                : theme.MainBranchFillStart;
            var fill = node.Style.FillColor ?? branchCol;
            dc.DrawRoundedRectangle(BrushOf(fill), null, rect, 7, 7);
        }
        else
        {
            var col = node.Style.FillColor ?? (doc.ColoredBranches && theme.BranchPalette.Length > 0
                ? theme.BranchPalette[Math.Abs(node.BranchIndex) % theme.BranchPalette.Length]
                : theme.LineColor);
            if (!string.IsNullOrWhiteSpace(node.Style.FillColor))
            {
                dc.DrawRoundedRectangle(BrushOf(node.Style.FillColor), null, rect, 4, 4);
            }
            else
            {
                // Crisp underline + subtle text bar representing subtopic content
                dc.DrawLine(PenOf(col, lineW), new Point(rect.Left, rect.Bottom), new Point(rect.Right, rect.Bottom));
                var textBar = new Rect(rect.Left + 4, rect.Top + rect.Height * 0.35, Math.Max(6, rect.Width - 8), Math.Max(3, rect.Height * 0.28));
                dc.DrawRoundedRectangle(BrushOf(theme.SubtopicText), null, textBar, 2, 2);
            }
        }

        if (node.IsCollapsed) return;
        foreach (var child in node.Children)
        {
            DrawNodes(dc, child, doc, theme, lineW);
        }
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

    private static Pen PenOf(string hex, double thickness, bool dashed = false)
    {
        var p = new Pen(BrushOf(hex), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        if (dashed) p.DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0);
        p.Freeze();
        return p;
    }
}
