using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lighthouse.Plugin.Bookmarks;

/// <summary>
/// Asynchronous website favicon loader with local disk caching in _bookmarks/.favicons/.
/// </summary>
public static class FaviconCache
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    private static readonly ConcurrentDictionary<string, ImageSource?> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

    static FaviconCache()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("LighthouseBookmarks/1.0");
    }

    public static void LoadFaviconAsync(string vaultRoot, string url, Action<ImageSource> onLoaded)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
            return;

        var host = uri.Host.ToLowerInvariant();
        if (MemoryCache.TryGetValue(host, out var cached))
        {
            if (cached != null) onLoaded(cached);
            return;
        }

        var cacheDir = Path.Combine(vaultRoot, "_bookmarks", ".favicons");
        var cacheFile = Path.Combine(cacheDir, SanitizeHost(host) + ".png");

        _ = Task.Run(async () =>
        {
            try
            {
                byte[]? bytes = null;
                if (File.Exists(cacheFile))
                {
                    bytes = await File.ReadAllBytesAsync(cacheFile);
                }
                else
                {
                    // High-res 64px favicon via Google S2 service, fallback to direct /favicon.ico
                    bytes = await TryDownloadAsync($"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(host)}&sz=64")
                            ?? await TryDownloadAsync($"{uri.Scheme}://{host}/favicon.ico");

                    if (bytes is { Length: > 0 })
                    {
                        Directory.CreateDirectory(cacheDir);
                        await File.WriteAllBytesAsync(cacheFile, bytes);
                    }
                }

                if (bytes is not { Length: > 0 })
                {
                    MemoryCache[host] = null;
                    return;
                }

                var img = DecodeImage(bytes);
                MemoryCache[host] = img;
                if (img != null)
                {
                    Application.Current?.Dispatcher.BeginInvoke(() => onLoaded(img));
                }
            }
            catch
            {
                MemoryCache[host] = null;
            }
        });
    }

    private static async Task<byte[]?> TryDownloadAsync(string endpoint)
    {
        try
        {
            using var resp = await Http.GetAsync(endpoint);
            if (!resp.IsSuccessStatusCode) return null;
            var data = await resp.Content.ReadAsByteArrayAsync();
            return data.Length > 32 ? data : null;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? DecodeImage(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 64;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static string SanitizeHost(string host)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(host.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
