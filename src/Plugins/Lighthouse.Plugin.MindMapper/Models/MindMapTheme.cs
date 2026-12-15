namespace MindMapper.Models;

public sealed class MindMapTheme
{
    public string Name { get; init; } = "Mindomo Classic";
    public string CanvasBackground { get; init; } = "#B5B0A1";

    public string RootFillStart { get; init; } = "#5F8E9B";
    public string RootFillEnd { get; init; } = "#4A626D";
    public string RootBorder { get; init; } = "#3F545E";
    public string RootText { get; init; } = "#FFFFFF";

    public string MainBranchFillStart { get; init; } = "#82987E";
    public string MainBranchFillEnd { get; init; } = "#627760";
    public string MainBranchBorder { get; init; } = "#536752";
    public string MainBranchText { get; init; } = "#FFFFFF";

    public string SubtopicText { get; init; } = "#222222";
    public string SubtopicFill { get; init; } = "#ECE8DD";
    public string SubtopicBorder { get; init; } = "#6B675D";

    public string LineColor { get; init; } = "#1E1E1E";
    public string SelectionColor { get; init; } = "#1A8CFF";
    public string BoundaryFill { get; init; } = "#24FFFFFF";
    public string BoundaryBorder { get; init; } = "#5C6D63";
    public string BadgeBackground { get; init; } = "#F4F1E8";
    public string BadgeBorder { get; init; } = "#5A5750";
    public string[] BranchPalette { get; init; } =
    {
        "#F46B6B", "#F79D65", "#6CD4CC", "#7ED3B2", "#5EB0F6", "#9B7EDE"
    };

