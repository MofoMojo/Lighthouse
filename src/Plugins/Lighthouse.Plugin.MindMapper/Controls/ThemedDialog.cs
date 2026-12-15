using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MindMapper.Controls;

public static class ThemedDialog
{
    public static void ShowAlert(Window owner, string title, string message, bool isError = true)
    {
        _ = ShowConfirm(
            owner,
            title,
            message,
            primaryText: "OK",
            isDestructive: isError,
            secondaryText: null,
            cancelText: null);
    }

    public static MessageBoxResult ShowConfirm(
        Window owner,
        string title,
        string message,
        string primaryText,
        bool isDestructive = false,
        string? secondaryText = null,
        string? cancelText = "Cancel")
    {
        var result = MessageBoxResult.Cancel;

        var dialog = new Window
        {
            Owner = owner,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 15.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["UiTextPrimary"],
            Margin = new Thickness(0, 0, 0, 8)
        };

        var msgBlock = new TextBlock
        {
            Text = message,
            FontSize = 12.5,
            Foreground = (Brush)Application.Current.Resources["UiTextMuted"],
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 360,
            Margin = new Thickness(0, 0, 0, 18)
        };

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var chipStyle = (Style)Application.Current.Resources["SmallChipBtn"];

        if (!string.IsNullOrEmpty(cancelText))
        {
            var btnCancel = new Button
            {
                Content = cancelText,
                Style = chipStyle,
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0)
            };
            btnCancel.Click += (_, _) => { result = MessageBoxResult.Cancel; dialog.Close(); };
            btnRow.Children.Add(btnCancel);
        }

        if (!string.IsNullOrEmpty(secondaryText))
        {
            var btnSecondary = new Button
            {
                Content = secondaryText,
                Style = chipStyle,
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0)
            };
            btnSecondary.Click += (_, _) => { result = MessageBoxResult.No; dialog.Close(); };
            btnRow.Children.Add(btnSecondary);
        }

        var btnPrimary = new Button
        {
            Content = primaryText,
            Style = chipStyle,
            Padding = new Thickness(14, 6, 14, 6),
            Background = new SolidColorBrush(isDestructive
                ? Color.FromRgb(0xDC, 0x26, 0x26)
                : Color.FromRgb(0x1A, 0x8C, 0xFF)),
            Foreground = Brushes.White,
            FontWeight = FontWeights.SemiBold
        };
        btnPrimary.Click += (_, _) => { result = MessageBoxResult.Yes; dialog.Close(); };
        btnRow.Children.Add(btnPrimary);

        var body = new StackPanel { MinWidth = 320 };
        body.Children.Add(titleBlock);
        body.Children.Add(msgBlock);
        body.Children.Add(btnRow);

        var card = new Border
        {
            Margin = new Thickness(16),
            Background = (Brush)Application.Current.Resources["UiSurfaceBg"],
            BorderBrush = (Brush)Application.Current.Resources["UiBorderBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(20, 18, 20, 18),
            Effect = (System.Windows.Media.Effects.Effect)Application.Current.Resources["PillShadow"],
            Child = body
        };

        dialog.Content = card;
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                result = MessageBoxResult.Cancel;
                dialog.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                result = MessageBoxResult.Yes;
                dialog.Close();
                e.Handled = true;
            }
        };

        dialog.ShowDialog();
        return result;
    }
}
