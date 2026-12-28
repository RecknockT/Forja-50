using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shell;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private const double DeskWidth = 256;
    private readonly List<string> visits = [];
    private int visit = -1;
    private bool browsing;

    private void PreferencesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Section3 is null || PreferencesSection.SelectedIndex < 0) return;
        var pages = new[] { Section0, Section1, Section2, Section3 };
        for (int i = 0; i < pages.Length; i++)
            pages[i].Visibility = i == PreferencesSection.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        PreferenceScroll.ScrollToTop();
    }

    private void FilesSection_Click(object sender, RoutedEventArgs args) => PreferencesSection.SelectedIndex = 3;

    private void GoToModel(object sender, RoutedEventArgs args) => PreferencesSection.SelectedIndex = 0;

    private void SetDesk(bool visible)
    {
        DeskBar.Visibility = DeskSurface.Visibility = Visibility.Visible;
        ToggleSidebar.Visibility = Visibility.Visible;
        DeskBack.Visibility = DeskForward.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        DeskControls.Visibility = visible && OwnChat ? Visibility.Visible : Visibility.Collapsed;
        EngineButtons.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        WindowSurface.Background = new SolidColorBrush(Color.FromRgb(32,29,33));
        MainContent.Margin = visible ? new Thickness(1,38,1,1) : new Thickness(26,57,26,16);
        MainHeader.Margin = visible ? new Thickness(16,6,12,6) : new Thickness(0,0,0,18);
        MainHeader.MinHeight = visible ? 32 : 0;
        if (WindowChrome.GetWindowChrome(this) == null)
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 31, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(9), UseAeroCaptionButtons = false
            });
        if (visible) ApplyProfile(LocalProfile.Load(paths));
        UpdateVisits();
    }

    private void UpdateVisits()
    {
        DeskBack.IsEnabled = visit > 0;
        DeskForward.IsEnabled = visit + 1 < visits.Count;
    }

    private void RememberVisit(string id)
    {
        if (browsing || visits.ElementAtOrDefault(visit) == id) return;
        visits.RemoveRange(visit + 1, visits.Count - visit - 1);
        visits.Add(id);
        if (visits.Count > 100) visits.RemoveAt(0);
        visit = visits.Count - 1;
        UpdateVisits();
    }

    private async Task GoToVisit(int delta)
    {
        if (runtime.History is not { } history || browsing || busy) return;
        browsing = true;
        try
        {
            while (visit + delta >= 0 && visit + delta < visits.Count)
            {
                var index = visit + delta;
                var chat = recentChats.FirstOrDefault(c => c.Id == visits[index] && !c.Archived);
                if (chat is null || !Directory.Exists(chat.Directory))
                {
                    visits.RemoveAt(index);
                    if (delta < 0) visit--;
                    continue;
                }
                if (history != runtime.History) return;
                visit = index;
                await NavigateChatAsync(_ => Task.FromResult(AgentConfiguration.ChatUrl(runtime.AgentPort, chat.Id)));
                break;
            }
        }
        finally { browsing = false; UpdateVisits(); }
    }

    private async void DeskAction(object sender, RoutedEventArgs e)
    {
        var action = (string)((FrameworkElement)sender).Tag;
        switch (action)
        {
            case "minimize": SystemCommands.MinimizeWindow(this); break;
            case "maximize":
                if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
                else SystemCommands.MaximizeWindow(this);
                break;
            case "close": Close(); break;
            case "back": await GoToVisit(-1); break;
            case "forward": await GoToVisit(1); break;
            case "clear": ChatSearch.Clear(); SidebarSearch.Visibility = Visibility.Collapsed; break;
            default: WorkspaceAction(action); break;
        }
    }

    private void WorkspaceAction(string action)
    {
        if (OwnChat && Chat.IsVisible && CurrentSession() is { } sid && Chat.CoreWebView2 is { } browser)
            browser.PostWebMessageAsJson(JsonSerializer.Serialize(new { sid, type = "action", action }));
        else if (action == "prefs") ChatSettings_Click(this, new());
        else if (action == "find") FindChat_Click(this, new());
        else if (action == "changes") ChatFolder.Text = "Abrí un chat de Forja para revisar ediciones.";
    }

    private void DeskMenu(object sender, RoutedEventArgs args)
    {
        if (OpeningHistory.IsVisible) return;
        var button = (Button)sender;
        var menu = new ContextMenu { Style = (Style)FindResource("ChatMenu"), PlacementTarget = button, Placement = PlacementMode.Bottom };
        void Add(string label, Action click, bool enabled = true)
        {
            var item = new MenuItem { Header = label, IsEnabled = enabled };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        var canChat = OwnChat && CurrentSession() != null;
        if (button.Tag as string == "file")
            if (lightChat == null && lightStart == null)
                Add("Iniciar chat de Gromi con visión", () => ToggleLightChat(true), !closing && !runtime.SharingWithGromi && !busy);
            Add(GromiLightLabel, ToggleLightChat, !closing && !runtime.SharingWithGromi && (!busy || lightChat != null || lightStart != null));
        void OpenProject() => ChooseProject_Click(this, new());
        void Settings() => ChatSettings_Click(this, new());
        if (!ChatHost.IsVisible && button.Tag as string != "help")
        {
            void Page(int index)
            {
                SettingsSidebar.Visibility = Visibility.Visible;
                SidebarColumn.Width = new GridLength(DeskWidth);
                PreferencesSection.SelectedIndex = index;
            }
            if (button.Tag as string == "file")
            {
                Add(StartButton.Content.ToString()!, () => Start_Click(this, new()), StartButton.IsEnabled);
                Add("Detener IA", () => Stop_Click(this, new()), StopButton.IsEnabled);
                Add("Cerrar ventana", Close);
            }
            else if (button.Tag as string == "edit")
            {
                Add("Instrucciones globales", () => EditInstructions_Click(this, new()), EditInstructions.IsEnabled);
                Add("Chat y permisos", () => Page(1), ProgrammingOptions.IsVisible);
                Add("Voz y micrófono", () => Page(2), ProgrammingOptions.IsVisible);
            }
            else
            {
                Add("Alternar barra lateral", () => ToggleSidebar_Click(this, new()));
                Add("Modelo y contexto", () => Page(0), ProgrammingOptions.IsVisible);
                Add("Archivos del modelo", () => Page(3), ProgrammingOptions.IsVisible);
                Add("Detalles técnicos", () => ConfigurationExpander.IsExpanded = !ConfigurationExpander.IsExpanded);
            }
            menu.IsOpen = true;
            return;
        }
        switch (button.Tag as string)
        {
            case "file":
                Add("Chat nuevo     Ctrl+N", () => NewChat_Click(this, new()));
                Add("Abrir proyecto…     Ctrl+O", OpenProject);
                Add("Guardar conversación…", () => WorkspaceAction("export"), canChat);
                Add("Cerrar ventana", Close);
                break;
            case "edit":
                Add("Buscar chats     Ctrl+K", () => FindChat_Click(this, new()));
                Add("Buscar en el chat     Ctrl+F", () => WorkspaceAction("find"), canChat);
                Add("Instrucciones globales", () => EditInstructions_Click(this, new()));
                Add("Preferencias del proyecto", () => WorkspaceAction("prefs"), canChat);
                break;
            case "view":
                Add("Alternar barra lateral     Ctrl+B", () => ToggleSidebar_Click(this, new()));
                Add("Cambios", () => WorkspaceAction("changes"), canChat);
                Add("Git", () => WorkspaceAction("branch"), canChat);
                Add("Contexto y memoria", () => WorkspaceAction("usage"), canChat);
                break;
            case "help":
                Add("Buscar actualizaciones…", () => Update_Click(button, new()), UpdateButton.IsEnabled);
                if (installerReady && availableUpdate != null)
                    Add($"Instalar {availableUpdate.Version} y reiniciar", () => Update_Click(UpdateBadge, new()), UpdateBadge.IsEnabled);
                Add("Atajos del teclado", () => WorkspaceAction("prefs"), canChat);
                Add("Diagnóstico y registros", () => Logs_Click(this, new()));
                Add("Versiones de Forja 50", () => Versions_Click(this, new()));
                break;
            case "thread" when recentChats.FirstOrDefault(x => x.Id == CurrentSession()) is { } chat:
                var row = SidebarRow(chat.Title, false, false);
                ChatRow(row, chat);
                menu = row.ContextMenu!;
                menu.PlacementTarget = button;
                menu.Placement = PlacementMode.Bottom;
                break;
            case "filter":
                Add("Proyectos y recientes", () => { SetArchive(false); ChatSearch.Clear(); });
                Add("Archivados", () => SetArchive(true));
                Add("Actualizar historial", () => RefreshChats_Click(this, new()));
                break;
            default:
                Add("Abrir proyecto…", OpenProject);
                Add(viewingArchive ? "Volver a proyectos" : "Archivados", () => Archived_Click(this, new()));
                Add("Instrucciones globales", () => EditInstructions_Click(this, new()));
                Add("Configuración", Settings);
                Add("Compartir con Gromi" + (GromiShare.IsChecked == true ? "  ✓" : ""), () =>
                {
                    GromiShare.IsChecked = GromiShare.IsChecked != true;
                    GromiShare_Click(this, new());
                }, GromiShare.IsEnabled);
                Add("Detener IA", () => Stop_Click(this, new()), StopButton.IsEnabled);
                break;
        }
        menu.IsOpen = true;
    }
}
