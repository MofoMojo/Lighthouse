namespace MindMapper.Models;

public enum BoundaryShape
{
    RoundedRect = 0,
    Rectangle = 1,
    Wave = 2,
    Cloud = 3,
    Zigzag = 4
}

public enum SummaryBracketShape
{
    Brace = 0,
    Curve = 1,
    Elbow = 2,
    Angle = 3,
    Straight = 4
}

public sealed class TopicBoundary
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public List<string> NodeIds { get; set; } = new();
    public string Label { get; set; } = string.Empty;
    public BoundaryShape Shape { get; set; } = BoundaryShape.RoundedRect;
    public string FillColor { get; set; } = "#28FFFFFF";
    public string BorderColor { get; set; } = "#4F6358";
    public LinePattern LineStyle { get; set; } = LinePattern.Dashed;
    public double Thickness { get; set; } = 1.6;
}

public sealed class TopicSummary
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public List<string> NodeIds { get; set; } = new();
    public string Text { get; set; } = "Summary";
    public SummaryBracketShape BracketShape { get; set; } = SummaryBracketShape.Brace;
    public string Color { get; set; } = "#3F545E";
    public double Thickness { get; set; } = 1.6;
}
