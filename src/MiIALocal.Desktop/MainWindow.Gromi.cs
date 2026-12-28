using System.Windows;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private GromiLight? lightChat;
    private CancellationTokenSource? lightStart;
    private Task lightPending = Task.CompletedTask;
    private string GromiLightLabel => lightStart != null ? "Cancelar inicio de Gromi" :
        lightChat != null ? "Detener chat de Gromi" : "Iniciar chat adaptativo de Gromi";

    private void LightStatus_Click(object sender, RoutedEventArgs e) => ToggleLightChat();

    private void ToggleLightChat() => ToggleLightChat(false);

    private async void ToggleLightChat(bool vision)
    {
        if (closing || runtime.SharingWithGromi) return;
        if (lightChat != null || lightStart != null)
        {
            await StopLightChatAsync();
            return;
        }
        if (busy) return;
        if ((vision || GromiLight.NeedsDownload(paths, settings)) && MessageBox.Show(this,
            (vision ? "La visión agrega una descarga inicial de 1,93 GB. Las imágenes adjuntas al mensaje dirigido al agente se procesan localmente en CPU. " : "") +
            "Forja usa Qwen3 1,7B en CPU al jugar y Qwen3 4B fuera del juego. Descarga los componentes al necesitarlos (hasta 4,31 GB para texto). " +
            "PresentMon mide los FPS del juego localmente para ajustar la CPU. El objetivo del 5 % depende de la escena. " +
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
        LightStatus.Visibility = Visibility.Visible;
        LightStatus.Content = "Preparando Gromi…";
        LightStatus.ToolTip = "Hacé clic para cancelar";
        RefreshControls();
        try
        {
            var progress = new Progress<PreparationProgress>(p =>
            {
                if (lightStart != source) return;
                LightStatus.Content = p.Percentage is double value ? $"Gromi · {value:F0} %" : "Preparando Gromi…";
                LightStatus.ToolTip = p.Stage + " · Hacé clic para cancelar";
            });
            lightChat = await GromiLight.StartAsync(paths, settings, http, progress, source.Token, vision);
            LightStatus.Content = $"Gromi · {lightChat.Status} ×";
            LightStatus.ToolTip = "Chat adaptativo activo. Elegí Forja 50 en Gromi. Hacé clic para detenerlo.";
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
            if (lightChat == null) LightStatus.Visibility = Visibility.Collapsed;
            if (!closing) RefreshControls();
        }
    }

    private async Task StopLightChatAsync()
    {
        lightStart?.Cancel();
        await lightPending;
        if (lightChat is not { } active) return;
        lightChat = null;
        LightStatus.Visibility = Visibility.Collapsed;
        try { await active.DisposeAsync(); }
        catch (Exception ex) { LogError(ex); }
        if (!closing) RefreshControls();
    }
}
