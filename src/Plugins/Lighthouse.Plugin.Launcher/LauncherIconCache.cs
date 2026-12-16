using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lighthouse.Plugin.Launcher;

internal static class LauncherIconCache
{
    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;
    private const uint ShgfiUseFileAttributes = 0x000000010;
    private const uint FileAttributeNormal = 0x00000080;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref ShFileInfo psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static void LoadWebFaviconAsync(string vaultRoot, string url, Action<ImageSource> onLoaded)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
            return;

        var host = uri.Host.ToLowerInvariant();
        if (Cache.TryGetValue(host, out var cached))
        {
            onLoaded(cached);
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var cacheDir = Path.Combine(vaultRoot, "_launcher", "_favicons");
                Directory.CreateDirectory(cacheDir);
                var safeHost = string.Concat(host.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' ? c : '_'));
                var filePath = Path.Combine(cacheDir, safeHost + ".png");

                if (!File.Exists(filePath))
                {
                    var faviconUrl = $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(host)}&sz=64";
                    var bytes = await Http.GetByteArrayAsync(faviconUrl);
                    if (bytes.Length < 100) return;
                    await File.WriteAllBytesAsync(filePath, bytes);
                }

                var data = await File.ReadAllBytesAsync(filePath);
                using var ms = new MemoryStream(data);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();

                Cache[host] = bmp;
                Application.Current?.Dispatcher.BeginInvoke(() => onLoaded(bmp));
            }
            catch
            {
                // Fall back to 🌐 badge
            }
        });
    }

    public static void LoadIconAsync(string targetPath, Action<ImageSource> onLoaded)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return;
        var clean = targetPath.Trim().Trim('"');
        if (clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            clean.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
            clean.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase))
            return;

        if (Cache.TryGetValue(clean, out var cached))
        {
            onLoaded(cached);
            return;
        }

        _ = Task.Run(() =>
        {
            var resolved = ResolveExecutablePath(clean);
            if (string.IsNullOrEmpty(resolved)) return;

            ImageSource? img = ExtractShellIcon(resolved);
            if (img == null) return;

            Cache[clean] = img;
            Application.Current?.Dispatcher.BeginInvoke(() => onLoaded(img));
        });
    }

    private static ImageSource? ExtractShellIcon(string path)
    {
        try
        {
            var shinfo = new ShFileInfo();
            var flags = ShgfiIcon | ShgfiLargeIcon;
            var res = SHGetFileInfo(path, 0, ref shinfo, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
            if (res == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
            {
                shinfo = new ShFileInfo();
                res = SHGetFileInfo(path, FileAttributeNormal, ref shinfo, (uint)Marshal.SizeOf<ShFileInfo>(), flags | ShgfiUseFileAttributes);
            }

            if (res != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
            {
                try
                {
                    var bmp = Imaging.CreateBitmapSourceFromHIcon(
                        shinfo.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    bmp.Freeze();
                    return bmp;
                }
                finally
                {
                    DestroyIcon(shinfo.hIcon);
                }
            }
        }
        catch
        {
            // Fall back to monogram/emoji badge
        }
        return null;
    }

    private static string? ResolveExecutablePath(string raw)
    {
        if (File.Exists(raw) || Directory.Exists(raw))
            return raw;

        // Try resolving bare commands (e.g. "notepad.exe", "wt.exe") from PATH
        if (!Path.IsPathRooted(raw))
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var candidate = Path.Combine(dir, raw);
                    if (File.Exists(candidate)) return candidate;
                    if (!raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate + ".exe"))
                        return candidate + ".exe";
                }
                catch { /* ignore invalid PATH entries */ }
            }
        }
        return null;
    }
}
