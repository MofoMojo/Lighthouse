namespace MindMapper.Models;

public enum LineEnding
{
    None = 0,
    FilledArrow = 1,
    OpenArrow = 2,
    Circle = 3,
    Diamond = 4
}

public enum LinePattern
{
    Solid = 0,
    Dashed = 1,
    Dotted = 2
}

public enum RelationshipShape
{
    Curved = 0,
    Straight = 1,
    Elbow = 2
}

public enum AnchorSide
{
    Auto = 0,
    Top = 1,
    Right = 2,
    Bottom = 3,
    Left = 4
}

public enum RelationshipLabelShape
{
    Pill = 0,
    Rectangle = 1,
    Square = 2,
    Circle = 3
}

public sealed class TopicRelationship
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SourceId { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool TransparentLabelPill { get; set; }
    public RelationshipLabelShape LabelShape { get; set; } = RelationshipLabelShape.Pill;
    public double LabelBorderThickness { get; set; } = 1.5;
    public string Color { get; set; } = "#C94A38";
    public double Thickness { get; set; } = 1.8;
    public LinePattern LineStyle { get; set; } = LinePattern.Dashed;
    public RelationshipShape Shape { get; set; } = RelationshipShape.Curved;
    public LineEnding StartEnding { get; set; } = LineEnding.None;
    public LineEnding EndEnding { get; set; } = LineEnding.FilledArrow;
    public AnchorSide SourceAnchor { get; set; } = AnchorSide.Auto;
    public AnchorSide TargetAnchor { get; set; } = AnchorSide.Auto;

    // Optional manual Bezier control point offset from chord midpoint (world coordinates)
    public double? ControlOffsetX { get; set; }
    public double? ControlOffsetY { get; set; }
}

public sealed class RelationshipStyleDefaults
{
    public string Color { get; set; } = "#C94A38";
    public double Thickness { get; set; } = 1.8;
    public LinePattern LineStyle { get; set; } = LinePattern.Dashed;
    public RelationshipShape Shape { get; set; } = RelationshipShape.Curved;
    public LineEnding StartEnding { get; set; } = LineEnding.None;
    public LineEnding EndEnding { get; set; } = LineEnding.FilledArrow;
    public bool TransparentLabelPill { get; set; }
    public RelationshipLabelShape LabelShape { get; set; } = RelationshipLabelShape.Pill;
    public double LabelBorderThickness { get; set; } = 1.5;

    public static RelationshipStyleDefaults From(TopicRelationship rel) => new()
    {
        Color = rel.Color,
        Thickness = rel.Thickness,
        LineStyle = rel.LineStyle,
        Shape = rel.Shape,
        StartEnding = rel.StartEnding,
        EndEnding = rel.EndEnding,
        TransparentLabelPill = rel.TransparentLabelPill,
        LabelShape = rel.LabelShape,
        LabelBorderThickness = rel.LabelBorderThickness
    };

    public TopicRelationship CreateRelationship(string sourceId, string targetId) => new()
    {
        SourceId = sourceId,
        TargetId = targetId,
        Color = Color,
        Thickness = Thickness,
        LineStyle = LineStyle,
        Shape = Shape,
        StartEnding = StartEnding,
        EndEnding = EndEnding,
        TransparentLabelPill = TransparentLabelPill,
        LabelShape = LabelShape,
        LabelBorderThickness = LabelBorderThickness
    };
}
