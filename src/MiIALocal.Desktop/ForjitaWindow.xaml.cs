using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

internal partial class ForjitaWindow : Window
{
    private readonly AppPaths paths;
    private readonly CancellationTokenSource closed = new();
    private readonly List<WarzoneLink> links;
    private readonly List<string> allowed;
    private ForjitaEntry[] directory = [];
    private bool editing;
    private string previousHost = "", previousGuild = "";

    internal ForjitaWindow(AppPaths paths, bool vision, GromiServer[]? savedHosts = null)
    {
        this.paths = paths;
        var current = ForjitaSettings.Load(paths);
        links = [..current.Players];
        allowed = [..current.Callers];
        InitializeComponent();
        MaxHeight = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24);
        Closed += (_, _) => closed.Cancel();
        Host.Text = current.Host;
        var hosts = savedHosts ?? GromiServers.Read();
        if (hosts.Length > 0)
        {
            SavedHosts.ItemsSource = hosts.Cast<object>().Prepend("Elegí un servidor guardado en Gromi…").ToArray();
            SavedHosts.Visibility = Visibility.Visible;
            var index = Array.FindIndex(hosts, h => h.Address == current.Host);
            if (current.Host.Length == 0 && hosts.Length == 1) index = 0;
            SavedHosts.SelectedIndex = index + 1;
        }
        Guild.Text = current.Guild;
        previousHost = Host.Text;
        previousGuild = current.Guild;
        Channel.Text = current.Channel;
        BotKey.Text = current.Chelebot;
        CommandId.Text = current.Lechear.Command;
        Game.Text = current.Lechear.Game;
        Cod.Text = current.Lechear.Cod;
        Members.Text = current.Lechear.Members;
        Identity.Content = ForjitaSettings.HasIdentity(paths) ? "Ver clave pública" : "Crear identidad";
        (current.Enabled ? current.Live ? Live : Dry : Off).IsChecked = true;
        if (!vision) Notice.Text = "Para usar Forjita, activá la lectura de imágenes en Gromi.";
        editing = true;
        Page(ConnectionTab);
        Render();
    }

    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        ModeHelp.Foreground = sender == Live ? Brushes.Orange : Brushes.Aquamarine;
        ModeHelp.Text = sender == Live ? "Al guardar, CheleBot podrá sumar una leche por jugador con menos de 2.000 de daño."
            : sender == Dry ? "Analiza la captura y cuenta candidatos sin enviar el comando a CheleBot."
            : "El conector se queda apagado. Podés guardar una configuración incompleta.";
    }

    private void Tab_Click(object sender, RoutedEventArgs e) => Page((Button)sender);
    private void Page(Button selected)
    {
        foreach (var (button, panel) in new[] { (ConnectionTab, Connection), (PlayersTab, Players), (CommandTab, Command) })
        {
            panel.Visibility = selected == button ? Visibility.Visible : Visibility.Collapsed;
            button.Foreground = selected == button ? Brushes.Aquamarine : Brushes.WhiteSmoke;
            button.Background = new SolidColorBrush(selected == button ? Color.FromRgb(39,65,60) : Color.FromRgb(48,49,53));
        }
        Scroll.ScrollToHome();
    }

    private async Task RunAsync(Func<Task> action)
    {
        Editor.IsEnabled = SaveButton.IsEnabled = false;
        try { await action(); }
        catch (InvalidDataException ex) { Notice.Text = ex.Message; }
        catch (OperationCanceledException) { Notice.Text = "La consulta tardó demasiado. Revisá la conexión."; }
        catch (Exception) { Notice.Text = "No se pudo completar la operación. Revisá la conexión y la carpeta de datos."; }
        finally { Editor.IsEnabled = SaveButton.IsEnabled = true; }
    }

    private async Task IdentifyAsync()
    {
        PublicKey.Text = await ForjitaSettings.IdentityAsync(paths, closed.Token);
        Identity.Content = "Copiar clave";
    }

    private async void Identity_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (PublicKey.Text.Length == 0) { await IdentifyAsync(); Notice.Text = "Identidad lista. Copiá la clave para instalar el agente."; }
        else { Clipboard.SetText(PublicKey.Text); Notice.Text = "Clave pública copiada."; }
    });

    private async void Discover_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (!ForjitaSettings.ValidHost(Host.Text.Trim())) throw new InvalidDataException("Ingresá el enlace quic:// del servidor.");
        Notice.Text = "Consultando el servidor…";
        await IdentifyAsync();
        ApplyDirectory(await ForjitaSettings.DirectoryAsync(paths, Host.Text.Trim(), closed.Token));
        Notice.Text = directory.Length == 0 ? "Instalá la clave pública desde Integraciones y volvé a consultar."
            : "Elegí la comunidad y el canal. Verificá las claves antes de vincular.";
    });

    private void ApplyDirectory(ForjitaEntry[] entries)
    {
        directory = entries;
        Fill(GuildList, "guild");
        RefreshChoices();
    }

    private void Fill(ComboBox box, string kind)
    {
        var items = directory.Where(x => x.Kind == kind && (kind == "guild" || x.Guild == Guild.Text.Trim().ToLowerInvariant()))
            .OrderBy(x => x.Name).ToArray();
        var label = kind switch
        {
            "guild" => "Elegí una comunidad…",
            "channel" => "Elegí un canal…",
            "bot" => "Elegí a CheleBot…",
            _ => "Elegí un miembro…"
        };
        box.ItemsSource = items.Cast<object>().Prepend(label).ToArray();
        box.SelectedIndex = 0;
        box.Visibility = items.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        box.ToolTip = "Seleccioná un resultado de Gromi";
    }

    private void RefreshChoices()
    {
        Fill(ChannelList, "channel");
        Fill(MemberList, "person");
        Fill(BotList, "bot");
        Render();
    }

    private void ClearScope()
    {
        if (allowed.Count + links.Count > 0) Notice.Text = "Al cambiar de comunidad se quitan los vínculos de esta edición. Cancelá para conservar los anteriores.";
        allowed.Clear();
        links.Clear();
        MemberKey.Clear();
        Channel.Clear();
        BotKey.Clear();
        Off.IsChecked = true;
    }

    private void PickServer(object sender, SelectionChangedEventArgs e)
    {
        if (SavedHosts.SelectedItem is GromiServer server) Host.Text = server.Address;
    }

    private void HostChanged(object sender, TextChangedEventArgs e)
    {
        if (!editing) return;
        var host = Host.Text.Trim();
        if (previousHost == host) return;
        if (SavedHosts.SelectedItem is GromiServer selected && selected.Address != host) SavedHosts.SelectedIndex = 0;
        if (previousHost.Length != 0 && (Guild.Text.Length > 0 || links.Count > 0 || allowed.Count > 0 || BotKey.Text.Length > 0))
        {
            ClearScope();
            Guild.Clear();
        }
        previousHost = host;
        ApplyDirectory([]);
    }

    private void GuildChanged(object sender, TextChangedEventArgs e)
    {
        if (!editing) return;
        var guild = Guild.Text.Trim().ToLowerInvariant();
        if (guild == previousGuild) return;
        if (previousGuild.Length != 0 && (Channel.Text.Length > 0 || links.Count > 0 || allowed.Count > 0 || BotKey.Text.Length > 0))
            ClearScope();
        previousGuild = guild;
        RefreshChoices();
    }

    private void Picked(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedItem: ForjitaEntry item } box) return;
        var target = sender == GuildList ? Guild : sender == ChannelList ? Channel : sender == MemberList ? MemberKey : BotKey;
        if (target.Text != item.Key) target.Text = item.Key;
        box.SelectedIndex = 0;
    }

    private string Key => MemberKey.Text.Trim().ToLowerInvariant();
    private bool ValidMember()
    {
        if (ForjitaSettings.ValidKey(Key) && Key != BotKey.Text.Trim().ToLowerInvariant()) return true;
        Notice.Text = "Elegí un miembro o pegá su clave pública hexadecimal de 64 caracteres.";
        return false;
    }

    private void Link_Click(object sender, RoutedEventArgs e)
    {
        var name = Alias.Text.Trim();
        if (!ValidMember()) return;
        if (name.Length == 0 || links.Any(x => x.Alias.Equals(name, StringComparison.OrdinalIgnoreCase)))
        { Notice.Text = "Ingresá un alias de Warzone que no esté vinculado."; return; }
        links.Add(new(name, Key));
        Alias.Clear();
        Render();
        Notice.Text = "Vínculo agregado. Guardá para aplicarlo.";
    }

    private void Allow_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidMember()) return;
        if (!allowed.Contains(Key)) allowed.Add(Key);
        Render();
        Notice.Text = "Solicitante agregado. Guardá para aplicarlo.";
    }

    private void Render()
    {
        Links.Children.Clear();
        Allowed.Children.Clear();
        void Row(StackPanel parent, string prefix, string key, Action remove)
        {
            var name = directory.FirstOrDefault(x => x.Guild == Guild.Text.Trim() && x.Kind == "person" && x.Key == key)?.Name;
            var label = name == null ? key : $"{name} · {key[..6]}…{key[^6..]}";
            var panel = new DockPanel { Margin = new Thickness(0,3,0,3) };
            var button = new Button { Content = "Quitar", Padding = new Thickness(10,6,10,6), Margin = new Thickness(6,0,0,0) };
            button.Click += (_, _) => { remove(); Render(); Notice.Text = "Guardá para aplicar los cambios."; };
            DockPanel.SetDock(button, Dock.Right);
            panel.Children.Add(button);
            panel.Children.Add(new TextBlock { Text = prefix + label, ToolTip = key, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            parent.Children.Add(panel);
        }
        foreach (var link in links) Row(Links, link.Alias + "  →  ", link.Key, () => links.Remove(link));
        foreach (var key in allowed) Row(Allowed, "", key, () => allowed.Remove(key));
        if (links.Count == 0) Links.Children.Add(new TextBlock { Text = "Sin vínculos", Foreground = Brushes.Silver });
        if (allowed.Count == 0) Allowed.Children.Add(new TextBlock { Text = "Nadie autorizado", Foreground = Brushes.Silver });
    }

    private ForjitaSettings ReadSettings() => new(Host.Text.Trim(), Guild.Text.Trim().ToLowerInvariant(),
        Channel.Text.Trim().ToLowerInvariant(), BotKey.Text.Trim().ToLowerInvariant(),
        new(CommandId.Text.Trim(), Game.Text.Trim(), Cod.Text.Trim(), Members.Text.Trim()),
        [..allowed], [..links], Live.IsChecked == true, Off.IsChecked != true);

    internal static void CheckEditor(AppPaths data)
    {
        var guild = Guid.NewGuid().ToString();
        var channel = Guid.NewGuid().ToString();
        var key = new string('b', 64);
        var known = new GromiServer("quic://fixture", "Prueba", true);
        var window = new ForjitaWindow(data, true, [known]);
        try
        {
            if (window.Host.Text != known.Address || window.Off.IsChecked != true)
                throw new InvalidDataException("La detección debe completar la dirección sin iniciar la conexión.");
            window.ApplyDirectory([new("guild", guild, guild, "Comunidad"), new("channel", guild, channel, "Chat"),
                new("bot", guild, new string('a', 64), "Bot"), new("person", guild, key, "Player"),
                new("person", Guid.NewGuid().ToString(), new string('c', 64), "Other")]);
            window.GuildList.SelectedIndex = 1;
            window.ChannelList.SelectedIndex = 1;
            window.BotList.SelectedIndex = 1;
            window.Page(window.PlayersTab);
            window.MemberList.SelectedIndex = 1;
            window.Alias.Text = "[TAG] Uno";
            window.Link_Click(window, new());
            if (window.allowed.Count != 0 || window.MemberList.Items.Count != 2)
                throw new InvalidDataException("Se mezclaron permisos o comunidades.");
            window.Allow_Click(window, new());
            window.Dry.IsChecked = true;
            window.ReadSettings().Save(data);
        }
        finally { window.Close(); }
        var reopened = new ForjitaWindow(data, true, [known with { Address = "quic://other" }]);
        try
        {
            var config = reopened.ReadSettings();
            if (config.Host != known.Address || !config.Enabled || config.Live || config.Guild != guild || config.Channel != channel ||
                config.Players.Single() != new WarzoneLink("[TAG] Uno", key) || config.Callers.Single() != key)
                throw new InvalidDataException("No se conservaron los vínculos de Forjita.");
            reopened.Page(reopened.CommandTab);
            reopened.CommandId.Text = "fixture";
            reopened.Game.Text = "j";
            reopened.Cod.Text = "w";
            reopened.Members.Text = "p";
            reopened.Live.IsChecked = true;
            var live = reopened.ReadSettings();
            live.Validate();
            if (!live.Live) throw new InvalidDataException("Falta el modo automático.");
            reopened.Guild.Text = Guid.NewGuid().ToString();
            var switched = reopened.ReadSettings();
            if (switched.Live || switched.Enabled || switched.Players.Length != 0 || switched.Callers.Length != 0)
                throw new InvalidDataException("La nueva comunidad heredó vínculos.");
        }
        finally { reopened.Close(); }
    }

    private async void Save_Click(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var config = ReadSettings();
        config.Validate();
        if (config.Live && MessageBox.Show(this,
            $"Forjita podrá enviar Lechear a CheleBot y modificar el ranking real. Hay {links.Count} vínculos y {allowed.Count} solicitantes. ¿Activar el envío?",
            "Lecheo automático", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (config.Enabled) await IdentifyAsync();
        if (closed.IsCancellationRequested) return;
        config.Save(paths);
        DialogResult = true;
    });
}
