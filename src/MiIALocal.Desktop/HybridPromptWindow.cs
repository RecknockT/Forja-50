using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MiIALocal.Desktop;

internal sealed class HybridPromptWindow : Window
{
    private readonly TextBox input;
    public string Value => input.Text.Trim();

    public HybridPromptWindow(string title, string description, string action, string initial = "")
    {
        Title = title;
        Width = 720;
        Height = initial.Length == 0 ? 370 : 620;
        MinWidth = 460;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(24, 35, 44));
        Foreground = Brushes.White;
        var panel = new DockPanel { Margin = new Thickness(20) };
        var heading = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancelar", IsCancel = true };
        var accept = new Button { Content = action, IsEnabled = !string.IsNullOrWhiteSpace(initial), Margin = new Thickness(8, 0, 0, 0) };
        accept.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(accept);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        input = new TextBox { Text = initial, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        input.TextChanged += (_, _) => accept.IsEnabled = Value.Length > 0;
        panel.Children.Add(input);
        Content = panel;
        Loaded += (_, _) => input.Focus();
    }
}
