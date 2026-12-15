using System.IO;
using System.Text;
using System.Text.Json;
using MindMapper.Models;

namespace MindMapper.Services;

public enum ColorHarmonyScheme
{
    Random = 0,
    Monochromatic = 1,
    Analogous = 2,
    Complementary = 3,
    SplitComplementary = 4,
    Triadic = 5,
    Tetradic = 6
}

public static class ThemeService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static List<MindMapTheme>? _customThemesCache;

    private static string CustomThemesPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MindMapper", "themes.json");

    static ThemeService()
    {
        MindMapTheme.CustomThemeResolver = name =>
            GetCustomThemes().FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public static void Initialize()
    {
        _ = GetCustomThemes();
    }

    public static IReadOnlyList<MindMapTheme> GetCustomThemes()
    {
        if (_customThemesCache != null) return _customThemesCache;
        try
        {
            if (File.Exists(CustomThemesPath))
            {
                var loaded = JsonSerializer.Deserialize<List<MindMapTheme>>(File.ReadAllText(CustomThemesPath, Encoding.UTF8));
                if (loaded != null)
                {
                    _customThemesCache = loaded.Select(t => new MindMapTheme
                    {
                        Name = t.Name,
                        CanvasBackground = t.CanvasBackground,
                        RootFillStart = t.RootFillStart,
                        RootFillEnd = t.RootFillEnd,
                        RootBorder = t.RootBorder,
                        RootText = t.RootText,
                        MainBranchFillStart = t.MainBranchFillStart,
                        MainBranchFillEnd = t.MainBranchFillEnd,
                        MainBranchBorder = t.MainBranchBorder,
                        MainBranchText = t.MainBranchText,
                        SubtopicText = t.SubtopicText,
                        SubtopicFill = t.SubtopicFill,
                        SubtopicBorder = t.SubtopicBorder,
                        LineColor = t.LineColor,
                        SelectionColor = t.SelectionColor,
                        BoundaryFill = t.BoundaryFill,
                        BoundaryBorder = t.BoundaryBorder,
                        BadgeBackground = t.BadgeBackground,
                        BadgeBorder = t.BadgeBorder,
                        BranchPalette = t.BranchPalette is { Length: > 0 } ? t.BranchPalette : MindMapTheme.All[0].BranchPalette,
                        IsCustom = true
                    }).ToList();
                    return _customThemesCache;
                }
            }
        }
        catch
        {
            // Fall through to empty list
        }

        _customThemesCache = new List<MindMapTheme>();
        return _customThemesCache;
    }

    public static IReadOnlyList<MindMapTheme> GetAllThemes() =>
        MindMapTheme.All.Concat(GetCustomThemes()).ToList();

    public static bool IsBuiltInThemeName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        MindMapTheme.All.Any(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string EnsureNonBuiltInName(string name)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? "Custom Theme" : name.Trim();
        if (!IsBuiltInThemeName(trimmed)) return trimmed;

        var candidate = $"{trimmed} (Copy)";
        var counter = 2;
        var existing = GetAllThemes().Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (existing.Contains(candidate))
        {
            candidate = $"{trimmed} (Copy {counter++})";
        }
        return candidate;
    }

    public static MindMapTheme SaveCustomTheme(MindMapTheme theme, string? customPath = null)
    {
        var list = GetCustomThemes().ToList();
        var safeName = EnsureNonBuiltInName(theme.Name);
        var tagged = new MindMapTheme
        {
            Name = safeName,
            CanvasBackground = theme.CanvasBackground,
            RootFillStart = theme.RootFillStart,
            RootFillEnd = theme.RootFillEnd,
            RootBorder = theme.RootBorder,
            RootText = theme.RootText,
            MainBranchFillStart = theme.MainBranchFillStart,
            MainBranchFillEnd = theme.MainBranchFillEnd,
            MainBranchBorder = theme.MainBranchBorder,
            MainBranchText = theme.MainBranchText,
            SubtopicText = theme.SubtopicText,
            SubtopicFill = theme.SubtopicFill,
            SubtopicBorder = theme.SubtopicBorder,
            LineColor = theme.LineColor,
            SelectionColor = theme.SelectionColor,
            BoundaryFill = theme.BoundaryFill,
            BoundaryBorder = theme.BoundaryBorder,
            BadgeBackground = theme.BadgeBackground,
            BadgeBorder = theme.BadgeBorder,
            BranchPalette = theme.BranchPalette,
            IsCustom = true
        };

        list.RemoveAll(t => string.Equals(t.Name, tagged.Name, StringComparison.OrdinalIgnoreCase));
        list.Add(tagged);
        _customThemesCache = list;

        var path = customPath ?? CustomThemesPath;
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(list, JsonOptions), Encoding.UTF8);
        return tagged;
    }

    public static bool DeleteCustomTheme(string name, string? customPath = null)
    {
        var list = GetCustomThemes().ToList();
        var removed = list.RemoveAll(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;
        if (!removed) return false;

        _customThemesCache = list;
        var path = customPath ?? CustomThemesPath;
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(list, JsonOptions), Encoding.UTF8);
        return true;
    }

    // ==================== PROCEDURAL COLOR-THEORY GENERATOR ====================

    public static MindMapTheme GenerateProceduralTheme(
        ColorHarmonyScheme scheme = ColorHarmonyScheme.Random,
        bool darkMode = false,
        double? baseHueOverride = null,
        int? seed = null)
    {
        var rng = seed.HasValue ? new Random(seed.Value) : Random.Shared;

        var actualScheme = scheme == ColorHarmonyScheme.Random
            ? (ColorHarmonyScheme)rng.Next(1, 7)
            : scheme;

        var h0 = baseHueOverride ?? (rng.NextDouble() * 360.0);
        var hues = BuildHarmonyHues(h0, actualScheme);

        // Apply 60-30-10 & Dark Mode best practices (softened saturation on dark surfaces)
        var primarySat = darkMode ? 0.56 + rng.NextDouble() * 0.14 : 0.52 + rng.NextDouble() * 0.22;
        var branchSat = darkMode ? 0.52 + rng.NextDouble() * 0.16 : 0.48 + rng.NextDouble() * 0.24;

        var canvasBg = darkMode
            ? HslToHex(h0, 0.22, 0.08)   // Tinted dark canvas (never pure #000000)
            : HslToHex(h0, 0.20, 0.96);  // Soft tinted neutral canvas (60% dominant)

        var rootStart = darkMode
            ? HslToHex(hues[0], primarySat, 0.52)
            : HslToHex(hues[0], primarySat, 0.34);
        var rootEnd = darkMode
            ? HslToHex(hues[0], primarySat, 0.40)
            : HslToHex(hues[0], primarySat, 0.25);
        var rootBorder = darkMode
            ? HslToHex(hues[0], primarySat, 0.66)
            : HslToHex(hues[0], primarySat, 0.20);

        var mainHue = hues[1];
        var mainStart = darkMode
            ? HslToHex(mainHue, branchSat, 0.44)
            : HslToHex(mainHue, branchSat, 0.46);
        var mainEnd = darkMode
            ? HslToHex(mainHue, branchSat, 0.34)
            : HslToHex(mainHue, branchSat, 0.37);
        var mainBorder = darkMode
            ? HslToHex(mainHue, branchSat, 0.58)
            : HslToHex(mainHue, branchSat, 0.30);

        var subtopicFill = darkMode
            ? HslToHex(h0, 0.22, 0.15)
            : HslToHex(h0, 0.28, 0.91);
        var subtopicBorder = darkMode
            ? HslToHex(h0, 0.24, 0.32)
            : HslToHex(hues[0], 0.32, 0.55);
        var subtopicText = darkMode ? "#E5E7EB" : HslToHex(h0, 0.30, 0.14);

        var lineColor = darkMode
            ? HslToHex(h0, 0.24, 0.56)
            : HslToHex(h0, 0.26, 0.34);
        var accentHue = hues[2];
        var selectionColor = darkMode
            ? HslToHex(accentHue, 0.78, 0.64)
            : HslToHex(accentHue, 0.78, 0.48);

        var boundaryBorder = HslToHex(mainHue, branchSat, darkMode ? 0.58 : 0.42);
        var boundaryFill = "#22" + boundaryBorder.TrimStart('#');

        var palette = new string[6];
        for (var i = 0; i < 6; i++)
        {
            var ph = hues[i % hues.Length];
            var lightStep = actualScheme == ColorHarmonyScheme.Monochromatic
                ? (darkMode ? 0.42 + (i % 4) * 0.08 : 0.30 + (i % 5) * 0.09)
                : (darkMode ? 0.54 : 0.45);
            palette[i] = HslToHex(ph, branchSat, lightStep);
        }

        var hueName = GetHueFamilyName(h0);
        var schemeShort = actualScheme switch
        {
            ColorHarmonyScheme.SplitComplementary => "Split",
            _ => actualScheme.ToString()
        };
        var modeSuffix = darkMode ? "Night" : "Light";

        return new MindMapTheme
        {
            Name = $"{hueName} {schemeShort} {modeSuffix}",
            CanvasBackground = canvasBg,
            RootFillStart = rootStart,
            RootFillEnd = rootEnd,
            RootBorder = rootBorder,
            RootText = "#FFFFFF",
            MainBranchFillStart = mainStart,
            MainBranchFillEnd = mainEnd,
            MainBranchBorder = mainBorder,
            MainBranchText = "#FFFFFF",
            SubtopicText = subtopicText,
            SubtopicFill = subtopicFill,
            SubtopicBorder = subtopicBorder,
            LineColor = lineColor,
            SelectionColor = selectionColor,
            BoundaryFill = boundaryFill,
            BoundaryBorder = boundaryBorder,
            BadgeBackground = darkMode ? HslToHex(h0, 0.22, 0.18) : "#FFFFFF",
            BadgeBorder = lineColor,
            BranchPalette = palette,
            IsCustom = true
        };
    }

    private static double[] BuildHarmonyHues(double h0, ColorHarmonyScheme scheme)
    {
        static double Wrap(double h) => ((h % 360.0) + 360.0) % 360.0;

        return scheme switch
        {
            ColorHarmonyScheme.Monochromatic => new[] { Wrap(h0), Wrap(h0), Wrap(h0 + 8), Wrap(h0 - 8), Wrap(h0 + 4), Wrap(h0 - 4) },
            ColorHarmonyScheme.Analogous => new[] { Wrap(h0), Wrap(h0 + 26), Wrap(h0 - 26), Wrap(h0 + 52), Wrap(h0 - 52), Wrap(h0 + 14) },
            ColorHarmonyScheme.Complementary => new[] { Wrap(h0), Wrap(h0 + 180), Wrap(h0 + 15), Wrap(h0 + 195), Wrap(h0 - 15), Wrap(h0 + 165) },
            ColorHarmonyScheme.SplitComplementary => new[] { Wrap(h0), Wrap(h0 + 150), Wrap(h0 + 210), Wrap(h0 + 20), Wrap(h0 + 165), Wrap(h0 + 195) },
            ColorHarmonyScheme.Triadic => new[] { Wrap(h0), Wrap(h0 + 120), Wrap(h0 + 240), Wrap(h0 + 15), Wrap(h0 + 135), Wrap(h0 + 255) },
            ColorHarmonyScheme.Tetradic => new[] { Wrap(h0), Wrap(h0 + 90), Wrap(h0 + 180), Wrap(h0 + 270), Wrap(h0 + 45), Wrap(h0 + 225) },
            _ => new[] { Wrap(h0), Wrap(h0 + 30), Wrap(h0 + 180), Wrap(h0 + 210), Wrap(h0 + 60), Wrap(h0 + 240) }
        };
    }

    public static string HslToHex(double h, double s, double l)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        l = Math.Clamp(l, 0.0, 1.0);

        var c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        var x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        var m = l - c / 2.0;

        double r, g, b;
        if (h < 60) (r, g, b) = (c, x, 0);
        else if (h < 120) (r, g, b) = (x, c, 0);
        else if (h < 180) (r, g, b) = (0, c, x);
        else if (h < 240) (r, g, b) = (0, x, c);
        else if (h < 300) (r, g, b) = (x, 0, c);
        else (r, g, b) = (c, 0, x);

        var rb = (byte)Math.Round((r + m) * 255);
        var gb = (byte)Math.Round((g + m) * 255);
        var bb = (byte)Math.Round((b + m) * 255);
        return $"#{rb:X2}{gb:X2}{bb:X2}";
    }

    private static string GetHueFamilyName(double h)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        return h switch
        {
            < 18 => "Crimson",
            < 42 => "Amber",
            < 68 => "Gold",
            < 105 => "Olive",
            < 155 => "Emerald",
            < 192 => "Teal",
            < 225 => "Cerulean",
            < 260 => "Cobalt",
            < 292 => "Violet",
            < 332 => "Magenta",
            _ => "Rose"
        };
    }
}
