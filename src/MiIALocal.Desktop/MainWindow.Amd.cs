using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private TextBlock? amdResources;
    private TextBlock? amdNotice;

    private void ConfigureAmdHome()
    {
        Title = "Forja 50 AMD · Experimental";
        foreach (UIElement item in WindowSurface.Children)
            if (item != DeskBar && item is not Popup) item.Visibility = Visibility.Collapsed;
        foreach (UIElement item in DeskBar.Children)
            if (item != AssistantButton && item != GromiButton &&
                item is not Button { Tag: "close" or "maximize" or "minimize" })
                item.Visibility = Visibility.Collapsed;
        GromiShare.Visibility = GromiShareHint.Visibility = Visibility.Collapsed;
        ((ComboBoxItem)AssistantDevice.Items[0]).Content = "Automático · Vulkan según VRAM y CPU al jugar";
        GromiGpu.Content = "Permitir Vulkan fuera del juego";
        var panel = new StackPanel { MaxWidth = 760, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(48) };
        Grid.SetColumnSpan(panel, 2);
        WindowSurface.Children.Add(panel);
        TextBlock Text(string value, double size, string color) => new()
        {
            Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
            Foreground = (Brush)new BrushConverter().ConvertFromString(color)!
        };
        panel.Children.Add(Text("FORJA 50   /   AMD EXPERIMENTAL     ·     " + ReleaseProfile.Version, 13, "#72DFC1"));
        panel.Children.Add(Text("Asistente y chat local", 32, "#FAF8FC"));
        amdResources = Text("Buscando una Radeon compatible…", 15, "#C5BFCC");
        panel.Children.Add(amdResources);
        void Card(string label, string description, RoutedEventHandler action)
        {
            var content = new StackPanel();
            content.Children.Add(Text(label + "   ›", 19, "#FAF8FC"));
            content.Children.Add(Text(description, 14, "#C5BFCC"));
            var button = new Button { Content = content, Padding = new Thickness(22,18,22,8),
                Margin = new Thickness(0,6,0,6), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Color.FromRgb(48,45,52)), BorderThickness = new Thickness(0) };
            button.Click += action;
            panel.Children.Add(button);
        }
        Card("Asistente · Ajax", "Abrí el mini chat, configurá tu avatar y elegí cómo repartir el modelo entre RAM y VRAM.", AssistantMenu_Click);
        Card("Gromi", "Configurá el chat adaptativo y la lectura de imágenes. El chat de texto pasa a CPU al detectar un juego.", GromiMenu_Click);
        amdNotice = Text("Los modelos se descargan al iniciar cada servicio. Esta edición no incluye programación ni generación de imágenes.", 14, "#B5AEBE");
        panel.Children.Add(amdNotice);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var check = new Button { Content = "Buscar actualizaciones", Padding = new Thickness(14,8,14,8) };
        check.Click += Update_Click;
        actions.Children.Add(check);
        ((Panel)UpdateBadge.Parent).Children.Remove(UpdateBadge);
        actions.Children.Add(UpdateBadge);
        panel.Children.Add(actions);
        var progress = new TextBlock { Margin = new Thickness(0,12,0,0), TextWrapping = TextWrapping.Wrap };
        progress.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Text") { Source = StatusLabel });
        panel.Children.Add(progress);
        StatusLabel.Text = "";
        RefreshControls();
    }

    private async Task LoadAmdAsync()
    {
        await RefreshAmdAsync();
        if (closing) return;
        if (App.Argument("--smoke-amd") is { } report && App.Argument("--data-root") != null)
        {
            UpdateLayout();
            var ok = GromiButton.IsVisible && AssistantButton.IsVisible && !StartButton.IsVisible && !ChatHost.IsVisible;
            AssistantMenu_Click(AssistantButton, new());
            ok &= AssistantMenu.IsOpen && AssistantAction.IsEnabled == (hardware is { Problem: null });
            AssistantMenu.IsOpen = false;
            GromiMenu_Click(GromiButton, new());
            ok &= GromiMenu.IsOpen && !GromiShare.IsVisible && GromiAction.IsEnabled == (hardware is { Problem: null });
            GromiMenu.IsOpen = false;
            AppPaths.AtomicWrite(report, ok ? "PASS" : "FAIL");
            exiting = true;
            Close();
            return;
        }
        updateTimer.Tick += async (_, _) => await CheckForUpdatesInBackgroundAsync();
        updateTimer.Start();
        _ = CheckForUpdatesInBackgroundAsync();
    }

    private async Task RefreshAmdAsync()
    {
        if (readingMemory || closing || exiting || amdResources == null) return;
        readingMemory = true;
        try
        {
            hardware = await HardwareDetector.DetectAsync(memoryLifetime.Token);
            if (closing) return;
            if (hardware.Problem is string problem) amdResources.Text = problem;
            else if (hardware.SelectedGpu is { } card)
            {
                var free = card.FreeMiB > 0 ? $"{card.FreeMiB:N0} MiB de VRAM libres" : "Sin margen de VRAM confirmado · CPU";
                amdResources.Text = $"{card.Name}   ·   {free}   ·   {hardware.AvailableRamMiB:N0} MiB de RAM libres";
                AdjustAssistantMemory(card.Index, card.FreeMiB);
            }
        }
        catch (OperationCanceledException) when (memoryLifetime.IsCancellationRequested) { return; }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.COMException)
        { hardware = null; amdResources.Text = ex.Message; }
        finally { readingMemory = false; }
        RefreshControls();
        if (AssistantMenu.IsOpen) UpdateAssistant();
    }
}
