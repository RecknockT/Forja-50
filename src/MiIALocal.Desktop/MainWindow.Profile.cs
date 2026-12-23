using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private LocalProfile profile = new();

    private void ApplyProfile(LocalProfile value)
    {
        profile = value;
        DeskIdentity.Text = value.DisplayName;
        DeskAvatar.Content = value.Avatar(25);
        ProfileButton.ToolTip = value.DisplayName + " · Menú de perfil";
    }

    private void ProfileMenu_Click(object sender, RoutedEventArgs e)
    {
        if (closing) return;
        CreateProfileMenu().IsOpen = true;
    }

    private ContextMenu CreateProfileMenu()
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("ChatMenu"), ItemContainerStyle = null, Width = 236,
            PlacementTarget = ProfileButton, Placement = PlacementMode.Top, VerticalOffset = -5
        };
        var itemStyle = (Style)FindResource("ChatAction");
        void Edit()
        {
            var editor = new ProfileWindow(paths, profile) { Owner = this };
            if (editor.ShowDialog() == true) ApplyProfile(editor.Result);
        }
        void Add(string icon, string title, Action action, bool enabled = true)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                Width = 26, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = title });
            var item = new MenuItem { Style = itemStyle, Header = row, IsEnabled = enabled, Opacity = enabled ? 1 : .5 };
            System.Windows.Automation.AutomationProperties.SetName(item, title);
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        var header = new DockPanel { Margin = new Thickness(0,3,0,4) };
        var avatar = profile.Avatar(34);
        avatar.Margin = new Thickness(0,0,10,0);
        header.Children.Add(avatar);
        var labels = new StackPanel { Width = 155 };
        labels.Children.Add(new TextBlock { Text = profile.DisplayName, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis });
        labels.Children.Add(new TextBlock { Text = "Perfil local", FontSize = 12, Foreground = Brushes.Silver });
        header.Children.Add(labels);
        var account = new MenuItem { Style = itemStyle, Header = header, ToolTip = "Editar perfil" };
        account.Click += (_, _) => Edit();
        menu.Items.Add(account);
        menu.Items.Add(new Separator { Margin = new Thickness(8,3,8,4), Opacity = .3 });
        Add("\uE77B", "Perfil", Edit);
        Add("\uE8B7", "Preferencias del chat", () => WorkspaceAction("prefs"), OwnChat && CurrentSession() != null);
        Add("\uE713", "Configuración", () => ChatSettings_Click(this, new()), !busy);
        menu.Items.Add(new Separator { Margin = new Thickness(8,3,8,4), Opacity = .3 });
        Add("\uE897", "Ayuda", () => DeskMenu(HelpButton, new()));
        return menu;
    }
}
