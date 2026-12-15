namespace MindMapper.Models;

public enum LayoutMode
{
    MindomoBalanced = 0,
    RightTree = 1,
    OrgChart = 2,
    Custom = 3,
    LeftTree = 4
}

public enum BackgroundPattern
{
    None = 0,
    Dots = 1,
    Grid = 2,
    GraphPaper = 3,
    Ruled = 4,
    Diagonal = 5,
    Crosses = 6,
    Isometric = 7,
    Waves = 8
}

public sealed class MindMapDocument
{
    public int FormatVersion { get; set; } = 1;
    public string Title { get; set; } = "Untitled Mind Map";
    public string ThemeName { get; set; } = "Mindomo Classic";
    public LayoutMode Layout { get; set; } = LayoutMode.MindomoBalanced;
    public string? CustomBackgroundColor { get; set; }
    public BackgroundPattern BackgroundPattern { get; set; } = BackgroundPattern.None;
    public string? BackgroundImagePath { get; set; }
    public bool ColoredBranches { get; set; }
    public bool CompactMode { get; set; }
    public string GlobalFontFamily { get; set; } = "Segoe UI";
    public double BranchLineWidth { get; set; } = 1.8;
    public RelationshipStyleDefaults? DefaultRelationshipStyle { get; set; }
    public TopicNode Root { get; set; } = new() { Text = "Central Topic" };
    public List<TopicNode> FloatingTopics { get; set; } = new();
    public List<TopicRelationship> Relationships { get; set; } = new();
    public List<TopicBoundary> Boundaries { get; set; } = new();
    public List<TopicSummary> Summaries { get; set; } = new();
}