    public static readonly IReadOnlyList<MindMapTheme> All = new[]
    {
        new MindMapTheme
        {
            Name = "Mindomo Classic",
            CanvasBackground = "#B5B0A1",
            RootFillStart = "#5F8E9B",
            RootFillEnd = "#4A626D",
            RootBorder = "#3F545E",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#82987E",
            MainBranchFillEnd = "#627760",
            MainBranchBorder = "#536752",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#222222",
            SubtopicFill = "#E6E2D6",
            SubtopicBorder = "#6A665C",
            LineColor = "#1F1F1F",
            SelectionColor = "#1A8CFF",
            BoundaryFill = "#28FFFFFF",
            BoundaryBorder = "#4F6358",
            BadgeBackground = "#F5F2EA",
            BadgeBorder = "#5A5750"
        },
        new MindMapTheme
        {
            Name = "Clean Light",
            CanvasBackground = "#F5F6F8",
            RootFillStart = "#2D6CDF",
            RootFillEnd = "#1E4EB8",
            RootBorder = "#1B449E",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#4A90E2",
            MainBranchFillEnd = "#357ABD",
            MainBranchBorder = "#2B66A3",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#1F2937",
            SubtopicFill = "#FFFFFF",
            SubtopicBorder = "#CBD5E1",
            LineColor = "#475569",
            SelectionColor = "#2563EB",
            BoundaryFill = "#183B82F6",
            BoundaryBorder = "#3B82F6",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#94A3B8"
        },
        new MindMapTheme
        {
            Name = "Dark Studio",
            CanvasBackground = "#1E222A",
            RootFillStart = "#3B82F6",
            RootFillEnd = "#2563EB",
            RootBorder = "#60A5FA",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#3F6E5C",
            MainBranchFillEnd = "#2E5245",
            MainBranchBorder = "#58947D",
            MainBranchText = "#F3F4F6",
            SubtopicText = "#E5E7EB",
            SubtopicFill = "#2A303C",
            SubtopicBorder = "#4B5563",
            LineColor = "#9CA3AF",
            SelectionColor = "#38BDF8",
            BoundaryFill = "#2038BDF8",
            BoundaryBorder = "#38BDF8",
            BadgeBackground = "#2D3340",
            BadgeBorder = "#6B7280"
        },
        new MindMapTheme
        {
            Name = "Nordic Sage",
            CanvasBackground = "#DCE2DF",
            RootFillStart = "#3D5A6C",
            RootFillEnd = "#2C4251",
            RootBorder = "#223440",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#6C8E7F",
            MainBranchFillEnd = "#527063",
            MainBranchBorder = "#455E53",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#24302B",
            SubtopicFill = "#EFF3F1",
            SubtopicBorder = "#7A8C84",
            LineColor = "#33413B",
            SelectionColor = "#0284C7",
            BoundaryFill = "#224B6B5E",
            BoundaryBorder = "#4B6B5E",
            BadgeBackground = "#F5F8F6",
            BadgeBorder = "#6A7D75",
            BranchPalette = new[] { "#52796F", "#3D5A6C", "#84A98C", "#B07D62", "#6D597A", "#457B9D" }
        },
        new MindMapTheme
        {
            Name = "XMind Dawn",
            CanvasBackground = "#FFFFFF",
            RootFillStart = "#1F2937",
            RootFillEnd = "#111827",
            RootBorder = "#111827",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#F46B6B",
            MainBranchFillEnd = "#E85A5A",
            MainBranchBorder = "#D94A4A",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#1F2937",
            SubtopicFill = "#F9FAFB",
            SubtopicBorder = "#D1D5DB",
            LineColor = "#9CA3AF",
            SelectionColor = "#2563EB",
            BoundaryFill = "#1AF46B6B",
            BoundaryBorder = "#F46B6B",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#9CA3AF",
            BranchPalette = new[] { "#F46B6B", "#F79D65", "#7ED3B2", "#6CD4CC", "#5EB0F6", "#9B7EDE" }
        },
        new MindMapTheme
        {
            Name = "Ocean Breeze",
            CanvasBackground = "#F0F7FA",
            RootFillStart = "#0B4F6C",
            RootFillEnd = "#083A50",
            RootBorder = "#062C3D",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#1481BA",
            MainBranchFillEnd = "#0F6999",
            MainBranchBorder = "#0B537A",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#102A43",
            SubtopicFill = "#FFFFFF",
            SubtopicBorder = "#9FB3C8",
            LineColor = "#486581",
            SelectionColor = "#0284C7",
            BoundaryFill = "#1C1481BA",
            BoundaryBorder = "#1481BA",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#627D98",
            BranchPalette = new[] { "#1481BA", "#00A896", "#38B000", "#F4A261", "#E76F51", "#7209B7" }
        },
        new MindMapTheme
        {
            Name = "Midnight Neon",
            CanvasBackground = "#12151C",
            RootFillStart = "#6366F1",
            RootFillEnd = "#4F46E5",
            RootBorder = "#818CF8",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#0EA5E9",
            MainBranchFillEnd = "#0284C7",
            MainBranchBorder = "#38BDF8",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#E2E8F0",
            SubtopicFill = "#1E293B",
            SubtopicBorder = "#475569",
            LineColor = "#64748B",
            SelectionColor = "#38BDF8",
            BoundaryFill = "#246366F1",
            BoundaryBorder = "#818CF8",
            BadgeBackground = "#1E293B",
            BadgeBorder = "#64748B",
            BranchPalette = new[] { "#F43F5E", "#FB923C", "#10B981", "#06B6D4", "#8B5CF6", "#EC4899" }
        },
        new MindMapTheme
        {
            Name = "Professional Blue",
            CanvasBackground = "#F2FAFD",
            RootFillStart = "#03045E",
            RootFillEnd = "#023E8A",
            RootBorder = "#03045E",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#0077B6",
            MainBranchFillEnd = "#005F92",
            MainBranchBorder = "#023E8A",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#03045E",
            SubtopicFill = "#CAF0F8",
            SubtopicBorder = "#0077B6",
            LineColor = "#0077B6",
            SelectionColor = "#00B4D8",
            BoundaryFill = "#2000B4D8",
            BoundaryBorder = "#0077B6",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#0077B6",
            BranchPalette = new[] { "#023E8A", "#0077B6", "#0096C7", "#00B4D8", "#48CAE4", "#03045E" }
        },
        new MindMapTheme
        {
            Name = "Nature Green",
            CanvasBackground = "#F2FAF5",
            RootFillStart = "#1B4332",
            RootFillEnd = "#2D6A4F",
            RootBorder = "#1B4332",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#40916C",
            MainBranchFillEnd = "#2D6A4F",
            MainBranchBorder = "#1B4332",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#1B4332",
            SubtopicFill = "#D8F3DC",
            SubtopicBorder = "#40916C",
            LineColor = "#2D6A4F",
            SelectionColor = "#16A34A",
            BoundaryFill = "#2452B788",
            BoundaryBorder = "#2D6A4F",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#40916C",
            BranchPalette = new[] { "#1B4332", "#2D6A4F", "#40916C", "#52B788", "#74C69D", "#386641" }
        },
        new MindMapTheme
        {
            Name = "Vibrant Purple",
            CanvasBackground = "#F8F4FD",
            RootFillStart = "#3C096C",
            RootFillEnd = "#240046",
            RootBorder = "#240046",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#7B2CBF",
            MainBranchFillEnd = "#5A189A",
            MainBranchBorder = "#3C096C",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#240046",
            SubtopicFill = "#EFE5FA",
            SubtopicBorder = "#7B2CBF",
            LineColor = "#5A189A",
            SelectionColor = "#9D4EDD",
            BoundaryFill = "#229D4EDD",
            BoundaryBorder = "#7B2CBF",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#7B2CBF",
            BranchPalette = new[] { "#5A189A", "#7B2CBF", "#9D4EDD", "#C77DFF", "#6D28D9", "#9333EA" }
        },
        new MindMapTheme
        {
            Name = "Sunset Warm",
            CanvasBackground = "#FDF8F2",
            RootFillStart = "#9D0208",
            RootFillEnd = "#6A040F",
            RootBorder = "#6A040F",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#E85D04",
            MainBranchFillEnd = "#DC2F02",
            MainBranchBorder = "#9D0208",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#370617",
            SubtopicFill = "#FFF1E0",
            SubtopicBorder = "#E85D04",
            LineColor = "#9D0208",
            SelectionColor = "#F48C06",
            BoundaryFill = "#22F48C06",
            BoundaryBorder = "#DC2F02",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#DC2F02",
            BranchPalette = new[] { "#D00000", "#DC2F02", "#E85D04", "#F48C06", "#FAA307", "#9D0208" }
        },
        new MindMapTheme
        {
            Name = "Cobalt & Amber",
            CanvasBackground = "#F8FAFC",
            RootFillStart = "#1E40AF",
            RootFillEnd = "#1E3A8A",
            RootBorder = "#1E3A8A",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#D97706",
            MainBranchFillEnd = "#B45309",
            MainBranchBorder = "#92400E",
            MainBranchText = "#FFFFFF",
            SubtopicText = "#0F172A",
            SubtopicFill = "#EFF6FF",
            SubtopicBorder = "#3B82F6",
            LineColor = "#334155",
            SelectionColor = "#2563EB",
            BoundaryFill = "#20D97706",
            BoundaryBorder = "#D97706",
            BadgeBackground = "#FFFFFF",
            BadgeBorder = "#475569",
            BranchPalette = new[] { "#2563EB", "#D97706", "#0284C7", "#EA580C", "#1D4ED8", "#F59E0B" }
        },
        new MindMapTheme
        {
            Name = "Obsidian Indigo",
            CanvasBackground = "#0D0D14",
            RootFillStart = "#667EEA",
            RootFillEnd = "#4C51BF",
            RootBorder = "#818CF8",
            RootText = "#FFFFFF",
            MainBranchFillStart = "#2D2D44",
            MainBranchFillEnd = "#1A1A2E",
            MainBranchBorder = "#667EEA",
            MainBranchText = "#F8FAFC",
            SubtopicText = "#E2E8F0",
            SubtopicFill = "#1A1A2E",
            SubtopicBorder = "#3D3D5C",
            LineColor = "#7C83A8",
            SelectionColor = "#A78BFA",
            BoundaryFill = "#22667EEA",
            BoundaryBorder = "#667EEA",
            BadgeBackground = "#1A1A2E",
            BadgeBorder = "#52527A",
            BranchPalette = new[] { "#667EEA", "#A78BFA", "#60A5FA", "#34D399", "#F472B6", "#FBBF24" }
        }
    };

    public bool IsCustom { get; init; }

    public static Func<string?, MindMapTheme?>? CustomThemeResolver { get; set; }

    public static MindMapTheme GetByName(string? name)
    {
        var builtIn = All.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (builtIn != null) return builtIn;
        var custom = CustomThemeResolver?.Invoke(name);
        return custom ?? All[0];
    }
}
