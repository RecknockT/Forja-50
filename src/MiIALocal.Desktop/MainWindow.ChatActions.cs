using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private bool viewingArchive;
    private bool sidebarHidden;

    private void ShowChatPage(Uri? page)
    {
        var home = AgentConfiguration.IsLandingPage(page, runtime.AgentPort);
        SideChanges.Visibility = !home && OwnChat ? Visibility.Visible : Visibility.Collapsed;
        ChatLanding.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        Chat.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        VoiceTools.Visibility = !home && !OwnChat && VoiceAllowed ? Visibility.Visible : Visibility.Collapsed;
        if (home)
        {
            ActiveChat.Text = "Nuevo chat";
            ChatFolder.Text = "Forja 50";
        }
    }

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e)
    {
        if (!ChatHost.IsVisible)
        {
            var hide = SettingsSidebar.Visibility == Visibility.Visible;
            SidebarColumn.Width = new GridLength(hide ? 0 : DeskWidth);
            SettingsSidebar.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
            return;
        }
        sidebarHidden = !sidebarHidden;
        SidebarColumn.Width = new GridLength(sidebarHidden ? 0 : DeskWidth);
        ChatSidebar.Visibility = sidebarHidden ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FindChat_Click(object sender, RoutedEventArgs e)
    {
        if (sidebarHidden) ToggleSidebar_Click(sender, e);
        SidebarSearch.Visibility = Visibility.Visible;
        ChatSearch.Focus();
        ChatSearch.SelectAll();
    }

    private void ChatShortcut(object sender, KeyEventArgs e)
    {
        if (!ChatHost.IsVisible || busy) return;
        if (e.Key == Key.Escape && ChatSearch.IsKeyboardFocusWithin)
        {
            ChatSearch.Clear();
            SidebarSearch.Visibility = Visibility.Collapsed;
            if (Chat.IsVisible) Chat.Focus();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control || e.IsRepeat) return;
        if (e.Key == Key.K) FindChat_Click(sender, e);
        else if (e.Key == Key.B) ToggleSidebar_Click(sender, e);
        else if (e.Key == Key.O) ChooseProject_Click(sender, e);
        else if (e.Key == Key.N) NewChat_Click(sender, e);
        else return;
        e.Handled = true;
    }

    private void Archived_Click(object sender, RoutedEventArgs e) => SetArchive(!viewingArchive);

    private void SetArchive(bool show)
    {
        if (viewingArchive == show) return;
        viewingArchive = show;
        ArchiveLabel.Text = show ? "Volver a proyectos" : "Archivados";
        HistoryHeading.Text = show ? "Chats archivados" : "Proyectos";
        ChatSearch.Clear();
        RenderChats();
    }

    private DockPanel ChatRow(Button row, ProjectChat chat)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("ChatMenu") };
        void Action(string label, Func<Task> handle)
        {
            var item = new MenuItem { Header = label };
            item.Click += async (_, _) =>
            {
                if (busy || closing || runtime.History is null) return;
                try { await handle(); }
                catch (Exception error) when (error is IOException or HttpRequestException or InvalidOperationException
                    or UnauthorizedAccessException or OperationCanceledException or System.Text.Json.JsonException)
                {
                    ChatFolder.Text = "No se pudo actualizar la conversación. Actualizá el historial e intentá de nuevo.";
                }
            };
            menu.Items.Add(item);
        }
        if (chat.Archived) Action("Restaurar chat", () => RestoreChatAsync(chat));
        else
        {
            Action(chat.Pinned ? "Desfijar" : "Fijar arriba", async () =>
            {
                runtime.History!.Pin(chat, !chat.Pinned);
                await RefreshChatsAsync(true);
            });
            Action("Renombrar", () => RenameChatAsync(chat));
            Action("Archivar", () => RemoveChatAsync(chat, false));
        }

        Action("Eliminar chat…", () => RemoveChatAsync(chat, true));

        var actions = new Button
        {
            Content = "···", FontWeight = FontWeights.Bold, Foreground = Brushes.LightGray,
            ToolTip = "Opciones del chat", Padding = new(5, 0, 5, 0), Margin = new(0),
            Background = Brushes.Transparent
        };
        AutomationProperties.SetName(actions, "Opciones de " + DisplayTitle(chat));
        ((MenuItem)menu.Items[menu.Items.Count - 1]).Foreground = new SolidColorBrush(Color.FromRgb(255, 153, 145));
        row.ContextMenu = menu;
        actions.Click += (_, _) =>
        {
            menu.PlacementTarget = actions;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        var panel = new DockPanel();
        DockPanel.SetDock(actions, Dock.Right);
        actions.Opacity = 0;
        panel.MouseEnter += (_, _) => actions.Opacity = 1;
        panel.MouseLeave += (_, _) => actions.Opacity = 0;
        panel.Children.Add(actions);
        panel.Children.Add(row);
        return panel;
    }

    private async Task RenameChatAsync(ProjectChat chat)
    {
        if (runtime.History is not { } history) return;
        var dialog = new Window
        {
            Owner = this, Title = "Renombrar chat", Width = 420, SizeToContent = SizeToContent.Height,
            Background = WindowSurface.Background, Foreground = Brushes.White, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize
        };
        NativeWindowTheme.Attach(dialog);
        var title = new TextBox { Text = DisplayTitle(chat), MaxLength = 160 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Guardar", IsDefault = true };
        title.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(title.Text);
        save.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(new Button { Content = "Cancelar", IsCancel = true });
        buttons.Children.Add(save);
        dialog.Content = new StackPanel { Margin = new(20), Children = { title, buttons } };
        dialog.Loaded += (_, _) => { title.Focus(); title.SelectAll(); };
        if (dialog.ShowDialog() != true || runtime.History != history) return;
        await history.RenameAsync(chat, title.Text, CancellationToken.None);
        await RefreshChatsAsync(true);
    }

    private async Task RestoreChatAsync(ProjectChat chat)
    {
        if (runtime.History is not { } history) return;
        try
        {
            history.Archive(chat, false);
            SetArchive(false);
            await RefreshChatsAsync(true);
            if (Directory.Exists(chat.Directory))
                await NavigateChatAsync(_ => Task.FromResult(AgentConfiguration.ChatUrl(runtime.AgentPort, chat.Id)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ChatFolder.Text = "No se pudo restaurar el chat.";
        }
    }

    private async Task RemoveChatAsync(ProjectChat chat, bool delete)
    {
        if (runtime.History is not { } history) return;
        if (delete && MessageBox.Show(this,
            $"¿Eliminar «{DisplayTitle(chat)}» de {chat.Directory}?\n\nSe borrará la conversación de OpenCode. Los archivos del proyecto se conservarán. Esta acción no se puede deshacer.",
            "Eliminar chat", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (runtime.History != history) return;
        if (delete) await history.DeleteAsync(chat, CancellationToken.None);
        else history.Archive(chat, true);
        if (CurrentSession() == chat.Id)
        {
            var next = recentChats.FirstOrDefault(item => item.Id != chat.Id && !item.Archived
                && item.Directory.Equals(chat.Directory, StringComparison.OrdinalIgnoreCase));
            await NavigateChatAsync(_ => Task.FromResult(next is null ? history.Home : AgentConfiguration.ChatUrl(runtime.AgentPort, next.Id)));
        }
        await RefreshChatsAsync(true);
    }
}
