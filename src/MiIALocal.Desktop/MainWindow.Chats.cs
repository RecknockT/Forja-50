using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private void PermissionChoice_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (settings is null || PermissionChoice.SelectedIndex < 0) return;
        var mode = (PermissionMode)PermissionChoice.SelectedIndex;
        if (mode == PermissionMode.Full && MessageBox.Show(this,
            "La IA podrá ejecutar comandos, borrar archivos, acceder fuera del proyecto y publicar cambios sin pedir permiso en todos los proyectos hasta detenerla. ¿Activar acceso total?",
            "Acceso total para esta ejecución", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            PermissionChoice.SelectedIndex = (int)settings.Permissions;
            return;
        }
        PermissionHint.Text = mode switch
        {
            PermissionMode.Full => "Sin confirmación para comandos y archivos hasta detener la IA.",
            PermissionMode.ReadOnly => "Solo permite explorar y leer. Sin terminal ni edición.",
            PermissionMode.Supervised => "Pregunta antes de editar archivos o ejecutar comandos.",
            _ => "Permite tareas habituales. Pregunta por rutas externas, borrados y git push."
        };
        if (mode == PermissionMode.Full || settings.Permissions == mode) return;
        settings.Permissions = mode;
        try { paths.SaveSettings(settings); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { StatusLabel.Text = error.Message; }
    }

    private void EditInstructions_Click(object sender, RoutedEventArgs e)
    {
        if (busy || closing) return;
        var editor = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Text = settings.CustomInstructions, MaxLength = 6000, Padding = new(12), FontSize = 15,
            Background = new SolidColorBrush(Color.FromRgb(30, 46, 57)), Foreground = Brushes.White,
            CaretBrush = Brushes.White, BorderBrush = Brushes.SlateGray
        };
        var window = new Window
        {
            Title = "Instrucciones para todos los chats", Owner = this, Width = 580, Height = 406,
            MinWidth = 410, MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Background, Foreground = Brushes.White, ShowInTaskbar = false
        };
        NativeWindowTheme.Attach(window);
        var panel = new DockPanel { Margin = new(22) };
        var description = new TextBlock
        {
            Text = "Se aplican a todos los proyectos de OpenCode. Por ejemplo, «Respondé en español y ejecutá las pruebas después de cada cambio». No incluyas contraseñas ni claves.",
            TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 14)
        };
        DockPanel.SetDock(description, Dock.Top);
        panel.Children.Add(description);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 14, 0, 0) };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new(16, 8, 16, 8) };
        var save = new Button { Content = "Guardar", Padding = new(16, 8, 16, 8), Margin = new(10, 0, 0, 0) };
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);
        panel.Children.Add(editor);
        window.Content = panel;
        save.Click += (_, _) =>
        {
            var previous = settings.CustomInstructions;
            try
            {
                settings.CustomInstructions = editor.Text.Trim();
                paths.SaveSettings(settings);
                if (runtime.ProcessesHealthy)
                    AppPaths.AtomicWrite(Path.Combine(paths.Root, "instrucciones.md"),
                        AgentConfiguration.ComposeInstructions(GitHubConnection.GitEnvironment(paths).Count != 0, settings.CustomInstructions, settings.VerifyChanges && ReleaseProfile.AgentV2));
                window.DialogResult = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                settings.CustomInstructions = previous;
                try { paths.SaveSettings(settings); }
                catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
                {
                    MessageBox.Show(window, rollback.Message, "No se pudieron recuperar los ajustes previos");
                    return;
                }
                MessageBox.Show(window, ex.Message, "No se pudieron guardar las instrucciones");
            }
        };
        if (window.ShowDialog() == true)
        {
            StatusLabel.Text = "Instrucciones guardadas para todos los chats.";
            if (ChatSidebar.IsVisible) ChatFolder.Text = "Instrucciones guardadas. Se aplicarán desde el próximo mensaje.";
        }
    }

    private async Task SyncNativeChatAsync()
    {
        if (runtime.History is not { } history) return;
        if (CurrentSession() is not { } id)
        {
            ActiveChat.Text = "Nuevo chat";
            ChatFolder.Text = "Elegí un proyecto o retomá una conversación";
            return;
        }
        try
        {
            var chat = await history.GetAsync(id, CancellationToken.None);
            if (chat is null || closing || history != runtime.History || id != CurrentSession()) return;
            history.Remember(chat);
            RememberVisit(chat.Id);
            if (!string.Equals(settings.LastProject, chat.Directory, StringComparison.OrdinalIgnoreCase))
            {
                settings.LastProject = chat.Directory;
                paths.SaveSettings(settings);
            }
            if (!chat.Title.Contains(ChatSearch.Text, StringComparison.OrdinalIgnoreCase)) ChatSearch.Clear();
            ActiveChat.Text = DisplayTitle(chat);
            ChatFolder.Text = chat.Directory;
            collapsedFolders.Remove(chat.Directory);
            await RefreshChatsAsync(true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
            or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            if (!closing && history == runtime.History) DetailLabel.Text = "No se pudo recordar el chat. Podés reabrirlo desde Historial.";
        }
    }

    private Task NavigateChatAsync(Func<CancellationToken, Task<string>> destination) => RunOperationAsync(async ct =>
    {
        StopVoiceChat();
        Silence();
        var url = await destination(ct);
        if (url == runtime.History?.Home)
        {
            DetailLabel.Text = "Elegí un proyecto en OpenCode.";
        }
        if (Chat.Source?.AbsoluteUri == url)
        {
            await SyncNativeChatAsync();
            return;
        }
        SetArchive(false);
        await OpenChatAsync(url);
    });

    private async void ChooseProject_Click(object sender, RoutedEventArgs e)
    {
        if (busy || !ChatHost.IsVisible || runtime.History is not { } history) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Abrir proyecto", Multiselect = false };
        if (dialog.ShowDialog(this) != true || history != runtime.History) return;
        ChatSearch.Clear();
        await NavigateChatAsync(ct => history.ResumeAsync(dialog.FolderName, ct));
    }

    private async void NewChat_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(settings.LastProject)) { ChooseProject_Click(sender, e); return; }
        ChatSearch.Clear();
        if (runtime.History is { } history) await NavigateChatAsync(ct => history.NewAsync(settings.LastProject, ct));
    }

    private readonly HashSet<string> collapsedFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> expandedHistories = new(StringComparer.OrdinalIgnoreCase);
    private ProjectChat[] recentChats = [];
    private int refreshSequence;
    private System.Windows.Threading.DispatcherTimer? chatTimer;

    private void SetChatLayout(bool visible, bool opening = false)
    {
        OpeningHistory.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
        ChatSidebar.IsEnabled = MainHeader.IsEnabled = !opening;
        ChatHeading.Visibility = ToggleSidebar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        SidebarColumn.Width = new GridLength(visible && sidebarHidden ? 0 : DeskWidth);
        ChatSidebar.Visibility = visible && !sidebarHidden ? Visibility.Visible : Visibility.Collapsed;
        SettingsSidebar.Visibility = StatusPanel.Visibility = StartButton.Visibility = WelcomeHeading.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        SetDesk(visible);
        if (opening)
        {
            WelcomePane.Visibility = VoiceTools.Visibility = Visibility.Collapsed;
            ChatHost.Visibility = Visibility.Visible;
            return;
        }
        if (!visible)
        {
            chatTimer?.Stop();
            refreshSequence++;
            return;
        }
        ShowChatPage(Chat.Source);
        ChatPermissions.Text = "Permisos · " + (PermissionChoice.SelectedItem as ComboBoxItem)?.Content;
        ChatPermissions.Foreground = PermissionChoice.SelectedIndex == (int)PermissionMode.Full ? Brushes.Orange : new SolidColorBrush(Color.FromRgb(137, 217, 198));
        var engine = settings.EngineMode switch
        {
            EngineMode.Glimmer => "Glimmer 1.5 · Alto",
            EngineMode.Basalt when runtime.Glimmer != null => "Glimmer 1.5 · Alto",
            EngineMode.Basalt when runtime.Candidate != null => "Qwen4 · Basalt 0.12",
            EngineMode.Basalt => settings.UseUncensored ? "Qwen4 Uncensored · Basalt" : "Qwen4 · Basalt",
            EngineMode.Qwen4 => GpuProfiles.Is3090(settings) ? "Qwen4 · KVMem" : "Qwen4 · llama.cpp",
            EngineMode.Inkling => "Inkling 2 Mini",
            _ => "Qwen · Swift"
        };
        ChatEngine.Text = $"{engine} · {settings.ContextTokens / 1024}K";
        ChatEngine.ToolTip = VoiceAllowed ? "Motor local" : VoiceLimit;
        ChatFolder.Text = settings.LastProject.Length > 0 ? settings.LastProject : "Abrí un proyecto o retomá un chat";
        if (chatTimer is null)
        {
            chatTimer = new() { Interval = TimeSpan.FromSeconds(15) };
            chatTimer.Tick += async (_, _) => { if (IsActive && !busy) await RefreshChatsAsync(false); };
            Closed += (_, _) => chatTimer.Stop();
        }
        chatTimer.Start();
        _ = RefreshChatsAsync(true);
    }

    private async void ChatSettings_Click(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        SetChatVisible(false);
        WelcomePane.Visibility = Visibility.Visible;
        if (runtime.Browsing) await RunOperationAsync(_ => runtime.StopAsync());
        RefreshControls();
    }

    private async void RefreshChats_Click(object sender, RoutedEventArgs e) => await RefreshChatsAsync(true);

    private async Task RefreshChatsAsync(bool force)
    {
        if (runtime.History is not { } history || ChatHost.Visibility != Visibility.Visible) return;
        var sequence = ++refreshSequence;
        try
        {
            var chats = await history.ListAsync("", CancellationToken.None, includeArchived: true);
            var activity = await history.ActiveAsync(CancellationToken.None);
            if (closing || sequence != refreshSequence || history != runtime.History) return;
            if (!force && chats.SequenceEqual(recentChats) && activity.SetEquals(activeChats)) return;
            activeChats = activity;
            recentChats = chats;
            RenderChats();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            if (sequence == refreshSequence && !closing) ChatFolder.Text = "No se pudo actualizar el historial. Volvé a intentarlo.";
        }
    }

    private void ChatSearch_Changed(object sender, TextChangedEventArgs e)
    {
        if (SearchPrompt is null) return;
        SearchPrompt.Visibility = ChatSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderChats();
    }

    private static string DisplayTitle(ProjectChat chat) =>
        chat.Title.StartsWith("New session - ", StringComparison.Ordinal) ? "Nuevo chat" : chat.Title;

    private static Button SidebarRow(string title, bool folder, bool selected, string? date = null)
    {
        var content = new DockPanel();
        if (date is not null)
        {
            var stamp = new TextBlock { Text = date, Foreground = Brushes.LightSlateGray, FontSize = 11, Margin = new(6, 1, 0, 0) };
            DockPanel.SetDock(stamp, Dock.Right);
            content.Children.Add(stamp);
        }
        content.Children.Add(new TextBlock
        {
            Text = title, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = selected || folder ? Brushes.White : Brushes.LightGray
        });
        var button = new Button
        {
            Content = content, MinHeight = 30, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = selected ? new SolidColorBrush(Color.FromRgb(49, 44, 53)) : Brushes.Transparent,
            Padding = new(folder ? 6 : 30, 3, 5, 3), Margin = new(0, folder ? 5 : 0, 0, 1)
        };
        System.Windows.Automation.AutomationProperties.SetName(button, title);
        return button;
    }

    private void RemoveRecentProject(string directory)
    {
        if (busy || runtime.History is not { } history) return;
        try
        {
            history.RemoveFromRecents(directory);
            refreshSequence++;
            collapsedFolders.Remove(directory);
            expandedHistories.Remove(directory);
            recentChats = recentChats.Where(x => !string.Equals(x.Directory, directory, StringComparison.OrdinalIgnoreCase)).ToArray();
            RenderChats();
            // Mantener abierto el chat actual para conservar borradores, sin restaurarlo al reiniciar.
            if (string.Equals(settings.LastProject, directory, StringComparison.OrdinalIgnoreCase))
            {
                settings.LastProject = "";
                paths.SaveSettings(settings);
            }
            ChatFolder.Text = "Proyecto quitado de recientes. Se conservaron los archivos y los chats.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ChatFolder.Text = "No se pudo guardar el cambio en recientes. " + ex.Message;
        }
    }

    private void RenderChats()
    {
        var query = ChatSearch.Text.Trim();
        var id = CurrentSession();
        ChatGroups.Children.Clear();
        var matching = recentChats.Where(x => x.Archived == viewingArchive).Where(x => x.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(x.Directory).Contains(query, StringComparison.OrdinalIgnoreCase));
        var filtered = matching.ToArray();
        void Heading(string text) => ChatGroups.Children.Add(new TextBlock { Text = text, FontSize = 13, Foreground = Brushes.Gray, FontWeight = FontWeights.SemiBold, Margin = new(8,22,0,8) });
        void Entry(ProjectChat item, bool indent)
        {
            var title = DisplayTitle(item);
            if (item.Id == id) ActiveChat.Text = title;
            var row = SidebarRow(title, false, indent && item.Id == id, activeChats.Contains(item.Id) ? "◌" : null);
            if (!indent) row.Padding = new(6,3,5,3);
            row.ToolTip = title + "\n" + item.Directory;
            row.Click += async (_, _) =>
            {
                if (item.Archived) { await RestoreChatAsync(item); return; }
                if (!Directory.Exists(item.Directory)) { MessageBox.Show(this, "La carpeta ya no existe."); return; }
                ChatSearch.Clear();
                SidebarSearch.Visibility = Visibility.Collapsed;
                if (item.Id != CurrentSession())
                    await NavigateChatAsync(_ => Task.FromResult(AgentConfiguration.ChatUrl(runtime.AgentPort, item.Id)));
            };
            ChatGroups.Children.Add(ChatRow(row, item));
        }
        if (!viewingArchive && filtered.Any(x => x.Pinned))
        {
            Heading("Fijados");
            foreach (var item in filtered.Where(x => x.Pinned)) Entry(item, false);
        }
        if (filtered.Length > 0) Heading(viewingArchive ? "Archivados" : "Proyectos");
        foreach (var group in filtered.GroupBy(x => x.Directory, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Key.Equals(settings.LastProject, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(g => g.Any(chat => chat.Pinned)))
        {
            var open = query.Length > 0 || !collapsedFolders.Contains(group.Key);
            var name = Path.GetFileName(group.Key);
            var folder = SidebarRow((name.Length == 0 ? group.Key : name), true, false);
            var icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(open ? "M1,12 L1,3 Q1,2 2,2 H6 L8,4 H13 V6 M1,12 L4,6 H15 L12,12 Z" : "M1,12 V2 H6 L8,4 H14 V12 Z"),
                Stroke = Brushes.LightGray, StrokeLineJoin = PenLineJoin.Round, Width = 15, Height = 14,
                Margin = new(0,0,9,0), VerticalAlignment = VerticalAlignment.Center
            };
            ((DockPanel)folder.Content).Children.Insert(0, icon);
            folder.ToolTip = group.Key;
            folder.Click += (_, _) =>
            {
                if (open) collapsedFolders.Add(group.Key);
                else collapsedFolders.Remove(group.Key);
                if (query.Length != 0) ChatSearch.Clear();
                else RenderChats();
            };
            var header = new DockPanel();
            var add = new Button
            {
                Content = "+", FontSize = 16, Padding = new(6, 0, 6, 0), Margin = new(0, 4, 0, 0),
                Background = Brushes.Transparent, ToolTip = "Nuevo chat en " + group.Key
            };
            System.Windows.Automation.AutomationProperties.SetName(add, "Nuevo chat en " + name);
            add.Click += async (_, _) =>
            {
                if (runtime.History is not { } history) return;
                ChatSearch.Clear();
                await NavigateChatAsync(ct => history.NewAsync(group.Key, ct));
            };
            var action = new MenuItem { Header = "Quitar de recientes" };
            action.Click += (_, _) => RemoveRecentProject(group.Key);
            folder.ContextMenu = new ContextMenu { Style = (Style)FindResource("ChatMenu"), Items = { action } };
            add.Opacity = 0;
            header.MouseEnter += (_, _) => add.Opacity = 1;
            header.MouseLeave += (_, _) => add.Opacity = 0;
            DockPanel.SetDock(add, Dock.Right);
            if (!viewingArchive) header.Children.Add(add);
            header.Children.Add(folder);
            ChatGroups.Children.Add(header);
            if (!open) continue;
            const int previewSize = 3;
            var ordered = group.OrderByDescending(item => item.Pinned).ToArray();
            var limited = query.Length == 0 && ordered.Length > previewSize;
            var expanded = expandedHistories.Contains(group.Key);
            var preview = ordered.Where((item, index) => index < previewSize || item.Pinned || item.Id == id).ToArray();
            foreach (var chat in limited && !expanded ? preview : ordered)
            {
                Entry(chat, true);
            }
            if (limited && preview.Length < ordered.Length)
            {
                var toggle = SidebarRow(expanded ? "Ver menos" : $"Ver {ordered.Length - preview.Length} más", false, false);
                toggle.Click += (_, _) =>
                {
                    if (expanded) expandedHistories.Remove(group.Key);
                    else expandedHistories.Add(group.Key);
                    RenderChats();
                };
                ChatGroups.Children.Add(toggle);
            }
        }
        if (!viewingArchive && filtered.Length > 0 && query.Length == 0)
        {
            Heading("Recientes");
            foreach (var item in filtered.Take(10)) Entry(item, false);
        }
        if (ChatGroups.Children.Count == 0)
            ChatGroups.Children.Add(new TextBlock
            {
                Text = query.Length > 0 ? "Sin coincidencias." : viewingArchive ? "No hay chats archivados." : "Tus chats aparecerán acá.",
                Foreground = Brushes.LightSlateGray, Margin = new(8, 12, 0, 0), TextWrapping = TextWrapping.Wrap
            });
    }
}
