using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lighthouse.App.Plugins;

namespace Lighthouse.App.Shell;

public sealed class PluginsView : UserControl
{
    private readonly PluginHost _host;
    private readonly StackPanel _rootStack;

    public PluginsView(PluginHost host)
    {
        _host = host;

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(24, 20, 24, 20)
        };

        _rootStack = new StackPanel { MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        scroll.Content = _rootStack;
        Content = scroll;

        _host.PluginsChanged += OnPluginsChanged;
        Unloaded += (_, _) => _host.PluginsChanged -= OnPluginsChanged;
        Render();
    }

    private void OnPluginsChanged() => Dispatcher.BeginInvoke(Render);

    private void Render()
    {
        _rootStack.Children.Clear();

        var title = new TextBlock { Text = "Installed Plugins", FontSize = 22, FontWeight = FontWeights.Bold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        _rootStack.Children.Add(title);

        var sub = new TextBlock
        {
            Text = $"Enable or disable plugins live. Drop external ILighthousePlugin DLLs into: {_host.ExternalPluginsDirectory}",
            FontSize = 12.5,
            Margin = new Thickness(0, 4, 0, 16),
            TextWrapping = TextWrapping.Wrap
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        _rootStack.Children.Add(sub);

        var enabledCount = _host.LoadedPlugins.Count(p => _host.IsPluginEnabled(p.Id));
        var statsCard = MakeCard(new WrapPanel
        {
            Children =
            {
                Badge($"🔌 {enabledCount}/{_host.LoadedPlugins.Count} Enabled"),
                Badge($"🧭 {_host.Views.Count} Active Views"),
                Badge($"📄 {_host.FileHandlers.Count} File Handlers"),
                Badge($"⚡ {_host.ItemActions.Count} Cross-Plugin Actions"),
                Badge($"⌘ {_host.Commands.Count} Commands")
            }
        });
        _rootStack.Children.Add(statsCard);

        foreach (var plugin in _host.LoadedPlugins)
        {
            var isEnabled = _host.IsPluginEnabled(plugin.Id);
            var body = new StackPanel { Opacity = isEnabled ? 1.0 : 0.6 };
            var head = new DockPanel();

            var rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rightControls.Children.Add(Badge("v" + plugin.Version));

            var toggleBtn = new Button
            {
                Content = isEnabled ? "✓ Enabled" : "○ Disabled",
                Padding = new Thickness(11, 4, 11, 4),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isEnabled ? "#DCFCE7" : "#F1F5F9")),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isEnabled ? "#166534" : "#475569")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isEnabled ? "#86EFAC" : "#CBD5E1"))
            };
            var pluginId = plugin.Id;
            toggleBtn.Click += (_, _) => _host.SetPluginEnabled(pluginId, !isEnabled);
            rightControls.Children.Add(toggleBtn);

            DockPanel.SetDock(rightControls, Dock.Right);
            head.Children.Add(rightControls);

            var nameTb = new TextBlock { Text = plugin.Name, FontSize = 15.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            nameTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            head.Children.Add(nameTb);
            body.Children.Add(head);

            var idTb = new TextBlock { Text = plugin.Id, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 6) };
            idTb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            body.Children.Add(idTb);

            var descTb = new TextBlock { Text = plugin.Description, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            descTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            body.Children.Add(descTb);

            _rootStack.Children.Add(MakeCard(body));
        }
    }

    private static Border MakeCard(UIElement child)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 10),
            Child = child
        };
        b.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        b.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return b;
    }

    private static Border Badge(string text) => new()
    {
        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E7FF")),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(9, 3, 9, 3),
        Margin = new Thickness(0, 0, 8, 4),
        Child = new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3730A3")),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold
        }
    };
}
