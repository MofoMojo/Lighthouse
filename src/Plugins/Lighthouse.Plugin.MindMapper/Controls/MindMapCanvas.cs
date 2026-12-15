using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MindMapper.Models;
using MindMapper.Services;

namespace MindMapper.Controls;

public sealed class MindMapCanvas : Canvas
{
    private readonly LayoutEngine _layoutEngine;
    private readonly TextBox _inlineEditor;
    private readonly Dictionary<string, Brush> _brushCache = new();
    private readonly Dictionary<(string Color, double Thickness, LinePattern Pattern), Pen> _penCache = new();
    private readonly Dictionary<string, ImageSource?> _topicImageCache = new(StringComparer.OrdinalIgnoreCase);
    private string? _cachedBgImagePath;
    private ImageSource? _cachedBgImage;

    private MindMapDocument _document = new();
    private MindMapTheme _theme = MindMapTheme.All[0];
    private MindMapTheme? _previewThemeOverride;
    private LayoutRect _contentBounds;

    private string? _selectedNodeId;
    private readonly List<string> _selectedNodeIds = new();
    private string? _hoveredNodeId;
    private string? _editingNodeId;
    private string _originalEditText = string.Empty;
    private HashSet<string> _searchMatchIds = new();
    private string? _activeSearchMatchId;

    // Pan & Zoom state
    private double _zoom = 1.0;
    private double _panX;
    private double _panY;
    private bool _isPanning;
    private Point _panStartScreen;
    private double _panStartX;
    private double _panStartY;

    // Drag-and-drop node reparenting state
    private TopicNode? _draggingNode;
    private Point _dragStartScreen;
    private Point _dragCurrentWorld;
    private bool _isDraggingNode;
    private TopicNode? _dropTargetNode;
    private DropPosition _dropPosition = DropPosition.Inside;
    private BranchSide? _dropTargetRootSide;

    // Relationship / Boundary / Summary interaction state
    private enum RelHandleKind { None, Control, SourceAnchor, TargetAnchor }
    private string? _relationshipSourceId;
    private Point _mouseWorldPos;
    private string? _selectedRelationshipId;
    private string? _selectedBoundaryId;
    private string? _selectedSummaryId;
    private RelHandleKind _draggingRelHandle;
    private bool _relHandleUndoRecorded;

    // Marquee (Ctrl+Left-Click drag) multi-selection state
    private bool _isMarqueeSelecting;
    private Point _marqueeStartWorld;
    private Point _marqueeCurrentWorld;
    private HashSet<string> _marqueeBaseSelection = new();

    // Quick-add "+" handle hitboxes on selected node
    private LayoutRect _quickAddRightBounds;
    private LayoutRect _quickAddLeftBounds;

    public event Action<TopicNode?>? SelectionChanged;
    public event Action<TopicRelationship?>? RelationshipSelected;
    public event Action<TopicBoundary?>? BoundarySelected;
    public event Action<TopicSummary?>? SummarySelected;
    public event Action<TopicRelationship>? RelationshipHandleDragStarting;
    public event Action<TopicRelationship>? RelationshipGeometryChanged;
    public event Action<TopicRelationship>? RelationshipDoubleClicked;
    public event Action<TopicSummary>? SummaryDoubleClicked;
    public event Action<double>? ZoomChanged;
    public event Action<TopicNode, string>? NodeTextCommitted;
    public event Action<TopicNode, TopicNode, DropPosition, BranchSide?>? NodeReparented;
    public event Action<TopicNode, double, double>? FloatingNodeMoved;
    public event Action<Point>? FloatingTopicRequested;
    public event Action<TopicNode, BranchSide>? QuickAddChildRequested;
    public event Action<TopicNode>? CollapseToggled;
    public event Action<TopicNode>? TaskToggled;
    public event Action<TopicNode>? NoteBadgeClicked;
    public event Action<TopicNode>? LinkBadgeClicked;
    public event Action<TopicNode>? AttachmentBadgeClicked;
    public event Action<string, string>? RelationshipCreated;
    public event Action<string>? RelationshipDeleted;
    public event Action<string>? BoundaryDeleted;
    public event Action<string>? SummaryDeleted;
    public event Action<bool>? RelationshipModeChanged;
    public event Action? ViewportChanged;
    public event Action<TopicNode, Point>? TopicRightClicked;
    public event Action<Point, Point>? CanvasRightClicked;
    public event Action? CanvasInteractionStarted;

    public MindMapCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        Background = Brushes.Transparent;

        _layoutEngine = new LayoutEngine(MeasureTextWpf, MeasureImageWpf);

