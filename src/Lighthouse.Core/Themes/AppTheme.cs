namespace Lighthouse.Core.Themes;

public enum ColorHarmony
{
    Random = 0,
    Monochromatic = 1,
    Analogous = 2,
    Complementary = 3,
    SplitComplementary = 4,
    Triadic = 5,
    Tetradic = 6
}

public sealed class AppTheme
{
    public string Name { get; set; } = "Clean Light";
    public bool IsDark { get; set; }
    public bool IsCustom { get; set; }
    public ColorHarmony? Harmony { get; set; }
    public double? BaseHue { get; set; }

    public string SurfaceHex { get; set; } = "#F8FAFC";
    public string SidebarHex { get; set; } = "#F1F5F9";
    public string CardHex { get; set; } = "#FFFFFF";
    public string SubtleHex { get; set; } = "#F1F5F9";
    public string InputHex { get; set; } = "#FFFFFF";
    public string BorderHex { get; set; } = "#E2E8F0";
    public string TextPrimaryHex { get; set; } = "#0F172A";
    public string TextMutedHex { get; set; } = "#64748B";
    public string AccentHex { get; set; } = "#4F46E5";
    public string AccentSecondaryHex { get; set; } = "#0D9488";
    public string SuccessHex { get; set; } = "#16A34A";
    public string WarningHex { get; set; } = "#D97706";
    public string DangerHex { get; set; } = "#DC2626";

    public static readonly IReadOnlyList<AppTheme> BuiltIn = new[]
    {
        new AppTheme
        {
            Name = "Clean Light",
            IsDark = false,
            SurfaceHex = "#F5F6F8",
            SidebarHex = "#ECEFF4",
            CardHex = "#FFFFFF",
            SubtleHex = "#F1F5F9",
            InputHex = "#FFFFFF",
            BorderHex = "#D8E0EA",
            TextPrimaryHex = "#1F2937",
            TextMutedHex = "#64748B",
            AccentHex = "#2D6CDF",
            AccentSecondaryHex = "#4A90E2"
        },
        new AppTheme
        {
            Name = "Dark Studio",
            IsDark = true,
            SurfaceHex = "#161A22",
            SidebarHex = "#11151C",
            CardHex = "#1E2430",
            SubtleHex = "#273040",
            InputHex = "#131720",
            BorderHex = "#333E52",
            TextPrimaryHex = "#F1F5F9",
            TextMutedHex = "#94A3B8",
            AccentHex = "#3B82F6",
            AccentSecondaryHex = "#3F8E75"
        },
        new AppTheme
        {
            Name = "Amber Beacon",
            IsDark = true,
            SurfaceHex = "#0F172A",
            SidebarHex = "#0B1120",
            CardHex = "#1E293B",
            SubtleHex = "#263348",
            InputHex = "#0F172A",
            BorderHex = "#334155",
            TextPrimaryHex = "#F8FAFC",
            TextMutedHex = "#94A3B8",
            AccentHex = "#6366F1",
            AccentSecondaryHex = "#F59E0B"
        },
        new AppTheme
        {
            Name = "Nordic Sage",
            IsDark = false,
            SurfaceHex = "#E6ECE9",
            SidebarHex = "#DCE4E0",
            CardHex = "#F5F8F6",
            SubtleHex = "#E3EBE7",
            InputHex = "#FFFFFF",
            BorderHex = "#C0CFC8",
            TextPrimaryHex = "#24302B",
            TextMutedHex = "#5A6D65",
            AccentHex = "#3D5A6C",
            AccentSecondaryHex = "#52796F"
        },
        new AppTheme
        {
            Name = "Ocean Breeze",
            IsDark = false,
            SurfaceHex = "#EFF7FA",
            SidebarHex = "#E1F0F6",
            CardHex = "#FFFFFF",
            SubtleHex = "#E8F4F8",
            InputHex = "#FFFFFF",
            BorderHex = "#C2DCE7",
            TextPrimaryHex = "#102A43",
            TextMutedHex = "#486581",
            AccentHex = "#0B4F6C",
            AccentSecondaryHex = "#1481BA"
        },
        new AppTheme
        {
            Name = "Warm Sand",
            IsDark = false,
            SurfaceHex = "#EFECE3",
            SidebarHex = "#E4E0D4",
            CardHex = "#F9F7F1",
            SubtleHex = "#E8E4D8",
            InputHex = "#FFFFFF",
            BorderHex = "#CBC5B5",
            TextPrimaryHex = "#24221E",
            TextMutedHex = "#635E54",
            AccentHex = "#4A6E7B",
            AccentSecondaryHex = "#627760"
        },
        new AppTheme
        {
            Name = "XMind Dawn",
            IsDark = false,
            SurfaceHex = "#FAFAFB",
            SidebarHex = "#F3F4F6",
            CardHex = "#FFFFFF",
            SubtleHex = "#F3F4F6",
            InputHex = "#FFFFFF",
            BorderHex = "#E5E7EB",
            TextPrimaryHex = "#111827",
            TextMutedHex = "#6B7280",
            AccentHex = "#E85A5A",
            AccentSecondaryHex = "#F79D65"
        },
        new AppTheme
        {
            Name = "Midnight Neon",
            IsDark = true,
            SurfaceHex = "#0D1021",
            SidebarHex = "#090B17",
            CardHex = "#161B33",
            SubtleHex = "#1E2547",
            InputHex = "#0D1021",
            BorderHex = "#2E3866",
            TextPrimaryHex = "#F1F5FF",
            TextMutedHex = "#8E9BC7",
            AccentHex = "#8B5CF6",
            AccentSecondaryHex = "#06B6D4"
        }
    };

    public AppTheme Clone(string? newName = null) => new()
    {
        Name = newName ?? Name,
        IsDark = IsDark,
        IsCustom = IsCustom,
        Harmony = Harmony,
        BaseHue = BaseHue,
        SurfaceHex = SurfaceHex,
        SidebarHex = SidebarHex,
        CardHex = CardHex,
        SubtleHex = SubtleHex,
        InputHex = InputHex,
        BorderHex = BorderHex,
        TextPrimaryHex = TextPrimaryHex,
        TextMutedHex = TextMutedHex,
        AccentHex = AccentHex,
        AccentSecondaryHex = AccentSecondaryHex,
        SuccessHex = SuccessHex,
        WarningHex = WarningHex,
        DangerHex = DangerHex
    };
}

public interface IThemeService
{
    event Action<AppTheme>? ThemeChanged;
    AppTheme ActiveTheme { get; }
    IReadOnlyList<AppTheme> GetAllThemes();
    IReadOnlyList<AppTheme> GetCustomThemes();
    void ApplyTheme(AppTheme theme, bool persist = true);
    void ApplyThemeByName(string name);
    AppTheme SaveCustomTheme(AppTheme theme);
    bool DeleteCustomTheme(string name);
}
