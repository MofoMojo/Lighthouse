using System.Windows;
using Lighthouse.Core.Themes;
using Lighthouse.Core.Vault;

namespace Lighthouse.App.Themes;

public sealed class ThemeServiceHost : IThemeService
{
    private readonly VaultService _vault;
    private readonly ThemeStore _store;

    public event Action<AppTheme>? ThemeChanged;
    public AppTheme ActiveTheme { get; private set; }

    public ThemeServiceHost(VaultService vault, ThemeStore? store = null)
    {
        _vault = vault;
        _store = store ?? new ThemeStore();
        ActiveTheme = _store.Resolve(vault.Settings.Theme);
    }

    public IReadOnlyList<AppTheme> GetAllThemes() => _store.GetAllThemes();
    public IReadOnlyList<AppTheme> GetCustomThemes() => _store.GetCustomThemes();

    public void ApplyTheme(AppTheme theme, bool persist = true)
    {
        ActiveTheme = theme;
        if (Application.Current is App app)
            app.ApplyTheme(theme);

        if (persist)
            _vault.SetTheme(theme.Name);

        ThemeChanged?.Invoke(theme);
    }

    public void ApplyThemeByName(string name)
    {
        var resolved = _store.Resolve(name);
        ApplyTheme(resolved, persist: true);
    }

    public AppTheme SaveCustomTheme(AppTheme theme) => _store.SaveCustomTheme(theme);

    public bool DeleteCustomTheme(string name)
    {
        var deleted = _store.DeleteCustomTheme(name);
        if (deleted && ActiveTheme.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ApplyTheme(AppTheme.BuiltIn[0], persist: true);
        return deleted;
    }
}
