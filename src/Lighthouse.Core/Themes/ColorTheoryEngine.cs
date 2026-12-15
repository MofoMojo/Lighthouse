using System.Text;
using System.Text.Json;

namespace Lighthouse.Core.Themes;

/// <summary>
/// Procedural 60-30-10 color-theory theme generator (inspired by MindMapper's ThemeService).
/// Produces cohesive Light and Dark UI themes from a base hue and harmony scheme.
/// </summary>
public static class ColorTheoryEngine
{
    public static AppTheme Generate(
        ColorHarmony scheme = ColorHarmony.Random,
        bool darkMode = false,
        double? baseHueOverride = null,
        int? seed = null)
    {
        var rng = seed.HasValue ? new Random(seed.Value) : Random.Shared;
        var actualScheme = scheme == ColorHarmony.Random
            ? (ColorHarmony)rng.Next(1, 7)
            : scheme;

        var h0 = ((baseHueOverride ?? (rng.NextDouble() * 360.0)) % 360.0 + 360.0) % 360.0;
        var hues = BuildHarmonyHues(h0, actualScheme);

        var accentSat = darkMode ? 0.56 + rng.NextDouble() * 0.16 : 0.54 + rng.NextDouble() * 0.18;
        var secondarySat = darkMode ? 0.48 + rng.NextDouble() * 0.16 : 0.46 + rng.NextDouble() * 0.18;

        // 60% Dominant neutral surfaces (subtly tinted with base hue; never pure #000000)
        var surface = darkMode ? HslToHex(h0, 0.22, 0.10) : HslToHex(h0, 0.22, 0.96);
        var sidebar = darkMode ? HslToHex(h0, 0.24, 0.07) : HslToHex(h0, 0.24, 0.92);
        var card    = darkMode ? HslToHex(h0, 0.20, 0.15) : "#FFFFFF";
        var subtle  = darkMode ? HslToHex(h0, 0.20, 0.20) : HslToHex(h0, 0.20, 0.93);
        var input   = darkMode ? HslToHex(h0, 0.22, 0.09) : "#FFFFFF";
        var border  = darkMode ? HslToHex(h0, 0.20, 0.26) : HslToHex(h0, 0.20, 0.84);

        // Text with high legibility contrast
        var textPrimary = darkMode ? HslToHex(h0, 0.16, 0.95) : HslToHex(h0, 0.30, 0.13);
        var textMuted   = darkMode ? HslToHex(h0, 0.14, 0.64) : HslToHex(h0, 0.18, 0.44);

        // 30% / 10% Accent & Secondary from harmony hues
        var accent = darkMode
            ? HslToHex(hues[0], accentSat, 0.58)
            : HslToHex(hues[0], accentSat, 0.44);
        var secondary = darkMode
            ? HslToHex(hues[1], secondarySat, 0.54)
            : HslToHex(hues[1], secondarySat, 0.42);

        var hueName = GetHueFamilyName(h0);
        var schemeShort = actualScheme == ColorHarmony.SplitComplementary ? "Split" : actualScheme.ToString();
        var modeSuffix = darkMode ? "Night" : "Light";

        return new AppTheme
        {
            Name = $"{hueName} {schemeShort} {modeSuffix}",
            IsDark = darkMode,
            IsCustom = true,
            Harmony = actualScheme,
            BaseHue = Math.Round(h0, 1),
            SurfaceHex = surface,
            SidebarHex = sidebar,
            CardHex = card,
            SubtleHex = subtle,
            InputHex = input,
            BorderHex = border,
            TextPrimaryHex = textPrimary,
            TextMutedHex = textMuted,
            AccentHex = accent,
            AccentSecondaryHex = secondary
        };
    }

    public static double[] BuildHarmonyHues(double h0, ColorHarmony scheme)
    {
        static double Wrap(double h) => ((h % 360.0) + 360.0) % 360.0;
        return scheme switch
        {
            ColorHarmony.Monochromatic => new[] { Wrap(h0), Wrap(h0 + 12), Wrap(h0 - 12) },
            ColorHarmony.Analogous => new[] { Wrap(h0), Wrap(h0 + 30), Wrap(h0 - 30) },
            ColorHarmony.Complementary => new[] { Wrap(h0), Wrap(h0 + 180), Wrap(h0 + 15) },
            ColorHarmony.SplitComplementary => new[] { Wrap(h0), Wrap(h0 + 150), Wrap(h0 + 210) },
            ColorHarmony.Triadic => new[] { Wrap(h0), Wrap(h0 + 120), Wrap(h0 + 240) },
            ColorHarmony.Tetradic => new[] { Wrap(h0), Wrap(h0 + 90), Wrap(h0 + 180) },
            _ => new[] { Wrap(h0), Wrap(h0 + 30), Wrap(h0 + 180) }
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

    public static string GetHueFamilyName(double h)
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
            < 258 => "Cobalt",
            < 292 => "Violet",
            < 330 => "Magenta",
            _ => "Rose"
        };
    }
}

public sealed class ThemeStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _themesPath;
    private List<AppTheme>? _customCache;

    public ThemeStore(string? themesPathOverride = null)
    {
        _themesPath = themesPathOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Lighthouse",
            "themes.json");
    }

    public IReadOnlyList<AppTheme> GetCustomThemes()
    {
        if (_customCache != null) return _customCache;
        try
        {
            if (File.Exists(_themesPath))
            {
                var loaded = JsonSerializer.Deserialize<List<AppTheme>>(File.ReadAllText(_themesPath, Encoding.UTF8), JsonOptions);
                if (loaded != null)
                {
                    foreach (var t in loaded) t.IsCustom = true;
                    _customCache = loaded;
                    return _customCache;
                }
            }
        }
        catch { }

        _customCache = new List<AppTheme>();
        return _customCache;
    }

    public IReadOnlyList<AppTheme> GetAllThemes() =>
        AppTheme.BuiltIn.Concat(GetCustomThemes()).ToList();

    public AppTheme Resolve(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return AppTheme.BuiltIn[0];
        if (name.Equals("Light", StringComparison.OrdinalIgnoreCase)) return AppTheme.BuiltIn[0];
        if (name.Equals("Dark", StringComparison.OrdinalIgnoreCase)) return AppTheme.BuiltIn[1];

        return GetAllThemes().FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
               ?? AppTheme.BuiltIn[0];
    }

    public AppTheme SaveCustomTheme(AppTheme theme)
    {
        var list = GetCustomThemes().ToList();
        var name = string.IsNullOrWhiteSpace(theme.Name) ? "Custom Theme" : theme.Name.Trim();
        if (AppTheme.BuiltIn.Any(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            name += " (Custom)";

        var copy = theme.Clone(name);
        copy.IsCustom = true;

        list.RemoveAll(t => t.Name.Equals(copy.Name, StringComparison.OrdinalIgnoreCase));
        list.Add(copy);
        _customCache = list;

        var dir = Path.GetDirectoryName(_themesPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_themesPath, JsonSerializer.Serialize(list, JsonOptions), Encoding.UTF8);
        return copy;
    }

    public bool DeleteCustomTheme(string name)
    {
        var list = GetCustomThemes().ToList();
        var removed = list.RemoveAll(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 0;
        if (!removed) return false;
        _customCache = list;
        var dir = Path.GetDirectoryName(_themesPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_themesPath, JsonSerializer.Serialize(list, JsonOptions), Encoding.UTF8);
        return true;
    }
}
