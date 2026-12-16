using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lighthouse.Plugin.Launcher;

internal static class LauncherIconCache
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ExtractAssociatedIcon(IntPtr hInst, string lpIconPath, out ushort lpiIcon);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static void LoadIconAsync(string targetPath, Action<ImageSource> onLoaded)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return;
        if (targetPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            targetPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            targetPath.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
            targetPath.StartsWith("outlook:", StringComparison.OrdinalIgnoreCase))
            return;

        if (Cache.TryGetValue(targetPath, out var cached))
        {
            if (cached != null)
                onLoaded(cached);
            return;
        }

        _ = Task.Run(() =>
        {
            ImageSource? img = null;
            try
            {
                if (File.Exists(targetPath))
                {
                    ushort iconIndex;
                    var hIcon = ExtractAssociatedIcon(IntPtr.Zero, targetPath, out iconIndex);
                    if (hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            var bmp = Imaging.CreateBitmapSourceFromHIcon(
                                hIcon,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            bmp.Freeze();
                            img = bmp;
                        }
                        finally
                        {
                            DestroyIcon(hIcon);
                        }
                    }
                }
            }
            catch
            {
                // Fall back to emoji/monogram badge
            }

            Cache[targetPath] = img;
            if (img != null)
                Application.Current?.Dispatcher.BeginInvoke(() => onLoaded(img));
        });
    }
}
