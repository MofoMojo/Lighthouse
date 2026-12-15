using System.Text.Json.Serialization;

namespace MindMapper.Models;

public enum BranchSide
{
    Auto = 0,
    Right = 1,
    Left = 2
}

public enum TopicShape
{
    Auto = 0,
    RoundedRect = 1,
    Pill = 2,
    Underline = 3,
    Ellipse = 4
}

public sealed class TopicStyle
{
    public TopicShape Shape { get; set; } = TopicShape.Auto;
    public string? FillColor { get; set; }
    public string? FillColorEnd { get; set; }
    public string? BorderColor { get; set; }
    public string? TextColor { get; set; }
    public double? FontSize { get; set; }
    public bool? IsBold { get; set; }
    public bool IsItalic { get; set; }
    public bool IsUnderline { get; set; }

    public TopicStyle Clone() => new()
    {
        Shape = Shape,
        FillColor = FillColor,
        FillColorEnd = FillColorEnd,
        BorderColor = BorderColor,
        TextColor = TextColor,
        FontSize = FontSize,
        IsBold = IsBold,
        IsItalic = IsItalic,
        IsUnderline = IsUnderline
    };
}

public readonly record struct LayoutRect(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CenterX => X + Width / 2.0;
    public double CenterY => Y + Height / 2.0;

    public bool Contains(double px, double py) =>
        px >= X && px <= Right && py >= Y && py <= Bottom;

    public LayoutRect Inflate(double dx, double dy) =>
        new(X - dx, Y - dy, Width + dx * 2, Height + dy * 2);

    public static LayoutRect Union(LayoutRect a, LayoutRect b)
    {
        var left = Math.Min(a.Left, b.Left);
        var top = Math.Min(a.Top, b.Top);
        var right = Math.Max(a.Right, b.Right);
        var bottom = Math.Max(a.Bottom, b.Bottom);
        return new LayoutRect(left, top, right - left, bottom - top);
    }
}

public sealed class TopicNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "New Topic";
    public BranchSide Side { get; set; } = BranchSide.Auto;
    public bool IsCollapsed { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string Hyperlink { get; set; } = string.Empty;
    public string Callout { get; set; } = string.Empty;
    public string ImagePath { get; set; } = string.Empty;
    public double ImageWidth { get; set; } = 160.0;
    public List<string> Attachments { get; set; } = new();
    public List<string> Icons { get; set; } = new();
    public List<string> Labels { get; set; } = new();
    public bool IsTask { get; set; }
    public bool IsCompleted { get; set; }
    public bool HasBoundary { get; set; }
    public string? BoundaryColor { get; set; }
    public TopicStyle Style { get; set; } = new();
    public List<TopicNode> Children { get; set; } = new();

    // Used only for floating topics detached from the main root
    public double FloatingX { get; set; }
    public double FloatingY { get; set; }

    // Transient layout properties (recomputed by LayoutEngine)
    [JsonIgnore] public double X { get; set; }
    [JsonIgnore] public double Y { get; set; }
    [JsonIgnore] public double Width { get; set; }
    [JsonIgnore] public double Height { get; set; }
    [JsonIgnore] public int Depth { get; set; }
    [JsonIgnore] public int BranchIndex { get; set; }
    [JsonIgnore] public BranchSide EffectiveSide { get; set; } = BranchSide.Right;
    [JsonIgnore] public bool IsFloating { get; set; }
    [JsonIgnore] public LayoutRect Bounds => new(X, Y, Width, Height);
    [JsonIgnore] public LayoutRect SubtreeBounds { get; set; }
    [JsonIgnore] public LayoutRect CollapseButtonBounds { get; set; }
    [JsonIgnore] public LayoutRect CheckboxBounds { get; set; }
    [JsonIgnore] public LayoutRect NoteBadgeBounds { get; set; }
    [JsonIgnore] public LayoutRect LinkBadgeBounds { get; set; }
    [JsonIgnore] public LayoutRect AttachmentBadgeBounds { get; set; }
    [JsonIgnore] public double RenderedImageWidth { get; set; }
    [JsonIgnore] public double RenderedImageHeight { get; set; }

    public TopicNode CloneWithNewIds()
    {
        return new TopicNode
        {
            Id = Guid.NewGuid().ToString("N"),
            Text = Text,
            Side = Side,
            IsCollapsed = IsCollapsed,
            Notes = Notes,
            Hyperlink = Hyperlink,
            Callout = Callout,
            ImagePath = ImagePath,
            ImageWidth = ImageWidth,
            Attachments = new List<string>(Attachments),
            Icons = new List<string>(Icons),
            Labels = new List<string>(Labels),
            IsTask = IsTask,
            IsCompleted = IsCompleted,
            HasBoundary = HasBoundary,
            BoundaryColor = BoundaryColor,
            Style = Style.Clone(),
            FloatingX = FloatingX,
            FloatingY = FloatingY,
            Children = Children.Select(c => c.CloneWithNewIds()).ToList()
        };
    }

    public int CountDescendants()
    {
        var count = 0;
        foreach (var child in Children)
        {
            count += 1 + child.CountDescendants();
        }
        return count;
    }
}
