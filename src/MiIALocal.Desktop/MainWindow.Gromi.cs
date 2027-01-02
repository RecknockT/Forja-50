using System.Windows;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private GromiLight? lightChat;
    private CancellationTokenSource? lightStart;
    private Task lightPending = Task.CompletedTask;
    private bool changingGromi;
    private string lightProgress = "";

    private void CheckGromiPanel()
    {
        if (!GromiButton.IsVisible || GromiButton.ActualWidth < 52 ||
            GromiButton.TranslatePoint(new Point(), DeskBar).X < HelpButton.TranslatePoint(new Point(HelpButton.ActualWidth, 0), DeskBar).X)
            throw new InvalidDataException("El menú Gromi debe aparecer después de Ayuda.");
        GromiButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if (!GromiMenu.IsOpen || !GromiAction.IsEnabled || GromiShare.IsEnabled || GromiMenu.PlacementTarget != GromiButton)
            throw new InvalidDataException("El chat adaptativo debe estar disponible sin iniciar la IA principal.");
        if (!ForjitaAction.IsEnabled) throw new InvalidDataException("Falta la configuración de Forjita.");
        ForjitaWindow.CheckEditor(new AppPaths(System.IO.Path.Combine(paths.Root, "fixture-" + Guid.NewGuid().ToString("N"))));
        var gpu = settings.GromiAllowGpu;
        var gameGpu = settings.GromiGameVisionGpu;
        var vision = settings.GromiVisionEnabled;
        GromiGpu.IsChecked = !gpu;
        GromiGameGpu.IsChecked = !gameGpu;
        GromiVision.IsChecked = !vision;
        GromiOption_Click(this, new());
        var saved = paths.LoadSettings();
        GromiGpu.IsChecked = gpu;
        GromiGameGpu.IsChecked = gameGpu;
        GromiVision.IsChecked = vision;
        GromiOption_Click(this, new());
        CloseGromiMenu(this, new());
        if (GromiMenu.IsOpen || saved.GromiAllowGpu == gpu || saved.GromiVisionEnabled == vision ||
            saved.GromiGameVisionGpu == gameGpu)
            throw new InvalidDataException("No se conservaron las preferencias de Gromi.");
    }

    private void GromiMenu_Click(object sender, RoutedEventArgs e)
    {
        try { ForjitaMode.Text = ForjitaSettings.Load(paths).Mode; }
        catch (Exception) { ForjitaMode.Text = "Revisar"; }
        RefreshGromi();
        GromiMenu.IsOpen = true;
        GromiAction.Focus();
    }

    private async void Forjita_Click(object sender, RoutedEventArgs e)
    {
        if (changingGromi || lightStart != null || closing) return;
        GromiMenu.IsOpen = false;
        changingGromi = true;
        try
        {
            var dialog = new ForjitaWindow(paths, settings.GromiVisionEnabled) { Owner = this };
            if (dialog.ShowDialog() == true && lightChat is { } active)
                await active.ReloadForjitaAsync();
        }
        catch (Exception ex)
        {
            LogError(ex);
            if (!closing) MessageBox.Show(this, "No se pudo aplicar la configuración de Forjita. Revisá Diagnóstico.", "Gromi");
        }
        finally { changingGromi = false; RefreshGromi(); }
    }

    private void CloseGromiMenu(object sender, RoutedEventArgs e)
    {
        GromiMenu.IsOpen = false;
        GromiButton.Focus();
    }

    private void GromiMenu_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        e.Handled = true;
        CloseGromiMenu(sender, e);
    }

    private void RefreshGromi()
    {
        if (lightChat?.Recovering == true) personal?.Incident("Gromi");
        var sharing = runtime.SharingWithGromi;
        var light = lightChat != null || lightStart != null;
        var available = !closing && !busy && !changingGromi;
        GromiButton.Content = sharing || light ? "Gromi ● ▾" : "Gromi ▾";
        GromiState.Text = changingGromi ? "Actualizando conexión…" : sharing ? "IA principal compartida" :
            lightStart != null ? lightProgress : lightChat?.Status ?? "Desconectado";
        GromiGpu.IsChecked = settings.GromiAllowGpu;
        GromiVision.IsChecked = settings.GromiVisionEnabled;
        GromiGameGpu.IsChecked = settings.GromiGameVisionGpu;
        GromiGameGpu.IsEnabled = settings.GromiVisionEnabled && !light && !changingGromi && !closing;
        GromiGpu.IsEnabled = GromiVision.IsEnabled = !light && !changingGromi && !closing;
        GromiAction.Content = lightStart != null ? "Cancelar inicio" : light ? "Detener chat adaptativo" : "Iniciar chat adaptativo";
        GromiAction.IsEnabled = !sharing && (available && (!AmdEdition.Enabled || hardware is { Problem: null }) || light && !changingGromi && !closing);
        ForjitaAction.IsEnabled = lightStart == null && !changingGromi && !closing;
        GromiShare.Content = sharing ? "Dejar de compartir" : "Compartir IA principal";
        GromiShare.IsEnabled = available && runtime.State == RuntimeState.Ready && !light;
        GromiShareHint.Text = light ? "Detené el chat adaptativo para cambiar las opciones o compartir la IA principal." :
            sharing ? "Dejá de compartir para iniciar el chat adaptativo." :
            runtime.State == RuntimeState.Ready ? "Compartí el modelo activo hasta detener la IA. Solo se permite conversar." :
            "Para compartir el modelo principal, primero iniciá la IA. El chat adaptativo funciona por separado.";
    }

    private void GromiOption_Click(object sender, RoutedEventArgs e)
    {
        var previous = (settings.GromiAllowGpu, settings.GromiVisionEnabled, settings.GromiGameVisionGpu);
        settings.GromiAllowGpu = GromiGpu.IsChecked == true;
        settings.GromiVisionEnabled = GromiVision.IsChecked == true;
        settings.GromiGameVisionGpu = GromiGameGpu.IsChecked == true;
        GromiGameGpu.IsEnabled = settings.GromiVisionEnabled;
        try { paths.SaveSettings(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (settings.GromiAllowGpu, settings.GromiVisionEnabled, settings.GromiGameVisionGpu) = previous;
            RefreshGromi();
            MessageBox.Show(this, "No se pudieron guardar las preferencias de Gromi.", "Gromi");
        }
    }

    private async void GromiShare_Click(object sender, RoutedEventArgs e)
    {
        if (!GromiShare.IsEnabled || changingGromi) return;
        changingGromi = true;
        RefreshGromi();
        try { await runtime.ShareWithGromiAsync(!runtime.SharingWithGromi); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "No se pudo compartir el modelo. Revisá si otra instancia de Forja ya lo comparte.", "Gromi");
        }
        finally { changingGromi = false; RefreshControls(); }
    }

    private async void GromiAction_Click(object sender, RoutedEventArgs e)
    {
        var vision = settings.GromiVisionEnabled;
        if (changingGromi) return;
        if (closing || runtime.SharingWithGromi) return;
        if (lightChat != null || lightStart != null)
        {
            changingGromi = true;
            RefreshGromi();
            try { await StopLightChatAsync(); }
            finally { changingGromi = false; RefreshGromi(); }
            return;
        }
        if (busy) return;
        if ((vision || GromiLight.NeedsDownload(paths, settings)) && MessageBox.Show(this,
            (vision ? "La visión agrega una descarga inicial de 1,93 GB. Las imágenes adjuntas al mensaje dirigido al agente se procesan localmente" + (AmdEdition.Enabled ? " con Vulkan o CPU. " : " en CPU. ") : "") +
            "Forja usa Qwen3 1,7B en CPU al jugar y Qwen3 4B fuera del juego. Descarga los componentes al necesitarlos (hasta 4,31 GB para texto). " +
            "Al detectar un juego se limita cada motor de Gromi al 1,8 % de la CPU total. " +
            "En Gromi elegí Forja 50. El canal local está disponible para aplicaciones de tu usuario de Windows. " +
            "Para jugar, dejá la IA principal apagada. ¿Querés continuar?",
            "Chat adaptativo de Gromi", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        lightPending = StartLightChatAsync(vision);
        await lightPending;
    }

    private async Task StartLightChatAsync(bool vision)
    {
        using var source = new CancellationTokenSource();
        lightStart = source;
        lightProgress = "Preparando Gromi…";
        RefreshControls();
        try
        {
            var progress = new Progress<PreparationProgress>(p =>
            {
                if (lightStart != source) return;
                lightProgress = p.Stage + (p.Percentage is double value ? $" · {value:F0} %" : "");
                RefreshGromi();
            });
            lightChat = await GromiLight.StartAsync(paths, settings, http, progress, source.Token, vision);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (InsufficientMemoryException ex)
        {
            if (!closing) MessageBox.Show(this, ex.Message, "Gromi");
        }
        catch (Exception ex)
        {
            LogError(ex);
            if (!closing) MessageBox.Show(this, "No se pudo iniciar el chat ligero. Revisá Diagnóstico y comprobá que otra instancia no esté compartiendo con Gromi.", "Gromi");
        }
        finally
        {
            lightStart = null;
            if (!closing) RefreshControls();
        }
    }

    private async Task StopLightChatAsync()
    {
        lightStart?.Cancel();
        await lightPending;
        if (lightChat is not { } active) return;
        lightChat = null;
        try { await active.DisposeAsync(); }
        catch (Exception ex) { LogError(ex); }
        if (!closing && !AmdEdition.Enabled) await RefreshMemoryAsync();
        if (!closing) RefreshControls();
    }
}
