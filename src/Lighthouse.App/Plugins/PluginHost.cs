using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Lighthouse.Core.Markdown;
using Lighthouse.Core.Plugins;
using Lighthouse.Core.Vault;

namespace Lighthouse.App.Plugins;

public sealed class PluginHost : IPluginHost
{
    private readonly List<ILighthousePlugin> _plugins = new();
    private readonly List<(string? PluginId, PluginViewDescriptor Item)> _views = new();
    private readonly List<(string? PluginId, PluginFileHandler Item)> _fileHandlers = new();
    private readonly List<(string? PluginId, PluginCommand Item)> _commands = new();
    private readonly List<(string? PluginId, PluginItemAction Item)> _itemActions = new();
    private readonly List<(string? PluginId, PluginSearchProvider Item)> _searchProviders = new();
    private readonly Dictionary<Type, object> _services = new();
    private string? _initializingPluginId;

    public event Action? PluginsChanged;

    public VaultService Vault { get; }
    public IVaultEventBus Events { get; }
    public IReadOnlyList<ILighthousePlugin> LoadedPlugins => _plugins;

    public IReadOnlyList<PluginViewDescriptor> Views =>
        _views.Where(x => IsOwnerEnabled(x.PluginId)).Select(x => x.Item).ToList();

    public IReadOnlyList<PluginFileHandler> FileHandlers =>
        _fileHandlers.Where(x => IsOwnerEnabled(x.PluginId)).Select(x => x.Item).ToList();

    public IReadOnlyList<PluginCommand> Commands =>
        _commands.Where(x => IsOwnerEnabled(x.PluginId)).Select(x => x.Item).ToList();

    public IReadOnlyList<PluginItemAction> ItemActions =>
        _itemActions.Where(x => IsOwnerEnabled(x.PluginId)).Select(x => x.Item).ToList();

    public IReadOnlyList<PluginSearchProvider> SearchProviders =>
        _searchProviders.Where(x => IsOwnerEnabled(x.PluginId)).Select(x => x.Item).ToList();

    public string ExternalPluginsDirectory => Path.Combine(AppContext.BaseDirectory, "plugins");

    public PluginHost(VaultService vault, IVaultEventBus events)
    {
        Vault = vault;
        Events = events;
    }

    public bool IsPluginEnabled(string pluginId) => Vault.IsPluginEnabled(pluginId);

    public void SetPluginEnabled(string pluginId, bool enabled)
    {
        Vault.SetPluginEnabled(pluginId, enabled);
        PluginsChanged?.Invoke();
        var name = _plugins.FirstOrDefault(p => p.Id.Equals(pluginId, StringComparison.OrdinalIgnoreCase))?.Name ?? pluginId;
        ShowToast($"{name} {(enabled ? "enabled" : "disabled")}");
    }

    private bool IsOwnerEnabled(string? pluginId) =>
        string.IsNullOrEmpty(pluginId) || Vault.IsPluginEnabled(pluginId);

    public void LoadPlugin(ILighthousePlugin plugin)
    {
        if (_plugins.Any(p => p.Id.Equals(plugin.Id, StringComparison.OrdinalIgnoreCase)))
            return;
        _initializingPluginId = plugin.Id;
        try
        {
            plugin.Initialize(this);
        }
        finally
        {
            _initializingPluginId = null;
        }
        _plugins.Add(plugin);
    }

    public void LoadExternalPlugins()
    {
        Directory.CreateDirectory(ExternalPluginsDirectory);
        foreach (var dll in Directory.GetFiles(ExternalPluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var ctx = new AssemblyLoadContext(Path.GetFileNameWithoutExtension(dll), isCollectible: false);
                var asm = ctx.LoadFromAssemblyPath(dll);
                var pluginTypes = asm.GetTypes()
                    .Where(t => typeof(ILighthousePlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);
                foreach (var type in pluginTypes)
                {
                    if (Activator.CreateInstance(type) is ILighthousePlugin plugin)
                        LoadPlugin(plugin);
                }
            }
            catch
            {
                // Skip invalid or incompatible external DLLs without crashing the shell
            }
        }
    }

    public void RegisterView(PluginViewDescriptor view) => _views.Add((_initializingPluginId, view));
    public void RegisterFileHandler(PluginFileHandler handler) => _fileHandlers.Add((_initializingPluginId, handler));
    public void RegisterCommand(PluginCommand command) => _commands.Add((_initializingPluginId, command));
    public void RegisterItemAction(PluginItemAction action) => _itemActions.Add((_initializingPluginId, action));

    public IReadOnlyList<PluginItemAction> GetItemActions(string targetKind) =>
        ItemActions.Where(a => a.TargetKind.Equals(targetKind, StringComparison.OrdinalIgnoreCase)).ToList();

    public void RegisterSearchProvider(PluginSearchProvider provider) =>
        _searchProviders.Add((_initializingPluginId, provider));

    public IReadOnlyList<PluginSearchResult> SearchAll(string query)
    {
        var q = (query ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(q)) return Array.Empty<PluginSearchResult>();

        var snap = Vault.CurrentSnapshot;
        var results = new List<PluginSearchResult>();
        foreach (var provider in SearchProviders)
        {
            try
            {
                results.AddRange(provider.Search(q, snap));
            }
            catch
            {
                // Keep search resilient if a single plugin provider throws
            }
        }
        return results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void RegisterService<TService>(TService instance) where TService : class =>
        _services[typeof(TService)] = instance;

    public TService? GetService<TService>() where TService : class =>
        _services.TryGetValue(typeof(TService), out var inst) ? inst as TService : null;

    public void NavigateTo(string viewId, object? parameter = null) =>
        Events.PublishNavigate(viewId, parameter);

    public void OpenFile(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var handler = FileHandlers.FirstOrDefault(h =>
            h.Extensions.Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase)));
        if (handler != null)
        {
            handler.OpenFile(filePath);
            return;
        }
        OpenExternal(filePath);
    }

    public void OpenLink(string target, string? baseFolder = null)
    {
        if (string.IsNullOrWhiteSpace(target)) return;

        // Unwrap accidental [Label](url) or <url> strings so previously saved links still open cleanly
        (_, target) = MarkdownParser.NormalizeLinkInput(target);
        if (string.IsNullOrWhiteSpace(target)) return;

        // Web, Outlook URI, mailto
        if (target.Contains("://", StringComparison.Ordinal) ||
            target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase))
        {
            OpenExternal(target);
            return;
        }

        // Relative or absolute local file path
        var resolved = Path.IsPathRooted(target)
            ? target
            : Path.GetFullPath(Path.Combine(baseFolder ?? Vault.ActiveVault.RootPath, target));

        if (File.Exists(resolved))
        {
            OpenFile(resolved);
            return;
        }

        OpenExternal(resolved);
    }

    public void ShowToast(string message) => Events.PublishToast(message);

    public void OpenInVsCode(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "code",
                Arguments = $"\"{path}\"",
                UseShellExecute = true,
                CreateNoWindow = true
            });
        }
        catch
        {
            OpenExternal(path);
        }
    }

    private void OpenExternal(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast("Could not open link: " + ex.Message);
        }
    }
}
