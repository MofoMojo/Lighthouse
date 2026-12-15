using System.Windows;
using System.Windows.Media;
using Lighthouse.App.Shell;
using Lighthouse.Core.Themes;

namespace Lighthouse.App;

public partial class App : Application
{
    public void ApplyTheme(AppTheme theme)
    {
        var dict = new ResourceDictionary
        {
            ["SurfaceBrush"] = BrushOf(theme.SurfaceHex),
            ["SidebarBrush"] = BrushOf(theme.SidebarHex),
            ["CardBrush"] = BrushOf(theme.CardHex),
            ["SubtleBrush"] = BrushOf(theme.SubtleHex),
            ["InputBrush"] = BrushOf(theme.InputHex),
            ["BorderBrush"] = BrushOf(theme.BorderHex),
            ["TextPrimaryBrush"] = BrushOf(theme.TextPrimaryHex),
            ["TextMutedBrush"] = BrushOf(theme.TextMutedHex),
            ["AccentBrush"] = BrushOf(theme.AccentHex),
            ["AccentSecondaryBrush"] = BrushOf(theme.AccentSecondaryHex),
            ["SuccessBrush"] = BrushOf(theme.SuccessHex),
            ["WarningBrush"] = BrushOf(theme.WarningHex),
            ["DangerBrush"] = BrushOf(theme.DangerHex)
        };

        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(dict);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Themes/CommonStyles.xaml", UriKind.Relative) });
    }

    private static SolidColorBrush BrushOf(string hex)
    {
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
        catch
        {
            return Brushes.Gray;
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
        };
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