        _inlineEditor = new TextBox
        {
            AcceptsReturn = false,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            BorderThickness = new Thickness(1.5),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x8C, 0xFF)),
            Background = Brushes.White,
            Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F)),
            Padding = new Thickness(6, 3, 6, 3),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _inlineEditor.PreviewKeyDown += InlineEditor_PreviewKeyDown;
        _inlineEditor.LostFocus += InlineEditor_LostFocus;
        Children.Add(_inlineEditor);

        SizeChanged += (_, _) =>
        {
            if (_panX == 0 && _panY == 0 && ActualWidth > 0 && ActualHeight > 0)
            {
                CenterOnRoot();
            }
            UpdateInlineEditorPosition();
            ViewportChanged?.Invoke();
        };
    }

    public MindMapDocument Document => _document;
    public MindMapTheme Theme => _theme;
    public double Zoom => _zoom;
    public bool IsEditing => _editingNodeId != null;
    public bool IsRelationshipMode => _relationshipSourceId != null;
    public string? SelectedNodeId => _selectedNodeId;
    public TopicNode? SelectedNode => TreeOperations.FindNode(_document, _selectedNodeId);
    public IReadOnlyList<TopicNode> SelectedNodes =>
        _selectedNodeIds
            .Select(id => TreeOperations.FindNode(_document, id))
            .Where(n => n != null)
            .Cast<TopicNode>()
            .ToList();
    public TopicRelationship? SelectedRelationship =>
        _document.Relationships.FirstOrDefault(r => r.Id == _selectedRelationshipId);
    public TopicBoundary? SelectedBoundary =>
        _document.Boundaries.FirstOrDefault(b => b.Id == _selectedBoundaryId);
    public TopicSummary? SelectedSummary =>
        _document.Summaries.FirstOrDefault(s => s.Id == _selectedSummaryId);

    public void SetDocument(MindMapDocument doc, string? selectNodeId = null, bool recenter = false)
    {
        CancelInlineEdit();
        _document = doc;
        _theme = MindMapTheme.GetByName(doc.ThemeName);
        _relationshipSourceId = null;
        _selectedRelationshipId = null;
        _selectedBoundaryId = null;
        _selectedSummaryId = null;
        RelationshipModeChanged?.Invoke(false);

        RefreshLayout();

        var target = TreeOperations.FindNode(_document, selectNodeId) ?? _document.Root;
        SelectNode(target, notify: true);

        if (recenter && ActualWidth > 0 && ActualHeight > 0)
        {
            FitToView();
        }
    }

    public void SetPreviewTheme(MindMapTheme? previewTheme)
    {
        _previewThemeOverride = previewTheme;
        RefreshLayout();
    }

    public void RefreshLayout()
    {
        _theme = _previewThemeOverride ?? MindMapTheme.GetByName(_document.ThemeName);
        _contentBounds = _layoutEngine.Layout(_document);
        UpdateInlineEditorPosition();
        InvalidateVisual();
        ViewportChanged?.Invoke();
    }

    public void SelectNode(TopicNode? node, bool notify = true)
    {
        _selectedNodeIds.Clear();
        if (node != null) _selectedNodeIds.Add(node.Id);
        _selectedNodeId = node?.Id;
        _selectedRelationshipId = null;
        _selectedBoundaryId = null;
        _selectedSummaryId = null;
        InvalidateVisual();
        if (notify)
        {
            RelationshipSelected?.Invoke(null);
            BoundarySelected?.Invoke(null);
            SummarySelected?.Invoke(null);
            SelectionChanged?.Invoke(node);
        }
        ViewportChanged?.Invoke();
    }

    public void ToggleNodeSelection(TopicNode node)
    {
        _selectedRelationshipId = null;
        _selectedBoundaryId = null;
        _selectedSummaryId = null;
        RelationshipSelected?.Invoke(null);
        BoundarySelected?.Invoke(null);
        SummarySelected?.Invoke(null);

        if (_selectedNodeIds.Contains(node.Id))
        {
            _selectedNodeIds.Remove(node.Id);
            if (_selectedNodeId == node.Id)
            {
                _selectedNodeId = _selectedNodeIds.LastOrDefault();
            }
        }
        else
        {
            _selectedNodeIds.Add(node.Id);
            _selectedNodeId = node.Id;
        }

        InvalidateVisual();
        SelectionChanged?.Invoke(SelectedNode);
        ViewportChanged?.Invoke();
    }

    public void SelectRelationship(TopicRelationship? rel)
    {
        _selectedNodeIds.Clear();
        _selectedNodeId = null;
        _selectedBoundaryId = null;
        _selectedSummaryId = null;
        _selectedRelationshipId = rel?.Id;
        InvalidateVisual();
        SelectionChanged?.Invoke(null);
        BoundarySelected?.Invoke(null);
        SummarySelected?.Invoke(null);
        RelationshipSelected?.Invoke(rel);
        ViewportChanged?.Invoke();
    }

    public void SelectBoundary(TopicBoundary? boundary)
    {
        _selectedNodeIds.Clear();
        _selectedNodeId = null;
        _selectedRelationshipId = null;
        _selectedSummaryId = null;
        _selectedBoundaryId = boundary?.Id;
        InvalidateVisual();
        SelectionChanged?.Invoke(null);
        RelationshipSelected?.Invoke(null);
        SummarySelected?.Invoke(null);
        BoundarySelected?.Invoke(boundary);
        ViewportChanged?.Invoke();
    }

    public void SelectSummary(TopicSummary? summary)
    {
        _selectedNodeIds.Clear();
        _selectedNodeId = null;
        _selectedRelationshipId = null;
        _selectedBoundaryId = null;
        _selectedSummaryId = summary?.Id;
        InvalidateVisual();
        SelectionChanged?.Invoke(null);
        RelationshipSelected?.Invoke(null);
        BoundarySelected?.Invoke(null);
        SummarySelected?.Invoke(summary);
        ViewportChanged?.Invoke();
    }

    public void SetSearchHighlights(IEnumerable<string> matchIds, string? activeMatchId)
    {
        _searchMatchIds = matchIds.ToHashSet();
        _activeSearchMatchId = activeMatchId;
        InvalidateVisual();
    }

    public void StartRelationshipMode(string sourceNodeId)
    {
        CancelInlineEdit();
        _relationshipSourceId = sourceNodeId;
        Cursor = Cursors.Cross;
        RelationshipModeChanged?.Invoke(true);
        InvalidateVisual();
    }

    public void CancelRelationshipMode()
    {
        if (_relationshipSourceId != null)
        {
            _relationshipSourceId = null;
            Cursor = Cursors.Arrow;
            RelationshipModeChanged?.Invoke(false);
            InvalidateVisual();
        }
    }

    public void CenterOnRoot()
    {
        _zoom = 1.0;
        _panX = ActualWidth / 2.0;
        _panY = ActualHeight / 2.0;
        ZoomChanged?.Invoke(_zoom);
        UpdateInlineEditorPosition();
        InvalidateVisual();
        ViewportChanged?.Invoke();
    }

    public void CenterOnNode(TopicNode node)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        _panX = ActualWidth / 2.0 - node.Bounds.CenterX * _zoom;
        _panY = ActualHeight / 2.0 - node.Bounds.CenterY * _zoom;
        UpdateInlineEditorPosition();
        InvalidateVisual();
        ViewportChanged?.Invoke();
    }

    public void FitToView(double padding = 72.0)
    {
        if (ActualWidth <= 10 || ActualHeight <= 10) return;
        if (_contentBounds.Width <= 0 || _contentBounds.Height <= 0)
        {
            CenterOnRoot();
            return;
        }

        var availW = Math.Max(100, ActualWidth - padding * 2);
        var availH = Math.Max(100, ActualHeight - padding * 2);
        var scaleX = availW / _contentBounds.Width;
        var scaleY = availH / _contentBounds.Height;

        _zoom = Math.Clamp(Math.Min(scaleX, scaleY), 0.2, 1.25);
        _panX = ActualWidth / 2.0 - _contentBounds.CenterX * _zoom;
        _panY = ActualHeight / 2.0 - _contentBounds.CenterY * _zoom;

        ZoomChanged?.Invoke(_zoom);
        UpdateInlineEditorPosition();
        InvalidateVisual();
        ViewportChanged?.Invoke();
    }

    public void SetZoom(double newZoom, Point? anchorScreen = null)
    {
        var clamped = Math.Clamp(newZoom, 0.15, 3.0);
        if (Math.Abs(clamped - _zoom) < 0.001) return;

        var anchor = anchorScreen ?? new Point(ActualWidth / 2.0, ActualHeight / 2.0);
        var worldBefore = ScreenToWorld(anchor);
        _zoom = clamped;
        _panX = anchor.X - worldBefore.X * _zoom;
        _panY = anchor.Y - worldBefore.Y * _zoom;

        ZoomChanged?.Invoke(_zoom);
        UpdateInlineEditorPosition();
        InvalidateVisual();
        ViewportChanged?.Invoke();
    }

    public Point WorldToScreen(Point world) =>
        new(world.X * _zoom + _panX, world.Y * _zoom + _panY);

    public Point ScreenToWorld(Point screen) =>
        new((screen.X - _panX) / _zoom, (screen.Y - _panY) / _zoom);

    public Rect? GetSelectedNodeScreenRect()
    {
        var node = SelectedNode;
        if (node == null) return null;
        var tl = WorldToScreen(new Point(node.X, node.Y));
        var br = WorldToScreen(new Point(node.Bounds.Right, node.Bounds.Bottom));
        return new Rect(tl, br);
    }

    public void BeginInlineEdit(TopicNode node, string? initialTypedText = null)
    {
        if (node == null) return;
        CancelRelationshipMode();
        SelectNode(node, notify: true);

        _editingNodeId = node.Id;
        _originalEditText = node.Text;

        _inlineEditor.FontSize = Math.Max(11, LayoutEngine.GetEffectiveFontSize(node) * _zoom);
        _inlineEditor.FontWeight = LayoutEngine.GetEffectiveBold(node) ? FontWeights.SemiBold : FontWeights.Normal;
        _inlineEditor.FontStyle = node.Style.IsItalic ? FontStyles.Italic : FontStyles.Normal;

        if (initialTypedText != null)
        {
            _inlineEditor.Text = initialTypedText;
            _inlineEditor.CaretIndex = initialTypedText.Length;
        }
        else
        {
            _inlineEditor.Text = node.Text;
            _inlineEditor.SelectAll();
        }

        _inlineEditor.Visibility = Visibility.Visible;
        UpdateInlineEditorPosition();
        _inlineEditor.Focus();
        Keyboard.Focus(_inlineEditor);
    }

    public void CommitInlineEdit()
    {
        if (_editingNodeId == null) return;
        var node = TreeOperations.FindNode(_document, _editingNodeId);
        var newText = _inlineEditor.Text;
        _editingNodeId = null;
        _inlineEditor.Visibility = Visibility.Collapsed;

        if (node != null && newText != _originalEditText)
        {
            NodeTextCommitted?.Invoke(node, string.IsNullOrWhiteSpace(newText) ? "Topic" : newText.TrimEnd());
        }

        Focus();
        InvalidateVisual();
    }

    public void CancelInlineEdit()
    {
        if (_editingNodeId == null) return;
        _editingNodeId = null;
        _inlineEditor.Visibility = Visibility.Collapsed;
        Focus();
        InvalidateVisual();
    }

    private void UpdateInlineEditorPosition()
    {
        if (_editingNodeId == null || _inlineEditor.Visibility != Visibility.Visible) return;
        var node = TreeOperations.FindNode(_document, _editingNodeId);
        if (node == null) return;

        var tl = WorldToScreen(new Point(node.X, node.Y));
        var w = Math.Max(120, node.Width * _zoom + 20);
        var h = Math.Max(30, node.Height * _zoom + 8);

        SetLeft(_inlineEditor, tl.X - 10);
        SetTop(_inlineEditor, tl.Y - 4);
        _inlineEditor.Width = w;
        _inlineEditor.MinHeight = h;
    }

    private void InlineEditor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                // Shift+Enter inserts a newline in Mindomo
                var idx = _inlineEditor.CaretIndex;
                _inlineEditor.Text = _inlineEditor.Text.Insert(idx, "\n");
                _inlineEditor.CaretIndex = idx + 1;
                e.Handled = true;
            }
            else
            {
                CommitInlineEdit();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape)
        {
            CancelInlineEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Tab)
        {
            CommitInlineEdit();
            // Let the parent handle Tab to immediately add a child if desired? No, keep focus clean.
            e.Handled = true;
        }
    }

    private void InlineEditor_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_editingNodeId != null)
        {
            CommitInlineEdit();
        }
    }

    private ImageSource? GetTopicImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (_topicImageCache.TryGetValue(path, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            if (File.Exists(path))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                img = bmp;
            }
        }
        catch
        {
            img = null;
        }
        _topicImageCache[path] = img;
        return img;
    }

    private MeasuredSize MeasureImageWpf(string path, double maxWidth)
    {
        var img = GetTopicImage(path);
        if (img == null || img.Width <= 0 || img.Height <= 0) return new MeasuredSize(0, 0);
        var w = Math.Min(maxWidth, img.Width);
        var h = img.Height * (w / img.Width);
        if (h > 140.0)
        {
            var ratio = 140.0 / h;
            h = 140.0;
            w *= ratio;
        }
        return new MeasuredSize(Math.Ceiling(w), Math.Ceiling(h));
    }

    private FontFamily GetActiveFontFamily() =>
        new(string.IsNullOrWhiteSpace(_document.GlobalFontFamily) ? "Segoe UI" : _document.GlobalFontFamily);

    private string GetBranchColorHex(TopicNode node)
    {
        if (!_document.ColoredBranches || _theme.BranchPalette.Length == 0) return _theme.LineColor;
        var idx = Math.Abs(node.BranchIndex) % _theme.BranchPalette.Length;
        return _theme.BranchPalette[idx];
    }

    private MeasuredSize MeasureTextWpf(string text, double fontSize, bool isBold, bool isItalic, double maxWidth)
    {
        var typeface = new Typeface(
            GetActiveFontFamily(),
            isItalic ? FontStyles.Italic : FontStyles.Normal,
            isBold ? FontWeights.SemiBold : FontWeights.Normal,
            FontStretches.Normal);

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (dpi <= 0) dpi = 1.0;

        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            Brushes.Black,
            dpi)
        {
            MaxTextWidth = maxWidth > 0 ? maxWidth : 0
        };

        return new MeasuredSize(Math.Ceiling(ft.WidthIncludingTrailingWhitespace), Math.Ceiling(ft.Height));
    }

    // ==================== RENDERING ====================

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        // Background color, optional image, and pattern
        DrawBackground(dc, new Rect(0, 0, ActualWidth, ActualHeight));

        dc.PushTransform(new TranslateTransform(_panX, _panY));
        dc.PushTransform(new ScaleTransform(_zoom, _zoom));

        RenderWorld(dc, includeInteractiveChrome: true);

        dc.Pop();
        dc.Pop();
    }

    private void DrawBackground(DrawingContext dc, Rect rect)
    {
        var bgHex = !string.IsNullOrWhiteSpace(_document.CustomBackgroundColor)
            ? _document.CustomBackgroundColor!
            : _theme.CanvasBackground;
        var bgColor = ParseColor(bgHex);
        dc.DrawRectangle(GetBrush(bgHex), null, rect);

        // Optional local background image
        if (!string.IsNullOrWhiteSpace(_document.BackgroundImagePath))
        {
            var img = GetBackgroundImage(_document.BackgroundImagePath!);
            if (img != null)
            {
                var imgBrush = new ImageBrush(img) { Stretch = Stretch.UniformToFill, Opacity = 0.85 };
                dc.DrawRectangle(imgBrush, null, rect);
            }
        }

        // Optional tiled vector pattern (Mindomo patterns)
        if (_document.BackgroundPattern != BackgroundPattern.None)
        {
            var luminance = 0.299 * bgColor.R + 0.587 * bgColor.G + 0.114 * bgColor.B;
            var patColor = luminance < 110
                ? Color.FromArgb(34, 255, 255, 255)
                : Color.FromArgb(36, 0, 0, 0);
            var patBrush = CreatePatternBrush(_document.BackgroundPattern, patColor);
            if (patBrush != null)
            {
                dc.DrawRectangle(patBrush, null, rect);
            }
        }
    }

    private ImageSource? GetBackgroundImage(string path)
    {
        if (string.Equals(_cachedBgImagePath, path, StringComparison.OrdinalIgnoreCase))
        {
            return _cachedBgImage;
        }
        _cachedBgImagePath = path;
        _cachedBgImage = null;
        try
        {
            if (!File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            _cachedBgImage = bmp;
        }
        catch
        {
            _cachedBgImage = null;
        }
        return _cachedBgImage;
    }

    private static DrawingBrush? CreatePatternBrush(BackgroundPattern pattern, Color color)
    {
        var strokeBrush = new SolidColorBrush(color);
        strokeBrush.Freeze();
        var pen = new Pen(strokeBrush, 1.0);
        pen.Freeze();

        var group = new DrawingGroup();
        double tileW = 24, tileH = 24;

        switch (pattern)
        {
            case BackgroundPattern.Dots:
                group.Children.Add(new GeometryDrawing(strokeBrush, null, new EllipseGeometry(new Point(12, 12), 1.4, 1.4)));
                break;

            case BackgroundPattern.Grid:
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 0), new Point(24, 0))));
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 0), new Point(0, 24))));
                break;

            case BackgroundPattern.GraphPaper:
                tileW = 80; tileH = 80;
                var finePen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(color.A / 2), color.R, color.G, color.B)), 0.7);
                finePen.Freeze();
                for (var i = 16; i < 80; i += 16)
                {
                    group.Children.Add(new GeometryDrawing(null, finePen, new LineGeometry(new Point(i, 0), new Point(i, 80))));
                    group.Children.Add(new GeometryDrawing(null, finePen, new LineGeometry(new Point(0, i), new Point(80, i))));
                }
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 0), new Point(80, 0))));
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 0), new Point(0, 80))));
                break;

            case BackgroundPattern.Ruled:
                tileW = 32; tileH = 28;
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 27), new Point(32, 27))));
                break;

            case BackgroundPattern.Diagonal:
                tileW = 20; tileH = 20;
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 20), new Point(20, 0))));
                break;

            case BackgroundPattern.Crosses:
                tileW = 26; tileH = 26;
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(10, 13), new Point(16, 13))));
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(13, 10), new Point(13, 16))));
                break;

            case BackgroundPattern.Isometric:
                tileW = 40; tileH = 24;
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 12), new Point(20, 0))));
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(20, 0), new Point(40, 12))));
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 12), new Point(20, 24))));
                group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(20, 24), new Point(40, 12))));
                break;

            case BackgroundPattern.Waves:
                tileW = 36; tileH = 22;
                var fig = new PathFigure(new Point(0, 11), new PathSegment[]
                {
                    new QuadraticBezierSegment(new Point(9, 3), new Point(18, 11), true),
                    new QuadraticBezierSegment(new Point(27, 19), new Point(36, 11), true)
                }, false);
                group.Children.Add(new GeometryDrawing(null, pen, new PathGeometry(new[] { fig })));
                break;

            default:
                return null;
        }

        var db = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, tileW, tileH),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, tileW, tileH),
            ViewboxUnits = BrushMappingMode.Absolute
        };
        db.Freeze();
        return db;
    }

    private void RenderWorld(DrawingContext dc, bool includeInteractiveChrome)
    {
        // 1. Boundaries (behind everything)
        DrawBoundaries(dc, _document.Root);
        foreach (var f in _document.FloatingTopics)
        {
            DrawBoundaries(dc, f);
        }
        DrawDocumentBoundaries(dc, includeInteractiveChrome);

        // 2. Branch connectors
        DrawConnectors(dc, _document.Root, _document.Layout);
        foreach (var f in _document.FloatingTopics)
        {
            DrawConnectors(dc, f, LayoutMode.RightTree);
        }

        // 3. Cross-topic relationships
        DrawRelationships(dc, includeInteractiveChrome);

        // 4. Live relationship creation line
        if (includeInteractiveChrome && _relationshipSourceId != null)
        {
            var src = TreeOperations.FindNode(_document, _relationshipSourceId);
            if (src != null)
            {
                var p0 = new Point(src.Bounds.CenterX, src.Bounds.CenterY);
                var pen = GetPen("#C94A38", 2.0, LinePattern.Dashed);
                dc.DrawLine(pen, p0, _mouseWorldPos);
            }
        }

        // 5. Nodes
        DrawNodesRecursive(dc, _document.Root, includeInteractiveChrome);
        foreach (var f in _document.FloatingTopics)
        {
            DrawNodesRecursive(dc, f, includeInteractiveChrome);
        }

        // 6. Summaries (curly braces / brackets)
        DrawSummaries(dc, includeInteractiveChrome);

        // 6. Drag ghost + live landing path & topic slot preview!
        if (includeInteractiveChrome && _isDraggingNode && _draggingNode != null)
        {
            DrawDragLandingPreview(dc);
        }

        // 7. Ctrl+Drag Marquee selection rectangle
        if (includeInteractiveChrome && _isMarqueeSelecting)
        {
            var mx = Math.Min(_marqueeStartWorld.X, _marqueeCurrentWorld.X);
            var my = Math.Min(_marqueeStartWorld.Y, _marqueeCurrentWorld.Y);
            var mw = Math.Abs(_marqueeCurrentWorld.X - _marqueeStartWorld.X);
            var mh = Math.Abs(_marqueeCurrentWorld.Y - _marqueeStartWorld.Y);
            var marqueeRect = new Rect(mx, my, mw, mh);
            dc.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(42, 0x1A, 0x8C, 0xFF)),
                GetPen(_theme.SelectionColor, 1.4, LinePattern.Dashed),
                marqueeRect);
        }
    }

    private void DrawDragLandingPreview(DrawingContext dc)
    {
        var dragged = _draggingNode!;
        var selHex = _theme.SelectionColor;
        var previewPathPen = GetPen(selHex, 2.2, LinePattern.Dashed);
        var landingFill = new SolidColorBrush(Color.FromArgb(62, 0x1A, 0x8C, 0xFF));
        var landingBorder = GetPen(selHex, 2.0, LinePattern.Solid);
        var spacingScale = _document.CompactMode ? 0.65 : 1.0;

        if (_dropTargetNode != null)
        {
            var target = _dropTargetNode;
            TopicNode? effectiveParent;
            BranchSide effectiveSide;
            Rect landingRect;

            if (_dropPosition == DropPosition.Inside || target.Id == _document.Root.Id)
            {
                effectiveParent = target;
                // Subtle highlight on receiving parent
                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(30, 0x1A, 0x8C, 0xFF)),
                    GetPen(selHex, 1.8, LinePattern.Dashed),
                    ToRect(target.Bounds.Inflate(4, 4)), 8, 8);

                if (_document.Layout == LayoutMode.OrgChart)
                {
                    effectiveSide = BranchSide.Right;
                    var lx = target.Bounds.CenterX - dragged.Width / 2.0;
                    var ly = target.Bounds.Bottom + LayoutEngine.OrgVerticalGap * spacingScale;
                    landingRect = new Rect(lx, ly, dragged.Width, dragged.Height);
                }
                else if (target.Id == _document.Root.Id)
                {
                    effectiveSide = _dropTargetRootSide ?? (_dragCurrentWorld.X >= target.Bounds.CenterX ? BranchSide.Right : BranchSide.Left);
                    var gap = LayoutEngine.RootHorizontalGap * spacingScale;
                    var lx = effectiveSide == BranchSide.Right ? target.Bounds.Right + gap : target.Bounds.Left - gap - dragged.Width;
                    var ly = _dragCurrentWorld.Y - dragged.Height / 2.0;
                    landingRect = new Rect(lx, ly, dragged.Width, dragged.Height);
                }
                else
                {
                    effectiveSide = target.EffectiveSide;
                    var gap = LayoutEngine.SubtopicHorizontalGap * spacingScale;
                    var lx = effectiveSide == BranchSide.Right ? target.Bounds.Right + gap : target.Bounds.Left - gap - dragged.Width;
                    var ly = target.Children.Count > 0 && !target.IsCollapsed
                        ? target.Children[^1].Bounds.Bottom + LayoutEngine.SubtopicVerticalGap * spacingScale
                        : target.Bounds.CenterY - dragged.Height / 2.0;
                    landingRect = new Rect(lx, ly, dragged.Width, dragged.Height);
                }
            }
            else
            {
                // DropPosition.Before / After: show exact slot above/below sibling + connector from sibling's parent
                effectiveParent = TreeOperations.FindParent(_document, target.Id);
                effectiveSide = target.EffectiveSide;
                var tb = target.Bounds;
                // Crisp insertion line (for L1 branches with tall gaps, place right at cursor Y between neighbors)
                var barY = _dropPosition == DropPosition.Before ? tb.Top - 6 : tb.Bottom + 6;
                if (effectiveParent?.Id == _document.Root.Id)
                {
                    // Place the insertion bar smoothly in the gap near the cursor so it's unmistakable
                    barY = _dropPosition == DropPosition.Before
                        ? Math.Min(tb.Top - 8, _dragCurrentWorld.Y)
                        : Math.Max(tb.Bottom + 8, _dragCurrentWorld.Y);
                }
                var barLeft = tb.Left - 8;
                var barRight = tb.Right + 8;

                dc.DrawLine(GetPen(selHex, 2.8, LinePattern.Solid), new Point(barLeft, barY), new Point(barRight, barY));
                dc.DrawEllipse(GetBrush(selHex), GetPen("#FFFFFF", 1.4, LinePattern.Solid), new Point(barLeft, barY), 4.0, 4.0);
                dc.DrawEllipse(GetBrush(selHex), GetPen("#FFFFFF", 1.4, LinePattern.Solid), new Point(barRight, barY), 4.0, 4.0);

                var lx = effectiveSide == BranchSide.Right ? tb.Left : tb.Right - dragged.Width;
                var ly = effectiveParent?.Id == _document.Root.Id
                    ? barY - dragged.Height / 2.0
                    : (_dropPosition == DropPosition.Before ? barY - dragged.Height - 4 : barY + 4);
                landingRect = new Rect(lx, ly, dragged.Width, dragged.Height);
            }

            // Draw the live preview connector path from effectiveParent -> landingRect
            if (effectiveParent != null)
            {
                if (_document.Layout == LayoutMode.OrgChart)
                {
                    var pStart = new Point(effectiveParent.Bounds.CenterX, effectiveParent.Bounds.Bottom);
                    var pEnd = new Point(landingRect.X + landingRect.Width / 2.0, landingRect.Top);
                    var midY = (pStart.Y + pEnd.Y) / 2.0;
                    var fig = new PathFigure(pStart, new PathSegment[]
                    {
                        new LineSegment(new Point(pStart.X, midY), true),
                        new LineSegment(new Point(pEnd.X, midY), true),
                        new LineSegment(pEnd, true)
                    }, false);
                    var geo = new PathGeometry(new[] { fig });
                    geo.Freeze();
                    dc.DrawGeometry(null, previewPathPen, geo);
                }
                else if (effectiveParent.Depth == 0)
                {
                    var rootCenter = new Point(effectiveParent.Bounds.CenterX, effectiveParent.Bounds.CenterY);
                    var targetX = effectiveSide == BranchSide.Right ? landingRect.Left : landingRect.Right;
                    var targetY = landingRect.Top + landingRect.Height / 2.0;
                    var dx = targetX - rootCenter.X;
                    var dy = targetY - rootCenter.Y;
                    var c1 = new Point(rootCenter.X + dx * 0.14, rootCenter.Y + dy * 0.72);
                    var c2 = new Point(rootCenter.X + dx * 0.42, targetY);
                    var geo = new PathGeometry(new[]
                    {
                        new PathFigure(rootCenter, new PathSegment[] { new BezierSegment(c1, c2, new Point(targetX, targetY), true) }, false)
                    });
                    geo.Freeze();
                    dc.DrawGeometry(null, previewPathPen, geo);
                }
                else
                {
                    var pShape = LayoutEngine.GetEffectiveShape(effectiveParent);
                    var pAnchorX = effectiveSide == BranchSide.Right ? effectiveParent.Bounds.Right : effectiveParent.Bounds.Left;
                    var pAnchorY = pShape == TopicShape.Underline ? effectiveParent.Bounds.Bottom : effectiveParent.Bounds.CenterY;
                    var hGap = LayoutEngine.SubtopicHorizontalGap * spacingScale;
                    var busX = effectiveSide == BranchSide.Right ? pAnchorX + hGap * 0.44 : pAnchorX - hGap * 0.44;
                    var cAnchorX = effectiveSide == BranchSide.Right ? landingRect.Left : landingRect.Right;
                    var cAnchorY = landingRect.Top + landingRect.Height / 2.0;

                    var geo = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(pAnchorX, pAnchorY), new PathSegment[]
                        {
                            new LineSegment(new Point(busX, pAnchorY), true),
                            new LineSegment(new Point(busX, cAnchorY), true),
                            new LineSegment(new Point(cAnchorX, cAnchorY), true)
                        }, false)
                    });
                    geo.Freeze();
                    dc.DrawGeometry(null, previewPathPen, geo);
                }
            }

            // Draw the landing topic slot ghost with the topic's text
            dc.DrawRoundedRectangle(landingFill, landingBorder, landingRect, 6, 6);
            var previewFt = CreateFormattedText(dragged.Text, 11.5, true, false, selHex, Math.Max(20, landingRect.Width - 12));
            dc.DrawText(previewFt, new Point(landingRect.X + (landingRect.Width - previewFt.Width) / 2.0, landingRect.Y + (landingRect.Height - previewFt.Height) / 2.0));
        }

        // Cursor-following dragged ghost pill with text
        var ghostRect = new Rect(_dragCurrentWorld.X - dragged.Width / 2, _dragCurrentWorld.Y - dragged.Height / 2,
            dragged.Width, dragged.Height);
        dc.DrawRoundedRectangle(
            new SolidColorBrush(Color.FromArgb(145, 0x1A, 0x8C, 0xFF)),
            GetPen("#FFFFFF", 1.4, LinePattern.Solid),
            ghostRect, 6, 6);
        var ghostFt = CreateFormattedText(dragged.Text, 11.5, true, false, "#FFFFFF", Math.Max(20, ghostRect.Width - 12));
        dc.DrawText(ghostFt, new Point(ghostRect.X + (ghostRect.Width - ghostFt.Width) / 2.0, ghostRect.Y + (ghostRect.Height - ghostFt.Height) / 2.0));
    }

    private void DrawBoundaries(DrawingContext dc, TopicNode node)
    {
        if (node.HasBoundary)
        {
            var borderColor = !string.IsNullOrWhiteSpace(node.BoundaryColor) ? node.BoundaryColor : _theme.BoundaryBorder;
            var fillBrush = GetBrush(_theme.BoundaryFill);
            var pen = GetPen(borderColor, 1.6, dashed: true);
            dc.DrawRoundedRectangle(fillBrush, pen, ToRect(node.SubtreeBounds), 12, 12);
        }

        if (node.IsCollapsed) return;
        foreach (var child in node.Children)
        {
            DrawBoundaries(dc, child);
        }
    }

    private void DrawConnectors(DrawingContext dc, TopicNode parent, LayoutMode layoutMode)
    {
        if (parent.IsCollapsed || parent.Children.Count == 0) return;

        var baseW = _document.BranchLineWidth > 0 ? _document.BranchLineWidth : 1.8;
        var subW = Math.Max(1.0, baseW * 0.65);
        var branchColor = parent.Depth > 0 && _document.ColoredBranches ? GetBranchColorHex(parent) : _theme.LineColor;
        var linePen = GetPen(branchColor, parent.Depth == 0 ? baseW : subW, dashed: false);

        if (layoutMode == LayoutMode.OrgChart)
        {
            var startX = parent.Bounds.CenterX;
            var startY = parent.Bounds.Bottom;
            var midY = startY + LayoutEngine.OrgVerticalGap * 0.48;

            dc.DrawLine(linePen, new Point(startX, startY), new Point(startX, midY));
            if (parent.Children.Count > 1)
            {
                var minX = parent.Children.Min(c => c.Bounds.CenterX);
                var maxX = parent.Children.Max(c => c.Bounds.CenterX);
                dc.DrawLine(linePen, new Point(minX, midY), new Point(maxX, midY));
            }
            foreach (var child in parent.Children)
            {
                var childPen = _document.ColoredBranches ? GetPen(GetBranchColorHex(child), parent.Depth == 0 ? baseW : subW, false) : linePen;
                var cx = child.Bounds.CenterX;
                dc.DrawLine(childPen, new Point(cx, midY), new Point(cx, child.Bounds.Top));
                DrawConnectors(dc, child, layoutMode);
            }
            return;
        }

        // Root -> Level 1: Graceful organic Bezier curves (Mindomo signature!)
        if (parent.Depth == 0)
        {
            var rootCenter = new Point(parent.Bounds.CenterX, parent.Bounds.CenterY);

            foreach (var child in parent.Children)
            {
                var childPen = _document.ColoredBranches ? GetPen(GetBranchColorHex(child), baseW, false) : linePen;
                var isRight = child.EffectiveSide == BranchSide.Right;
                var targetX = isRight ? child.Bounds.Left : child.Bounds.Right;
                var targetY = child.Bounds.CenterY;

                var dx = targetX - rootCenter.X;
                var dy = targetY - rootCenter.Y;

                // Control points create the tall sweeping S-curve seen in Mindomo
                var c1 = new Point(rootCenter.X + dx * 0.14, rootCenter.Y + dy * 0.72);
                var c2 = new Point(rootCenter.X + dx * 0.42, targetY);

                var fig = new PathFigure(rootCenter, new PathSegment[]
                {
                    new BezierSegment(c1, c2, new Point(targetX, targetY), true)
                }, false);
                var geo = new PathGeometry(new[] { fig });
                geo.Freeze();
                dc.DrawGeometry(null, childPen, geo);

                DrawConnectors(dc, child, layoutMode);
            }
            return;
        }

        // Level 1 -> Level 2+: Crisp Mindomo orthogonal elbow brackets + underlines!
        var side = parent.EffectiveSide;
        var parentShape = LayoutEngine.GetEffectiveShape(parent);
        var pAnchorX = side == BranchSide.Right ? parent.Bounds.Right : parent.Bounds.Left;
        var pAnchorY = parentShape == TopicShape.Underline ? parent.Bounds.Bottom : parent.Bounds.CenterY;

        var hGap = LayoutEngine.SubtopicHorizontalGap * (_document.CompactMode ? 0.65 : 1.0);
        var busX = side == BranchSide.Right
            ? pAnchorX + hGap * 0.44
            : pAnchorX - hGap * 0.44;

        // Horizontal stub from parent to bus
        dc.DrawLine(linePen, new Point(pAnchorX, pAnchorY), new Point(busX, pAnchorY));

        var childAnchors = new List<double>(parent.Children.Count);
        foreach (var child in parent.Children)
        {
            var cShape = LayoutEngine.GetEffectiveShape(child);
            var cAnchorY = cShape == TopicShape.Underline ? child.Bounds.Bottom : child.Bounds.CenterY;
            var cAnchorX = side == BranchSide.Right ? child.Bounds.Left : child.Bounds.Right;
            childAnchors.Add(cAnchorY);

            // Horizontal branch from bus to child
            dc.DrawLine(linePen, new Point(busX, cAnchorY), new Point(cAnchorX, cAnchorY));
            DrawConnectors(dc, child, layoutMode);
        }

        var minBusY = Math.Min(pAnchorY, childAnchors.Min());
        var maxBusY = Math.Max(pAnchorY, childAnchors.Max());
        dc.DrawLine(linePen, new Point(busX, minBusY), new Point(busX, maxBusY));
    }

    private LayoutRect? ComputeBoundaryRect(TopicBoundary boundary)
    {
        var visible = TreeOperations.EnumerateVisibleNodes(_document).ToDictionary(n => n.Id);
        LayoutRect? union = null;
        foreach (var id in boundary.NodeIds)
        {
            if (!visible.TryGetValue(id, out var node)) continue;
            var nb = node.SubtreeBounds;
            union = union.HasValue ? LayoutRect.Union(union.Value, nb) : nb;
        }
        return union?.Inflate(14, 14);
    }

    private void DrawDocumentBoundaries(DrawingContext dc, bool includeInteractiveChrome)
    {
        foreach (var boundary in _document.Boundaries)
        {
            var maybeRect = ComputeBoundaryRect(boundary);
            if (maybeRect == null) continue;
            var rect = ToRect(maybeRect.Value);

            var isSelected = includeInteractiveChrome && boundary.Id == _selectedBoundaryId;
            var borderColor = isSelected ? _theme.SelectionColor : boundary.BorderColor;
            var fillBrush = GetBrush(boundary.FillColor);
            var pen = GetPen(borderColor, isSelected ? boundary.Thickness + 0.9 : boundary.Thickness, boundary.LineStyle);

            switch (boundary.Shape)
            {
                case BoundaryShape.Rectangle:
                    dc.DrawRectangle(fillBrush, pen, rect);
                    break;
                case BoundaryShape.Wave:
                    dc.DrawGeometry(fillBrush, pen, CreateWavyRectGeometry(rect, amplitude: 4.5, wavelength: 22.0, cloud: false));
                    break;
                case BoundaryShape.Cloud:
                    dc.DrawGeometry(fillBrush, pen, CreateWavyRectGeometry(rect, amplitude: 7.5, wavelength: 26.0, cloud: true));
                    break;
                case BoundaryShape.Zigzag:
                    dc.DrawGeometry(fillBrush, pen, CreateZigzagRectGeometry(rect, amplitude: 4.5, step: 14.0));
                    break;
                case BoundaryShape.RoundedRect:
                default:
                    dc.DrawRoundedRectangle(fillBrush, pen, rect, 14, 14);
                    break;
            }

            if (!string.IsNullOrWhiteSpace(boundary.Label))
            {
                var ft = CreateFormattedText(boundary.Label, 11, true, false, "#FFFFFF", 200);
                var badge = new Rect(rect.Left + 10, rect.Top - ft.Height / 2 - 2, ft.Width + 12, ft.Height + 4);
                dc.DrawRoundedRectangle(GetBrush(borderColor), null, badge, 5, 5);
                dc.DrawText(ft, new Point(badge.Left + 6, badge.Top + 2));
            }
        }
    }

    private static PathGeometry CreateWavyRectGeometry(Rect r, double amplitude, double wavelength, bool cloud)
    {
        var pts = new List<Point>();
        var segments = new PathSegmentCollection();

        void AddEdge(Point a, Point b)
        {
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            var count = Math.Max(2, (int)Math.Round(len / wavelength));
            var nx = dy / Math.Max(1, len);
            var ny = -dx / Math.Max(1, len);

            for (var i = 0; i < count; i++)
            {
                var t0 = i / (double)count;
                var t1 = (i + 1) / (double)count;
                var tm = (t0 + t1) / 2.0;
                var sign = cloud ? 1.0 : (i % 2 == 0 ? 1.0 : -1.0);
                var ctrl = new Point(a.X + dx * tm + nx * amplitude * sign, a.Y + dy * tm + ny * amplitude * sign);
                var end = new Point(a.X + dx * t1, a.Y + dy * t1);
                segments.Add(new QuadraticBezierSegment(ctrl, end, true));
            }
        }

        var tl = new Point(r.Left, r.Top);
        var tr = new Point(r.Right, r.Top);
        var br = new Point(r.Right, r.Bottom);
        var bl = new Point(r.Left, r.Bottom);
        AddEdge(tl, tr);
        AddEdge(tr, br);
        AddEdge(br, bl);
        AddEdge(bl, tl);

        var geo = new PathGeometry(new[] { new PathFigure(tl, segments, true) });
        geo.Freeze();
        return geo;
    }

    private static PathGeometry CreateZigzagRectGeometry(Rect r, double amplitude, double step)
    {
        var segments = new PathSegmentCollection();
        void AddEdge(Point a, Point b)
        {
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            var count = Math.Max(2, (int)Math.Round(len / step));
            var nx = dy / Math.Max(1, len);
            var ny = -dx / Math.Max(1, len);
            for (var i = 0; i < count; i++)
            {
                var tm = (i + 0.5) / count;
                var t1 = (i + 1.0) / count;
                var sign = i % 2 == 0 ? 1.0 : -1.0;
                segments.Add(new LineSegment(new Point(a.X + dx * tm + nx * amplitude * sign, a.Y + dy * tm + ny * amplitude * sign), true));
                segments.Add(new LineSegment(new Point(a.X + dx * t1, a.Y + dy * t1), true));
            }
        }

        var tl = new Point(r.Left, r.Top);
        var tr = new Point(r.Right, r.Top);
        var br = new Point(r.Right, r.Bottom);
        var bl = new Point(r.Left, r.Bottom);
        AddEdge(tl, tr);
        AddEdge(tr, br);
        AddEdge(br, bl);
        AddEdge(bl, tl);

        var geo = new PathGeometry(new[] { new PathFigure(tl, segments, true) });
        geo.Freeze();
        return geo;
    }

    private (LayoutRect GroupRect, BranchSide Side, Rect TextBoxRect)? ComputeSummaryGeometry(TopicSummary summary)
    {
        var visible = TreeOperations.EnumerateVisibleNodes(_document).ToDictionary(n => n.Id);
        LayoutRect? union = null;
        var leftVotes = 0;
        var rightVotes = 0;
        foreach (var id in summary.NodeIds)
        {
            if (!visible.TryGetValue(id, out var node)) continue;
            union = union.HasValue ? LayoutRect.Union(union.Value, node.SubtreeBounds) : node.SubtreeBounds;
            if (node.EffectiveSide == BranchSide.Left) leftVotes++; else rightVotes++;
        }
        if (union == null) return null;

        var side = leftVotes > rightVotes ? BranchSide.Left : BranchSide.Right;
        var ft = CreateFormattedText(string.IsNullOrWhiteSpace(summary.Text) ? "Summary" : summary.Text, 12.0, true, false, "#FFFFFF", 180);
        var boxW = Math.Max(74, ft.Width + 20);
        var boxH = Math.Max(26, ft.Height + 10);
        var midY = union.Value.CenterY;

        var boxX = side == BranchSide.Right
            ? union.Value.Right + 26
            : union.Value.Left - 26 - boxW;
        var textRect = new Rect(boxX, midY - boxH / 2, boxW, boxH);
        return (union.Value, side, textRect);
    }

    private void DrawSummaries(DrawingContext dc, bool includeInteractiveChrome)
    {
        foreach (var summary in _document.Summaries)
        {
            var geom = ComputeSummaryGeometry(summary);
            if (geom == null) continue;
            var (group, side, box) = geom.Value;
            var isSelected = includeInteractiveChrome && summary.Id == _selectedSummaryId;
            var color = isSelected ? _theme.SelectionColor : summary.Color;
            var pen = GetPen(color, isSelected ? summary.Thickness + 0.8 : summary.Thickness, LinePattern.Solid);

            var dir = side == BranchSide.Right ? 1.0 : -1.0;
            var xBase = side == BranchSide.Right ? group.Right + 6 : group.Left - 6;
            var xMid = xBase + dir * 9;
            var xTip = xBase + dir * 20;
            var yTop = group.Top + 4;
            var yBot = group.Bottom - 4;
            var yMid = (yTop + yBot) / 2.0;

            PathGeometry bracketGeo;
            switch (summary.BracketShape)
            {
                case SummaryBracketShape.Straight:
                    bracketGeo = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(xMid, yTop), new PathSegment[] { new LineSegment(new Point(xMid, yBot), true) }, false),
                        new PathFigure(new Point(xMid, yMid), new PathSegment[] { new LineSegment(new Point(xTip, yMid), true) }, false)
                    });
                    break;
                case SummaryBracketShape.Elbow:
                    bracketGeo = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(xBase, yTop), new PathSegment[]
                        {
                            new LineSegment(new Point(xMid, yTop), true),
                            new LineSegment(new Point(xMid, yBot), true),
                            new LineSegment(new Point(xBase, yBot), true)
                        }, false),
                        new PathFigure(new Point(xMid, yMid), new PathSegment[] { new LineSegment(new Point(xTip, yMid), true) }, false)
                    });
                    break;
                case SummaryBracketShape.Angle:
                    bracketGeo = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(xBase, yTop), new PathSegment[]
                        {
                            new LineSegment(new Point(xTip, yMid), true),
                            new LineSegment(new Point(xBase, yBot), true)
                        }, false)
                    });
                    break;
                case SummaryBracketShape.Curve:
                    bracketGeo = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(xBase, yTop), new PathSegment[]
                        {
                            new QuadraticBezierSegment(new Point(xTip, yMid), new Point(xBase, yBot), true)
                        }, false)
                    });
                    break;
                case SummaryBracketShape.Brace:
                default:
                    bracketGeo = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(xBase, yTop), new PathSegment[]
                        {
                            new BezierSegment(new Point(xMid + dir * 3, yTop), new Point(xMid - dir * 2, yMid), new Point(xTip, yMid), true),
                            new BezierSegment(new Point(xMid - dir * 2, yMid), new Point(xMid + dir * 3, yBot), new Point(xBase, yBot), true)
                        }, false)
                    });
                    break;
            }
            bracketGeo.Freeze();
            dc.DrawGeometry(null, pen, bracketGeo);

            dc.DrawRoundedRectangle(GetBrush(color), isSelected ? GetPen("#FFFFFF", 1.5, LinePattern.Solid) : null, box, 6, 6);
            var ft = CreateFormattedText(string.IsNullOrWhiteSpace(summary.Text) ? "Summary" : summary.Text, 12.0, true, false, "#FFFFFF", 180);
            dc.DrawText(ft, new Point(box.Left + (box.Width - ft.Width) / 2, box.Top + (box.Height - ft.Height) / 2));
        }
    }

    private static Point ResolveAnchorPoint(TopicNode node, AnchorSide anchor, TopicNode other)
    {
        var side = anchor;
        if (side == AnchorSide.Auto)
        {
            var dx = other.Bounds.CenterX - node.Bounds.CenterX;
            var dy = other.Bounds.CenterY - node.Bounds.CenterY;
            if (Math.Abs(dx) >= Math.Abs(dy))
                side = dx >= 0 ? AnchorSide.Right : AnchorSide.Left;
            else
                side = dy >= 0 ? AnchorSide.Bottom : AnchorSide.Top;
        }

        return side switch
        {
            AnchorSide.Top => new Point(node.Bounds.CenterX, node.Bounds.Top),
            AnchorSide.Bottom => new Point(node.Bounds.CenterX, node.Bounds.Bottom),
            AnchorSide.Left => new Point(node.Bounds.Left, node.Bounds.CenterY),
            AnchorSide.Right => new Point(node.Bounds.Right, node.Bounds.CenterY),
            _ => new Point(node.Bounds.CenterX, node.Bounds.CenterY)
        };
    }

    private static AnchorSide SnapToNodeAnchor(TopicNode node, Point worldPos)
    {
        var candidates = new (AnchorSide Side, Point Pt)[]
        {
            (AnchorSide.Top, new Point(node.Bounds.CenterX, node.Bounds.Top)),
            (AnchorSide.Right, new Point(node.Bounds.Right, node.Bounds.CenterY)),
            (AnchorSide.Bottom, new Point(node.Bounds.CenterX, node.Bounds.Bottom)),
            (AnchorSide.Left, new Point(node.Bounds.Left, node.Bounds.CenterY))
        };
        return candidates
            .OrderBy(c => (c.Pt.X - worldPos.X) * (c.Pt.X - worldPos.X) + (c.Pt.Y - worldPos.Y) * (c.Pt.Y - worldPos.Y))
            .First().Side;
    }

    private (Point P0, Point Ctrl, Point P2) ComputeRelationshipPoints(TopicRelationship rel, TopicNode src, TopicNode dst)
    {
        var p0 = ResolveAnchorPoint(src, rel.SourceAnchor, dst);
        var p2 = ResolveAnchorPoint(dst, rel.TargetAnchor, src);
        var mid = new Point((p0.X + p2.X) / 2.0, (p0.Y + p2.Y) / 2.0);

        Point ctrl;
        if (rel.ControlOffsetX.HasValue && rel.ControlOffsetY.HasValue)
        {
            ctrl = new Point(mid.X + rel.ControlOffsetX.Value, mid.Y + rel.ControlOffsetY.Value);
        }
        else if (rel.Shape == RelationshipShape.Straight)
        {
            ctrl = mid;
        }
        else if (rel.Shape == RelationshipShape.Elbow)
        {
            ctrl = new Point(p2.X, p0.Y);
        }
        else
        {
            var dx = p2.X - p0.X;
            var dy = p2.Y - p0.Y;
            var dist = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy));
            var offset = Math.Min(90.0, Math.Max(36.0, dist * 0.28));

            // Bow cleanly outward when both anchors are on the same outer side
            if (rel.SourceAnchor == AnchorSide.Right && rel.TargetAnchor == AnchorSide.Right)
            {
                ctrl = new Point(Math.Max(p0.X, p2.X) + offset, mid.Y);
            }
            else if (rel.SourceAnchor == AnchorSide.Left && rel.TargetAnchor == AnchorSide.Left)
            {
                ctrl = new Point(Math.Min(p0.X, p2.X) - offset, mid.Y);
            }
            else
            {
                ctrl = new Point(mid.X - (dy / dist) * offset, mid.Y + (dx / dist) * offset);
            }
        }

        return (p0, ctrl, p2);
    }

    private void DrawRelationships(DrawingContext dc, bool includeInteractiveChrome)
    {
        foreach (var rel in _document.Relationships)
        {
            var src = TreeOperations.FindNode(_document, rel.SourceId);
            var dst = TreeOperations.FindNode(_document, rel.TargetId);
            if (src == null || dst == null) continue;

            var (p0, ctrl, p2) = ComputeRelationshipPoints(rel, src, dst);
            var isSelected = includeInteractiveChrome && rel.Id == _selectedRelationshipId;
            var color = isSelected ? _theme.SelectionColor : rel.Color;
            var thickness = isSelected ? Math.Max(2.2, rel.Thickness + 0.6) : rel.Thickness;
            var pen = GetPen(color, thickness, rel.LineStyle);

            Point labelPos;
            double startAngle, endAngle;

            if (rel.Shape == RelationshipShape.Straight)
            {
                dc.DrawLine(pen, p0, p2);
                labelPos = new Point((p0.X + p2.X) / 2.0, (p0.Y + p2.Y) / 2.0);
                endAngle = Math.Atan2(p2.Y - p0.Y, p2.X - p0.X);
                startAngle = Math.Atan2(p0.Y - p2.Y, p0.X - p2.X);
            }
            else if (rel.Shape == RelationshipShape.Elbow)
            {
                var fig = new PathFigure(p0, new PathSegment[]
                {
                    new LineSegment(ctrl, true),
                    new LineSegment(p2, true)
                }, false);
                var geo = new PathGeometry(new[] { fig });
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
                labelPos = ctrl;
                endAngle = Math.Atan2(p2.Y - ctrl.Y, p2.X - ctrl.X);
                startAngle = Math.Atan2(p0.Y - ctrl.Y, p0.X - ctrl.X);
            }
            else
            {
                var fig = new PathFigure(p0, new PathSegment[] { new QuadraticBezierSegment(ctrl, p2, true) }, false);
                var geo = new PathGeometry(new[] { fig });
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
                labelPos = new Point(
                    0.25 * p0.X + 0.5 * ctrl.X + 0.25 * p2.X,
                    0.25 * p0.Y + 0.5 * ctrl.Y + 0.25 * p2.Y);
                endAngle = Math.Atan2(p2.Y - ctrl.Y, p2.X - ctrl.X);
                startAngle = Math.Atan2(p0.Y - ctrl.Y, p0.X - ctrl.X);
            }

            DrawLineEnding(dc, p0, startAngle, rel.StartEnding, color, thickness);
            DrawLineEnding(dc, p2, endAngle, rel.EndEnding, color, thickness);

            if (!string.IsNullOrWhiteSpace(rel.Label))
            {
                var labelTextColor = rel.TransparentLabelPill ? color : "#FFFFFF";
                var ft = CreateFormattedText(rel.Label, 11.5, true, false, labelTextColor, 180);
                var padW = ft.Width + 16;
                var padH = ft.Height + 6;

                var canvasBgHex = !string.IsNullOrWhiteSpace(_document.CustomBackgroundColor)
                    ? _document.CustomBackgroundColor!
                    : _theme.CanvasBackground;
                var fillBrush = rel.TransparentLabelPill ? GetBrush(canvasBgHex) : GetBrush(color);
                var borderPen = rel.TransparentLabelPill && rel.LabelBorderThickness > 0.05
                    ? GetPen(color, rel.LabelBorderThickness, LinePattern.Solid)
                    : null;

                switch (rel.LabelShape)
                {
                    case RelationshipLabelShape.Circle:
                    {
                        var r = Math.Max(padW, padH) / 2.0;
                        dc.DrawEllipse(fillBrush, borderPen, labelPos, r, r);
                        break;
                    }
                    case RelationshipLabelShape.Square:
                    {
                        var side = Math.Max(padW, padH);
                        var sqRect = new Rect(labelPos.X - side / 2.0, labelPos.Y - side / 2.0, side, side);
                        dc.DrawRoundedRectangle(fillBrush, borderPen, sqRect, 3, 3);
                        break;
                    }
                    case RelationshipLabelShape.Rectangle:
                    {
                        var rectBox = new Rect(labelPos.X - padW / 2.0, labelPos.Y - padH / 2.0, padW, padH);
                        dc.DrawRoundedRectangle(fillBrush, borderPen, rectBox, 3, 3);
                        break;
                    }
                    case RelationshipLabelShape.Pill:
                    default:
                    {
                        var pillBox = new Rect(labelPos.X - padW / 2.0, labelPos.Y - padH / 2.0, padW, padH);
                        var pillR = pillBox.Height / 2.0;
                        dc.DrawRoundedRectangle(fillBrush, borderPen, pillBox, pillR, pillR);
                        break;
                    }
                }

                dc.DrawText(ft, new Point(labelPos.X - ft.Width / 2.0, labelPos.Y - ft.Height / 2.0));
            }

            // Draggable Anchor & Curvature handles when selected
            if (isSelected)
            {
                var guidePen = GetPen("#601A8CFF", 1.0, LinePattern.Dotted);
                if (rel.Shape != RelationshipShape.Straight)
                {
                    dc.DrawLine(guidePen, p0, ctrl);
                    dc.DrawLine(guidePen, ctrl, p2);

                    // Curvature control diamond handle
                    var dSize = 6.0;
                    var diamond = new PathGeometry(new[]
                    {
                        new PathFigure(new Point(ctrl.X, ctrl.Y - dSize), new PathSegment[]
                        {
                            new LineSegment(new Point(ctrl.X + dSize, ctrl.Y), true),
                            new LineSegment(new Point(ctrl.X, ctrl.Y + dSize), true),
                            new LineSegment(new Point(ctrl.X - dSize, ctrl.Y), true)
                        }, true)
                    });
                    diamond.Freeze();
                    dc.DrawGeometry(Brushes.White, GetPen(_theme.SelectionColor, 1.8, LinePattern.Solid), diamond);
                }

                // Draggable Source & Target anchor handles
                dc.DrawEllipse(Brushes.White, GetPen(_theme.SelectionColor, 1.8, LinePattern.Solid), p0, 5.5, 5.5);
                dc.DrawEllipse(Brushes.White, GetPen(_theme.SelectionColor, 1.8, LinePattern.Solid), p2, 5.5, 5.5);
            }
        }
    }

    private void DrawLineEnding(DrawingContext dc, Point tip, double angle, LineEnding ending, string color, double thickness)
    {
        if (ending == LineEnding.None) return;
        var size = 9.0 + thickness * 1.4;
        var brush = GetBrush(color);
        var pen = GetPen(color, Math.Max(1.6, thickness), LinePattern.Solid);

        switch (ending)
        {
            case LineEnding.FilledArrow:
            {
                var a1 = new Point(tip.X - size * Math.Cos(angle - 0.42), tip.Y - size * Math.Sin(angle - 0.42));
                var a2 = new Point(tip.X - size * Math.Cos(angle + 0.42), tip.Y - size * Math.Sin(angle + 0.42));
                var geo = new PathGeometry(new[] { new PathFigure(tip, new PathSegment[] { new LineSegment(a1, true), new LineSegment(a2, true) }, true) });
                geo.Freeze();
                dc.DrawGeometry(brush, null, geo);
                break;
            }
            case LineEnding.OpenArrow:
            {
                var a1 = new Point(tip.X - size * Math.Cos(angle - 0.48), tip.Y - size * Math.Sin(angle - 0.48));
                var a2 = new Point(tip.X - size * Math.Cos(angle + 0.48), tip.Y - size * Math.Sin(angle + 0.48));
                dc.DrawLine(pen, a1, tip);
                dc.DrawLine(pen, a2, tip);
                break;
            }
            case LineEnding.Circle:
            {
                var r = 3.5 + thickness * 0.6;
                var center = new Point(tip.X - r * Math.Cos(angle), tip.Y - r * Math.Sin(angle));
                dc.DrawEllipse(brush, null, center, r, r);
                break;
            }
            case LineEnding.Diamond:
            {
                var half = size * 0.55;
                var mid = new Point(tip.X - half * Math.Cos(angle), tip.Y - half * Math.Sin(angle));
                var back = new Point(tip.X - half * 2 * Math.Cos(angle), tip.Y - half * 2 * Math.Sin(angle));
                var perpX = -Math.Sin(angle) * (half * 0.55);
                var perpY = Math.Cos(angle) * (half * 0.55);
                var geo = new PathGeometry(new[]
                {
                    new PathFigure(tip, new PathSegment[]
                    {
                        new LineSegment(new Point(mid.X + perpX, mid.Y + perpY), true),
                        new LineSegment(back, true),
                        new LineSegment(new Point(mid.X - perpX, mid.Y - perpY), true)
                    }, true)
                });
                geo.Freeze();
                dc.DrawGeometry(brush, null, geo);
                break;
            }
        }
    }

    private void DrawNodesRecursive(DrawingContext dc, TopicNode node, bool includeInteractiveChrome)
    {
        DrawSingleNode(dc, node, includeInteractiveChrome);

        if (node.IsCollapsed) return;
        foreach (var child in node.Children)
        {
            DrawNodesRecursive(dc, child, includeInteractiveChrome);
        }
    }

    private void DrawSingleNode(DrawingContext dc, TopicNode node, bool includeInteractiveChrome)
    {
        var rect = ToRect(node.Bounds);
        var shape = LayoutEngine.GetEffectiveShape(node);
        var isSelected = includeInteractiveChrome && _selectedNodeIds.Contains(node.Id);
        var isPrimarySelected = includeInteractiveChrome && node.Id == _selectedNodeId && _selectedNodeIds.Count == 1;
        var isHovered = includeInteractiveChrome && node.Id == _hoveredNodeId;
        var isSearchMatch = includeInteractiveChrome && _searchMatchIds.Contains(node.Id);
        var isActiveMatch = includeInteractiveChrome && node.Id == _activeSearchMatchId;

        // Search highlight glow
        if (isSearchMatch)
        {
            var glowRect = ToRect(node.Bounds.Inflate(4, 4));
            var glowBrush = new SolidColorBrush(isActiveMatch
                ? Color.FromArgb(140, 0xFF, 0xB7, 0x03)
                : Color.FromArgb(80, 0xFF, 0xD1, 0x66));
            dc.DrawRoundedRectangle(glowBrush, GetPen("#F59E0B", isActiveMatch ? 2.2 : 1.2, false), glowRect, 7, 7);
        }

        // Resolve colors
        string textColor;
        if (shape == TopicShape.Underline)
        {
            textColor = node.Style.TextColor ?? _theme.SubtopicText;

            // Optional custom fill on an underline topic
            if (!string.IsNullOrWhiteSpace(node.Style.FillColor))
            {
                dc.DrawRoundedRectangle(GetBrush(node.Style.FillColor), null, rect, 4, 4);
            }
            else if (isHovered && !isSelected)
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(30, 0xFF, 0xFF, 0xFF)), null, rect, 4, 4);
            }

            // Crisp bottom underline (inherits colored branch tint when enabled)
            var ulColor = node.Style.BorderColor ?? (_document.ColoredBranches ? GetBranchColorHex(node) : _theme.LineColor);
            dc.DrawLine(GetPen(ulColor, 1.15, false), new Point(rect.Left, rect.Bottom), new Point(rect.Right, rect.Bottom));
        }
        else
        {
            var autoBranchFill = _document.ColoredBranches && node.Depth == 1 ? GetBranchColorHex(node) : null;
            var fillStart = node.Style.FillColor ?? autoBranchFill ?? (node.Depth == 0 ? _theme.RootFillStart : node.Depth == 1 ? _theme.MainBranchFillStart : _theme.SubtopicFill);
            var fillEnd = node.Style.FillColorEnd ?? node.Style.FillColor ?? autoBranchFill ?? (node.Depth == 0 ? _theme.RootFillEnd : node.Depth == 1 ? _theme.MainBranchFillEnd : _theme.SubtopicFill);
            var borderColor = node.Style.BorderColor ?? autoBranchFill ?? (node.Depth == 0 ? _theme.RootBorder : node.Depth == 1 ? _theme.MainBranchBorder : _theme.SubtopicBorder);
            textColor = node.Style.TextColor ?? (node.Depth <= 1 ? (node.Depth == 0 ? _theme.RootText : _theme.MainBranchText) : _theme.SubtopicText);

            var fillBrush = new LinearGradientBrush(
                ParseColor(fillStart),
                ParseColor(fillEnd),
                new Point(0.5, 0),
                new Point(0.5, 1));
            fillBrush.Freeze();

            var borderPen = GetPen(borderColor, 1.0, false);
            var shadowBrush = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0));

            if (shape == TopicShape.Ellipse)
            {
                var shadowCenter = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2 + 2.5);
                dc.DrawEllipse(shadowBrush, null, shadowCenter, rect.Width / 2, rect.Height / 2);
                dc.DrawEllipse(fillBrush, borderPen, new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2), rect.Width / 2, rect.Height / 2);
            }
            else
            {
                var radius = shape == TopicShape.Pill ? 6.0 : (node.Depth == 0 ? 9.0 : 6.0);
                var shadowRect = new Rect(rect.X, rect.Y + 2.2, rect.Width, rect.Height);
                dc.DrawRoundedRectangle(shadowBrush, null, shadowRect, radius, radius);
                dc.DrawRoundedRectangle(fillBrush, borderPen, rect, radius, radius);
            }
        }

        // Content layout inside node: [Checkbox] [Icons...] [Text] [Note] [Link]
        var padX = node.Depth == 0 ? 18.0 : (shape == TopicShape.Underline ? 6.0 : 10.0);
        var leftCursor = rect.Left + padX;
        var centerY = rect.Top + rect.Height / 2.0;

        if (node.IsTask)
        {
            var cb = ToRect(node.CheckboxBounds);
            if (node.IsCompleted)
            {
                dc.DrawRoundedRectangle(GetBrush("#2E9E5B"), GetPen("#1F7A44", 1.2, false), cb, 3, 3);
                var checkPen = GetPen("#FFFFFF", 1.8, false);
                dc.DrawLine(checkPen, new Point(cb.Left + 3, cb.Top + 7), new Point(cb.Left + 6, cb.Bottom - 3.5));
                dc.DrawLine(checkPen, new Point(cb.Left + 6, cb.Bottom - 3.5), new Point(cb.Right - 2.5, cb.Top + 3.5));
            }
            else
            {
                dc.DrawRoundedRectangle(GetBrush("#FFFFFF"), GetPen("#555555", 1.2, false), cb, 3, 3);
            }
            leftCursor += 20.0;
        }

        if (node.Icons.Count > 0)
        {
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (var icon in node.Icons)
            {
                MarkerRenderer.DrawMarker(dc, icon, new Rect(leftCursor, centerY - 8.5, 17, 17), dpi);
                leftCursor += 19.0;
            }
            leftCursor += 4.0;
        }

        var rightReserved = padX;
        if (!string.IsNullOrWhiteSpace(node.Hyperlink)) rightReserved += 18.0;
        if (!string.IsNullOrWhiteSpace(node.Notes)) rightReserved += 18.0;
        if (node.Attachments.Count > 0) rightReserved += 18.0;

        // Embedded local image (rendered neatly above topic text)
        var imageOffsetY = 0.0;
        if (node.RenderedImageWidth > 0 && node.RenderedImageHeight > 0 && !string.IsNullOrWhiteSpace(node.ImagePath))
        {
            var img = GetTopicImage(node.ImagePath);
            if (img != null)
            {
                var imgX = rect.Left + (rect.Width - node.RenderedImageWidth) / 2.0;
                var imgY = rect.Top + 7.0;
                var imgRect = new Rect(imgX, imgY, node.RenderedImageWidth, node.RenderedImageHeight);
                dc.DrawImage(img, imgRect);
                dc.DrawRoundedRectangle(null, GetPen("#30000000", 0.8, false), imgRect, 4, 4);
                imageOffsetY = node.RenderedImageHeight + 8.0;
            }
        }

        var textAvailWidth = Math.Max(20.0, rect.Right - rightReserved - leftCursor);
        var fontSize = LayoutEngine.GetEffectiveFontSize(node);
        var isBold = LayoutEngine.GetEffectiveBold(node);
        var ft = CreateFormattedText(node.Text, fontSize, isBold, node.Style.IsItalic, textColor, textAvailWidth);

        if (node.Style.IsUnderline || (node.IsTask && node.IsCompleted))
        {
            var dec = new TextDecorationCollection();
            if (node.Style.IsUnderline) dec.Add(TextDecorations.Underline);
            if (node.IsTask && node.IsCompleted) dec.Add(TextDecorations.Strikethrough);
            ft.SetTextDecorations(dec);
        }

        var textX = node.Depth == 0
            ? leftCursor + Math.Max(0, (textAvailWidth - ft.Width) / 2.0)
            : leftCursor + Math.Max(0, (textAvailWidth - ft.Width) / 2.0);
        if (shape == TopicShape.Underline)
        {
            textX = leftCursor;
        }
        var availTextH = rect.Height - imageOffsetY - (node.Labels.Count > 0 ? 20.0 : 0.0);
        var textY = rect.Top + imageOffsetY + Math.Max(2, (availTextH - ft.Height) / 2.0);

        // Hide underlying text while inline editor is open on this node
        if (node.Id != _editingNodeId)
        {
            dc.DrawText(ft, new Point(textX, textY));
        }

        // Topic Label tag pills
        if (node.Labels.Count > 0)
        {
            var tagX = leftCursor;
            var tagY = rect.Bottom - 18;
            foreach (var tag in node.Labels)
            {
                var tagFt = CreateFormattedText(tag, 9.5, true, false, "#FFFFFF", 100);
                var pill = new Rect(tagX, tagY, tagFt.Width + 10, 14);
                if (pill.Right > rect.Right - 4) break;
                dc.DrawRoundedRectangle(GetBrush("#4A626D"), null, pill, 7, 7);
                dc.DrawText(tagFt, new Point(pill.X + 5, pill.Y + (pill.Height - tagFt.Height) / 2));
                tagX = pill.Right + 4;
            }
        }

        // Note badge
        if (node.NoteBadgeBounds.Width > 0)
        {
            var nb = ToRect(node.NoteBadgeBounds);
            dc.DrawRoundedRectangle(GetBrush(_theme.BadgeBackground), GetPen(_theme.BadgeBorder, 0.9, false), nb, 3, 3);
            var linePen = GetPen(_theme.BadgeBorder, 1.0, false);
            dc.DrawLine(linePen, new Point(nb.Left + 3.5, nb.Top + 5), new Point(nb.Right - 3.5, nb.Top + 5));
            dc.DrawLine(linePen, new Point(nb.Left + 3.5, nb.Top + 8), new Point(nb.Right - 3.5, nb.Top + 8));
            dc.DrawLine(linePen, new Point(nb.Left + 3.5, nb.Top + 11), new Point(nb.Right - 5.5, nb.Top + 11));
        }

        // Hyperlink badge
        if (node.LinkBadgeBounds.Width > 0)
        {
            var lb = ToRect(node.LinkBadgeBounds);
            dc.DrawRoundedRectangle(GetBrush(_theme.BadgeBackground), GetPen("#1A73E8", 1.0, false), lb, 3, 3);
            var linkFt = CreateFormattedText("↗", 10.5, true, false, "#1A73E8", 0);
            dc.DrawText(linkFt, new Point(lb.X + (lb.Width - linkFt.Width) / 2, lb.Y + (lb.Height - linkFt.Height) / 2 - 0.5));
        }

        // Attachment badge
        if (node.AttachmentBadgeBounds.Width > 0)
        {
            var ab = ToRect(node.AttachmentBadgeBounds);
            dc.DrawRoundedRectangle(GetBrush(_theme.BadgeBackground), GetPen(_theme.BadgeBorder, 0.9, false), ab, 3, 3);
            var attFt = CreateFormattedText("📎", 9.5, false, false, "#333333", 0);
            dc.DrawText(attFt, new Point(ab.X + (ab.Width - attFt.Width) / 2, ab.Y + (ab.Height - attFt.Height) / 2 - 0.5));
        }

        // XMind-style Callout speech bubble floating above the topic
        if (!string.IsNullOrWhiteSpace(node.Callout))
        {
            var cFt = CreateFormattedText(node.Callout, 11.0, false, false, "#3D2B1F", 190);
            var bw = Math.Max(48, cFt.Width + 16);
            var bh = Math.Max(22, cFt.Height + 8);
            var bx = rect.Left + (rect.Width - bw) / 2.0;
            var by = rect.Top - bh - 12.0;
            var bubbleRect = new Rect(bx, by, bw, bh);

            var tailX = rect.Left + rect.Width / 2.0;
            var tailGeo = new PathGeometry(new[]
            {
                new PathFigure(new Point(tailX - 5, bubbleRect.Bottom - 1), new PathSegment[]
                {
                    new LineSegment(new Point(tailX, rect.Top - 2), true),
                    new LineSegment(new Point(tailX + 5, bubbleRect.Bottom - 1), true)
                }, true)
            });
            tailGeo.Freeze();

            dc.DrawRoundedRectangle(GetBrush("#FFF7D6"), GetPen("#D9A441", 1.2, false), bubbleRect, 8, 8);
            dc.DrawGeometry(GetBrush("#FFF7D6"), GetPen("#D9A441", 1.1, false), tailGeo);
            dc.DrawText(cFt, new Point(bubbleRect.Left + 8, bubbleRect.Top + 4));
        }

        // Collapse / Expand badge
        if (node.CollapseButtonBounds.Width > 0 && (node.IsCollapsed || isHovered || isSelected))
        {
            var cb = ToRect(node.CollapseButtonBounds);
            dc.DrawEllipse(GetBrush(_theme.BadgeBackground), GetPen(_theme.BadgeBorder, 1.1, false),
                new Point(cb.X + cb.Width / 2, cb.Y + cb.Height / 2), cb.Width / 2, cb.Height / 2);

            var label = node.IsCollapsed ? node.CountDescendants().ToString() : "−";
            var cFt = CreateFormattedText(label, node.IsCollapsed ? 9.0 : 11.0, true, false, "#222222", 0);
            dc.DrawText(cFt, new Point(cb.X + (cb.Width - cFt.Width) / 2, cb.Y + (cb.Height - cFt.Height) / 2 - 0.5));
        }

        // Selection ring + Mindomo quick-add handles
        if (isSelected)
        {
            var selRect = ToRect(node.Bounds.Inflate(2.5, 2.5));
            var selRadius = shape == TopicShape.Underline ? 4.0 : 9.0;
            dc.DrawRoundedRectangle(null, GetPen(_theme.SelectionColor, 2.0, false), selRect, selRadius, selRadius);

            if (isPrimarySelected)
            {
                _quickAddRightBounds = default;
                _quickAddLeftBounds = default;

                const double handleR = 4.5;
                if (node.Depth == 0)
                {
                    var rCenter = new Point(selRect.Right, selRect.Top + selRect.Height / 2);
                    var lCenter = new Point(selRect.Left, selRect.Top + selRect.Height / 2);
                    dc.DrawEllipse(Brushes.White, GetPen(_theme.SelectionColor, 1.6, false), rCenter, handleR, handleR);
                    dc.DrawEllipse(Brushes.White, GetPen(_theme.SelectionColor, 1.6, false), lCenter, handleR, handleR);
                    _quickAddRightBounds = new LayoutRect(rCenter.X - 7, rCenter.Y - 7, 14, 14);
                    _quickAddLeftBounds = new LayoutRect(lCenter.X - 7, lCenter.Y - 7, 14, 14);
                }
                else if (node.EffectiveSide == BranchSide.Right && node.Children.Count == 0)
                {
                    var rCenter = new Point(selRect.Right, selRect.Top + selRect.Height / 2);
                    dc.DrawEllipse(Brushes.White, GetPen(_theme.SelectionColor, 1.6, false), rCenter, handleR, handleR);
                    _quickAddRightBounds = new LayoutRect(rCenter.X - 7, rCenter.Y - 7, 14, 14);
                }
                else if (node.EffectiveSide == BranchSide.Left && node.Children.Count == 0)
                {
                    var lCenter = new Point(selRect.Left, selRect.Top + selRect.Height / 2);
                    dc.DrawEllipse(Brushes.White, GetPen(_theme.SelectionColor, 1.6, false), lCenter, handleR, handleR);
                    _quickAddLeftBounds = new LayoutRect(lCenter.X - 7, lCenter.Y - 7, 14, 14);
                }
            }
        }
    }

    // ==================== PNG EXPORT ====================

    public void ExportToPng(string filePath, double margin = 48.0, double scale = 2.0)
    {
        RefreshLayout();
        var bounds = _contentBounds.Inflate(margin, margin);
        var pixelW = Math.Max(100, (int)Math.Ceiling(bounds.Width * scale));
        var pixelH = Math.Max(100, (int)Math.Ceiling(bounds.Height * scale));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            DrawBackground(dc, new Rect(0, 0, bounds.Width * scale, bounds.Height * scale));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
            RenderWorld(dc, includeInteractiveChrome: false);
            dc.Pop();
            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(pixelW, pixelH, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }

    // ==================== MOUSE & INPUT ====================

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);

        if (_editingNodeId != null)
        {
            CommitInlineEdit();
        }

        Focus();
        CanvasInteractionStarted?.Invoke();
        var screenPos = e.GetPosition(this);
        var worldPos = ScreenToWorld(screenPos);
        _mouseWorldPos = worldPos;

        // Middle button always pans
        if (e.ChangedButton == MouseButton.Middle)
        {
            StartPan(screenPos);
            e.Handled = true;
            return;
        }

        // Right-click: Topic context menu on node, or Mindomo Diagram Background popover on empty canvas
        if (e.ChangedButton == MouseButton.Right)
        {
            if (_relationshipSourceId != null)
            {
                CancelRelationshipMode();
                e.Handled = true;
                return;
            }

            var rightHit = HitTestNode(worldPos);
            if (rightHit != null)
            {
                if (!_selectedNodeIds.Contains(rightHit.Id))
                {
                    SelectNode(rightHit);
                }
                TopicRightClicked?.Invoke(rightHit, screenPos);
            }
            else
            {
                CanvasRightClicked?.Invoke(screenPos, worldPos);
            }
            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Left) return;

        // Relationship creation mode: click target node
        if (_relationshipSourceId != null)
        {
            var hitTarget = HitTestNode(worldPos);
            if (hitTarget != null && hitTarget.Id != _relationshipSourceId)
            {
                var srcId = _relationshipSourceId;
                CancelRelationshipMode();
                RelationshipCreated?.Invoke(srcId, hitTarget.Id);
            }
            else
            {
                CancelRelationshipMode();
            }
            e.Handled = true;
            return;
        }

        // Relationship handle drag hit test (when a relationship is already selected)
        if (_selectedRelationshipId != null)
        {
            var selRel = SelectedRelationship;
            if (selRel != null)
            {
                var src = TreeOperations.FindNode(_document, selRel.SourceId);
                var dst = TreeOperations.FindNode(_document, selRel.TargetId);
                if (src != null && dst != null)
                {
                    var (p0, ctrl, p2) = ComputeRelationshipPoints(selRel, src, dst);
                    if (selRel.Shape != RelationshipShape.Straight && Dist(worldPos, ctrl) <= 11.0)
                    {
                        _draggingRelHandle = RelHandleKind.Control;
                        _relHandleUndoRecorded = false;
                        Cursor = Cursors.SizeAll;
                        CaptureMouse();
                        e.Handled = true;
                        return;
                    }
                    if (Dist(worldPos, p0) <= 11.0)
                    {
                        _draggingRelHandle = RelHandleKind.SourceAnchor;
                        _relHandleUndoRecorded = false;
                        Cursor = Cursors.Hand;
                        CaptureMouse();
                        e.Handled = true;
                        return;
                    }
                    if (Dist(worldPos, p2) <= 11.0)
                    {
                        _draggingRelHandle = RelHandleKind.TargetAnchor;
                        _relHandleUndoRecorded = false;
                        Cursor = Cursors.Hand;
                        CaptureMouse();
                        e.Handled = true;
                        return;
                    }
                }
            }
        }

        // Quick-add handle clicks on currently selected node
        var selected = SelectedNode;
        if (selected != null && _selectedNodeIds.Count == 1)
        {
            if (_quickAddRightBounds.Width > 0 && _quickAddRightBounds.Contains(worldPos.X, worldPos.Y))
            {
                QuickAddChildRequested?.Invoke(selected, BranchSide.Right);
                e.Handled = true;
                return;
            }
            if (_quickAddLeftBounds.Width > 0 && _quickAddLeftBounds.Contains(worldPos.X, worldPos.Y))
            {
                QuickAddChildRequested?.Invoke(selected, BranchSide.Left);
                e.Handled = true;
                return;
            }
        }

        // Collapse button hit test
        foreach (var node in TreeOperations.EnumerateVisibleNodes(_document))
        {
            if (node.CollapseButtonBounds.Width > 0 && node.CollapseButtonBounds.Contains(worldPos.X, worldPos.Y))
            {
                CollapseToggled?.Invoke(node);
                e.Handled = true;
                return;
            }
        }

        // Node hit test
        var hitNode = HitTestNode(worldPos);
        if (hitNode != null)
        {
            // Ctrl+Left-Click toggles multi-selection (Mindomo style!)
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                ToggleNodeSelection(hitNode);
                e.Handled = true;
                return;
            }

            if (hitNode.CheckboxBounds.Width > 0 && hitNode.CheckboxBounds.Contains(worldPos.X, worldPos.Y))
            {
                SelectNode(hitNode);
                TaskToggled?.Invoke(hitNode);
                e.Handled = true;
                return;
            }
            if (hitNode.NoteBadgeBounds.Width > 0 && hitNode.NoteBadgeBounds.Contains(worldPos.X, worldPos.Y))
            {
                SelectNode(hitNode);
                NoteBadgeClicked?.Invoke(hitNode);
                e.Handled = true;
                return;
            }
            if (hitNode.LinkBadgeBounds.Width > 0 && hitNode.LinkBadgeBounds.Contains(worldPos.X, worldPos.Y))
            {
                SelectNode(hitNode);
                LinkBadgeClicked?.Invoke(hitNode);
                e.Handled = true;
                return;
            }
            if (hitNode.AttachmentBadgeBounds.Width > 0 && hitNode.AttachmentBadgeBounds.Contains(worldPos.X, worldPos.Y))
            {
                SelectNode(hitNode);
                AttachmentBadgeClicked?.Invoke(hitNode);
                e.Handled = true;
                return;
            }

            SelectNode(hitNode);

            if (e.ClickCount == 2)
            {
                BeginInlineEdit(hitNode);
            }
            else if (hitNode.Id != _document.Root.Id)
            {
                _draggingNode = hitNode;
                _dragStartScreen = screenPos;
                _dragCurrentWorld = worldPos;
                CaptureMouse();
            }

            e.Handled = true;
            return;
        }

        // Ctrl+Double-Click on empty canvas -> insert floating topic (Mindomo shortcut!)
        if (e.ClickCount == 2 && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            FloatingTopicRequested?.Invoke(worldPos);
            e.Handled = true;
            return;
        }

        // Summary hit test
        var hitSummary = HitTestSummary(worldPos);
        if (hitSummary != null)
        {
            SelectSummary(hitSummary);
            if (e.ClickCount == 2) SummaryDoubleClicked?.Invoke(hitSummary);
            e.Handled = true;
            return;
        }

        // Relationship click hit test
        var hitRel = HitTestRelationship(worldPos);
        if (hitRel != null)
        {
            SelectRelationship(hitRel);
            if (e.ClickCount == 2) RelationshipDoubleClicked?.Invoke(hitRel);
            e.Handled = true;
            return;
        }

        // Boundary border / label hit test
        var hitBoundary = HitTestBoundary(worldPos);
        if (hitBoundary != null)
        {
            SelectBoundary(hitBoundary);
            e.Handled = true;
            return;
        }

        // Ctrl+Left-Click drag on empty canvas -> Marquee box multi-selection!
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _isMarqueeSelecting = true;
            _marqueeStartWorld = worldPos;
            _marqueeCurrentWorld = worldPos;
            _marqueeBaseSelection = new HashSet<string>(_selectedNodeIds);
            _selectedRelationshipId = null;
            _selectedBoundaryId = null;
            _selectedSummaryId = null;
            Cursor = Cursors.Cross;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // Empty canvas click -> clear selection and allow drag-to-pan
        SelectNode(null);
        StartPan(screenPos);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var screenPos = e.GetPosition(this);
        var worldPos = ScreenToWorld(screenPos);
        _mouseWorldPos = worldPos;

        if (_isMarqueeSelecting)
        {
            _marqueeCurrentWorld = worldPos;
            var rx = Math.Min(_marqueeStartWorld.X, _marqueeCurrentWorld.X);
            var ry = Math.Min(_marqueeStartWorld.Y, _marqueeCurrentWorld.Y);
            var rw = Math.Abs(_marqueeCurrentWorld.X - _marqueeStartWorld.X);
            var rh = Math.Abs(_marqueeCurrentWorld.Y - _marqueeStartWorld.Y);
            var marquee = new Rect(rx, ry, rw, rh);

            _selectedNodeIds.Clear();
            foreach (var id in _marqueeBaseSelection) _selectedNodeIds.Add(id);

            foreach (var node in TreeOperations.EnumerateVisibleNodes(_document))
            {
                if (marquee.IntersectsWith(ToRect(node.Bounds)) && !_selectedNodeIds.Contains(node.Id))
                {
                    _selectedNodeIds.Add(node.Id);
                }
            }
            _selectedNodeId = _selectedNodeIds.LastOrDefault();
            InvalidateVisual();
            return;
        }

        if (_draggingRelHandle != RelHandleKind.None)
        {
            var rel = SelectedRelationship;
            if (rel != null)
            {
                var src = TreeOperations.FindNode(_document, rel.SourceId);
                var dst = TreeOperations.FindNode(_document, rel.TargetId);
                if (src != null && dst != null)
                {
                    if (!_relHandleUndoRecorded)
                    {
                        _relHandleUndoRecorded = true;
                        RelationshipHandleDragStarting?.Invoke(rel);
                    }

                    if (_draggingRelHandle == RelHandleKind.Control)
                    {
                        var p0 = ResolveAnchorPoint(src, rel.SourceAnchor, dst);
                        var p2 = ResolveAnchorPoint(dst, rel.TargetAnchor, src);
                        var mid = new Point((p0.X + p2.X) / 2.0, (p0.Y + p2.Y) / 2.0);
                        rel.ControlOffsetX = worldPos.X - mid.X;
                        rel.ControlOffsetY = worldPos.Y - mid.Y;
                    }
                    else if (_draggingRelHandle == RelHandleKind.SourceAnchor)
                    {
                        rel.SourceAnchor = SnapToNodeAnchor(src, worldPos);
                    }
                    else if (_draggingRelHandle == RelHandleKind.TargetAnchor)
                    {
                        rel.TargetAnchor = SnapToNodeAnchor(dst, worldPos);
                    }
                    InvalidateVisual();
                }
            }
            return;
        }

        if (_isPanning)
        {
            _panX = _panStartX + (screenPos.X - _panStartScreen.X);
            _panY = _panStartY + (screenPos.Y - _panStartScreen.Y);
            UpdateInlineEditorPosition();
            InvalidateVisual();
            ViewportChanged?.Invoke();
            return;
        }

        if (_draggingNode != null)
        {
            var dx = screenPos.X - _dragStartScreen.X;
            var dy = screenPos.Y - _dragStartScreen.Y;
            if (!_isDraggingNode && Math.Sqrt(dx * dx + dy * dy) > 6.0)
            {
                _isDraggingNode = true;
                Cursor = Cursors.Hand;
            }

            if (_isDraggingNode)
            {
                _dragCurrentWorld = worldPos;
                _dropTargetNode = null;
                _dropTargetRootSide = null;
                _dropPosition = DropPosition.Inside;

                var candidate = HitTestNode(worldPos);
                if (candidate != null && candidate.Id != _draggingNode.Id && !TreeOperations.IsDescendant(_draggingNode, candidate.Id))
                {
                    _dropTargetNode = candidate;
                    if (candidate.Id == _document.Root.Id)
                    {
                        _dropPosition = DropPosition.Inside;
                        _dropTargetRootSide = worldPos.X >= candidate.Bounds.CenterX ? BranchSide.Right : BranchSide.Left;
                    }
                    else
                    {
                        var relY = (worldPos.Y - candidate.Bounds.Top) / Math.Max(1.0, candidate.Bounds.Height);
                        _dropPosition = relY < 0.28 ? DropPosition.Before :
                                        relY > 0.72 ? DropPosition.After :
                                        DropPosition.Inside;
                    }
                }
                else
                {
                    // Check vertical gap between topics so you can drag & drop directly into the space between siblings!
                    TopicNode? nearest = null;
                    var bestDist = double.MaxValue;
                    foreach (var n in TreeOperations.EnumerateVisibleNodes(_document))
                    {
                        if (n.Id == _document.Root.Id || n.Id == _draggingNode.Id) continue;
                        if (TreeOperations.IsDescendant(_draggingNode, n.Id)) continue;
                        if (_document.FloatingTopics.Contains(n)) continue;

                        var horizClearance = Math.Max(0, Math.Max(n.Bounds.Left - worldPos.X, worldPos.X - n.Bounds.Right));
                        var vertDist = Math.Abs(worldPos.Y - n.Bounds.CenterY);
                        if (horizClearance <= 120.0 && vertDist <= n.Bounds.Height / 2.0 + 90.0)
                        {
                            var score = vertDist + horizClearance * 1.5;
                            if (score < bestDist)
                            {
                                bestDist = score;
                                nearest = n;
                            }
                        }
                    }

                    if (nearest != null)
                    {
                        _dropTargetNode = nearest;
                        _dropPosition = worldPos.Y < nearest.Bounds.CenterY ? DropPosition.Before : DropPosition.After;
                    }
                    else if (!_document.FloatingTopics.Contains(_draggingNode))
                    {
                        // Open canvas space: find exact vertical slot among Level-1 branches on the cursor's side!
                        var targetSide = worldPos.X >= _document.Root.Bounds.CenterX ? BranchSide.Right : BranchSide.Left;
                        var sameSideBranches = _document.Root.Children
                            .Where(c => c.Id != _draggingNode.Id &&
                                        !TreeOperations.IsDescendant(_draggingNode, c.Id) &&
                                        c.EffectiveSide == targetSide)
                            .OrderBy(c => c.Bounds.CenterY)
                            .ToList();

                        if (sameSideBranches.Count == 0)
                        {
                            _dropTargetNode = _document.Root;
                            _dropPosition = DropPosition.Inside;
                            _dropTargetRootSide = targetSide;
                        }
                        else
                        {
                            var firstBelow = sameSideBranches.FirstOrDefault(b => b.Bounds.CenterY > worldPos.Y);
                            if (firstBelow != null)
                            {
                                _dropTargetNode = firstBelow;
                                _dropPosition = DropPosition.Before;
                                _dropTargetRootSide = targetSide;
                            }
                            else
                            {
                                _dropTargetNode = sameSideBranches[^1];
                                _dropPosition = DropPosition.After;
                                _dropTargetRootSide = targetSide;
                            }
                        }
                    }
                }
                InvalidateVisual();
            }
            return;
        }

        if (_relationshipSourceId != null)
        {
            InvalidateVisual();
            return;
        }

        // Hover tracking
        var hit = HitTestNode(worldPos);
        var newHoverId = hit?.Id;
        if (newHoverId != _hoveredNodeId)
        {
            _hoveredNodeId = newHoverId;
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);

        if (_isMarqueeSelecting)
        {
            _isMarqueeSelecting = false;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            InvalidateVisual();
            RelationshipSelected?.Invoke(null);
            BoundarySelected?.Invoke(null);
            SummarySelected?.Invoke(null);
            SelectionChanged?.Invoke(SelectedNode);
            ViewportChanged?.Invoke();
            return;
        }

        if (_draggingRelHandle != RelHandleKind.None)
        {
            var rel = SelectedRelationship;
            var changed = _relHandleUndoRecorded;
            _draggingRelHandle = RelHandleKind.None;
            _relHandleUndoRecorded = false;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            if (changed && rel != null) RelationshipGeometryChanged?.Invoke(rel);
            return;
        }

        if (_isPanning)
        {
            _isPanning = false;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();
            return;
        }

        if (_draggingNode != null)
        {
            var dragged = _draggingNode;
            var wasDragging = _isDraggingNode;
            var target = _dropTargetNode;
            var dropPos = _dropPosition;
            var side = _dropTargetRootSide;

            _draggingNode = null;
            _isDraggingNode = false;
            _dropTargetNode = null;
            _dropPosition = DropPosition.Inside;
            _dropTargetRootSide = null;
            Cursor = Cursors.Arrow;
            ReleaseMouseCapture();

            if (wasDragging)
            {
                if (target != null)
                {
                    NodeReparented?.Invoke(dragged, target, dropPos, side);
                }
                else if (dragged.IsFloating && _document.FloatingTopics.Contains(dragged))
                {
                    var worldPos = ScreenToWorld(e.GetPosition(this));
                    FloatingNodeMoved?.Invoke(dragged, worldPos.X - dragged.Width / 2, worldPos.Y - dragged.Height / 2);
                }
                InvalidateVisual();
            }
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var factor = e.Delta > 0 ? 1.12 : 1.0 / 1.12;
        SetZoom(_zoom * factor, e.GetPosition(this));
        e.Handled = true;
    }

    public bool TryDeleteSelectedRelationship()
    {
        if (_selectedRelationshipId != null)
        {
            var id = _selectedRelationshipId;
            _selectedRelationshipId = null;
            RelationshipDeleted?.Invoke(id);
            return true;
        }
        if (_selectedBoundaryId != null)
        {
            var id = _selectedBoundaryId;
            _selectedBoundaryId = null;
            BoundaryDeleted?.Invoke(id);
            return true;
        }
        if (_selectedSummaryId != null)
        {
            var id = _selectedSummaryId;
            _selectedSummaryId = null;
            SummaryDeleted?.Invoke(id);
            return true;
        }
        return false;
    }

    private void StartPan(Point screenPos)
    {
        _isPanning = true;
        _panStartScreen = screenPos;
        _panStartX = _panX;
        _panStartY = _panY;
        Cursor = Cursors.SizeAll;
        CaptureMouse();
    }

    private TopicNode? HitTestNode(Point worldPos)
    {
        // Reverse order so top-most drawn nodes hit first
        TopicNode? hit = null;
        foreach (var node in TreeOperations.EnumerateVisibleNodes(_document))
        {
            if (node.Bounds.Contains(worldPos.X, worldPos.Y))
            {
                hit = node;
            }
        }
        return hit;
    }

    private TopicRelationship? HitTestRelationship(Point worldPos)
    {
        foreach (var rel in _document.Relationships)
        {
            var src = TreeOperations.FindNode(_document, rel.SourceId);
            var dst = TreeOperations.FindNode(_document, rel.TargetId);
            if (src == null || dst == null) continue;

            var (p0, ctrl, p2) = ComputeRelationshipPoints(rel, src, dst);

            if (rel.Shape == RelationshipShape.Straight)
            {
                if (PointToSegmentDistance(worldPos, p0, p2) < 10.0) return rel;
            }
            else if (rel.Shape == RelationshipShape.Elbow)
            {
                if (PointToSegmentDistance(worldPos, p0, ctrl) < 10.0 ||
                    PointToSegmentDistance(worldPos, ctrl, p2) < 10.0) return rel;
            }
            else
            {
                for (var i = 0; i <= 20; i++)
                {
                    var t = i / 20.0;
                    var inv = 1.0 - t;
                    var bx = inv * inv * p0.X + 2 * inv * t * ctrl.X + t * t * p2.X;
                    var by = inv * inv * p0.Y + 2 * inv * t * ctrl.Y + t * t * p2.Y;
                    if (Dist(worldPos, new Point(bx, by)) < 11.0) return rel;
                }
            }
        }
        return null;
    }

    private TopicBoundary? HitTestBoundary(Point worldPos)
    {
        foreach (var b in _document.Boundaries)
        {
            var maybeRect = ComputeBoundaryRect(b);
            if (maybeRect == null) continue;
            var r = maybeRect.Value;
            var outer = r.Inflate(8, 8);
            var inner = r.Inflate(-8, -8);
            if (outer.Contains(worldPos.X, worldPos.Y) && !inner.Contains(worldPos.X, worldPos.Y))
            {
                return b;
            }
        }
        return null;
    }

    private TopicSummary? HitTestSummary(Point worldPos)
    {
        foreach (var s in _document.Summaries)
        {
            var geom = ComputeSummaryGeometry(s);
            if (geom == null) continue;
            if (geom.Value.TextBoxRect.Contains(worldPos)) return s;
        }
        return null;
    }

    private static double Dist(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double PointToSegmentDistance(Point p, Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lenSq = dx * dx + dy * dy;
        if (lenSq < 0.001) return Dist(p, a);
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0.0, 1.0);
        return Dist(p, new Point(a.X + t * dx, a.Y + t * dy));
    }

    // ==================== HELPERS ====================

    private FormattedText CreateFormattedText(string text, double fontSize, bool isBold, bool isItalic, string colorHex, double maxWidth)
    {
        var typeface = new Typeface(
            GetActiveFontFamily(),
            isItalic ? FontStyles.Italic : FontStyles.Normal,
            isBold ? FontWeights.SemiBold : FontWeights.Normal,
            FontStretches.Normal);

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (dpi <= 0) dpi = 1.0;

        return new FormattedText(
            text ?? string.Empty,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            GetBrush(colorHex),
            dpi)
        {
            MaxTextWidth = maxWidth > 0 ? maxWidth : 0
        };
    }

    private Brush GetBrush(string hex)
    {
        if (_brushCache.TryGetValue(hex, out var b)) return b;
        var brush = new SolidColorBrush(ParseColor(hex));
        brush.Freeze();
        _brushCache[hex] = brush;
        return brush;
    }

    private Pen GetPen(string hex, double thickness, bool dashed) =>
        GetPen(hex, thickness, dashed ? LinePattern.Dashed : LinePattern.Solid);

    private Pen GetPen(string hex, double thickness, LinePattern pattern)
    {
        var key = (hex, thickness, pattern);
        if (_penCache.TryGetValue(key, out var p)) return p;
        var pen = new Pen(GetBrush(hex), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        if (pattern == LinePattern.Dashed) pen.DashStyle = new DashStyle(new[] { 5.0, 4.0 }, 0);
        else if (pattern == LinePattern.Dotted) pen.DashStyle = new DashStyle(new[] { 1.2, 3.5 }, 0);
        pen.Freeze();
        _penCache[key] = pen;
        return pen;
    }

    private static Color ParseColor(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return Colors.DimGray;
        }
    }

    private static Rect ToRect(LayoutRect r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));
}
