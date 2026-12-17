using Lighthouse.Core.Models;
using Lighthouse.Core.Vault;

namespace Lighthouse.Core.Plugins;

public enum NavSection
{
    Gtd,
    Para,
    Tools
}

public sealed class PluginViewDescriptor
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Icon { get; init; }
    public NavSection Section { get; init; } = NavSection.Tools;
    public int Order { get; init; } = 100;
    public Func<VaultSnapshot, string?>? BadgeProvider { get; init; }
    public required Func<object?, object> CreateView { get; init; }
}

public sealed class PluginFileHandler
{
    public required string[] Extensions { get; init; }
    public required string DisplayName { get; init; }
    public required Action<string> OpenFile { get; init; }
}

public sealed class PluginCommand
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string Category { get; init; } = "General";
    public string? ShortcutHint { get; init; }
    public required Action Execute { get; init; }
}

/// <summary>
/// Cross-plugin contextual action contributed to a target type (e.g. "project", "area", "task", "resource").
/// Allows plugins like MindMapper to add buttons to PARA items without coupling plugins directly.
/// </summary>
public sealed class PluginItemAction
{
    public required string Id { get; init; }
    public required string TargetKind { get; init; } // "project", "area", "resource", "task"
    public required string Label { get; init; }
    public string Icon { get; init; } = "⚡";
    public Func<object, bool>? CanExecute { get; init; }
    public required Action<object> Execute { get; init; }
}

public sealed class PluginSearchResult
{
    public required string Title { get; init; }
    public required string Category { get; init; }
    public string Icon { get; init; } = "🔍";
    public string Subtitle { get; init; } = string.Empty;
    public string? Snippet { get; init; }
    public int Score { get; init; } = 50;
    public required Action Navigate { get; init; }

    public static string? BuildSnippet(string? text, string query, int radius = 48)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(query)) return null;
        var idx = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var flat = text.Replace("\r", " ").Replace("\n", " ");
        var start = Math.Max(0, idx - radius);
        var len = Math.Min(flat.Length - start, query.Length + radius * 2);
        var slice = flat.Substring(start, len).Trim();
        return (start > 0 ? "…" : "") + slice + (start + len < flat.Length ? "…" : "");
    }
}

public sealed class PluginSearchProvider
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required Func<string, VaultSnapshot, IEnumerable<PluginSearchResult>> Search { get; init; }
}

public interface IVaultEventBus
{
    event Action<VaultSnapshot>? VaultChanged;
    event Action<VaultEntry>? ActiveVaultSwitched;
    event Action<GtdTask>? TaskToggled;
    event Action<string>? ToastRequested;
    event Action<string, object?>? NavigateRequested;
    event Action<string>? OpenFileRequested;

    void PublishVaultChanged(VaultSnapshot snapshot);
    void PublishActiveVaultSwitched(VaultEntry vault);
    void PublishTaskToggled(GtdTask task);
    void PublishToast(string message);
    void PublishNavigate(string viewId, object? parameter = null);
    void PublishOpenFile(string filePath);
}

public sealed class VaultEventBus : IVaultEventBus
{
    public event Action<VaultSnapshot>? VaultChanged;
    public event Action<VaultEntry>? ActiveVaultSwitched;
    public event Action<GtdTask>? TaskToggled;
    public event Action<string>? ToastRequested;
    public event Action<string, object?>? NavigateRequested;
    public event Action<string>? OpenFileRequested;

    public void PublishVaultChanged(VaultSnapshot snapshot) => VaultChanged?.Invoke(snapshot);
    public void PublishActiveVaultSwitched(VaultEntry vault) => ActiveVaultSwitched?.Invoke(vault);
    public void PublishTaskToggled(GtdTask task) => TaskToggled?.Invoke(task);
    public void PublishToast(string message) => ToastRequested?.Invoke(message);
    public void PublishNavigate(string viewId, object? parameter = null) => NavigateRequested?.Invoke(viewId, parameter);
    public void PublishOpenFile(string filePath) => OpenFileRequested?.Invoke(filePath);
}

public interface IPluginHost
{
    VaultService Vault { get; }
    IVaultEventBus Events { get; }
    IReadOnlyList<ILighthousePlugin> LoadedPlugins { get; }
    bool IsPluginEnabled(string pluginId);

    void RegisterView(PluginViewDescriptor view);
    void RegisterFileHandler(PluginFileHandler handler);
    void RegisterCommand(PluginCommand command);
    void RegisterItemAction(PluginItemAction action);
    IReadOnlyList<PluginItemAction> GetItemActions(string targetKind);
    void RegisterSearchProvider(PluginSearchProvider provider);
    IReadOnlyList<PluginSearchResult> SearchAll(string query);

    void RegisterService<TService>(TService instance) where TService : class;
    TService? GetService<TService>() where TService : class;

    void NavigateTo(string viewId, object? parameter = null);
    void OpenFile(string filePath);
    void OpenLink(string target, string? baseFolder = null);
    void ShowToast(string message);
    void OpenInVsCode(string path);
}

public interface ILighthousePlugin
{
    string Id { get; }
    string Name { get; }
    string Version { get; }
    string Description { get; }
    void Initialize(IPluginHost host);
}
