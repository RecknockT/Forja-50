using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
#if FORJA_DEVELOPMENT
    private bool preferGlimmer;
    private bool selectingDefault;

    private void SelectLocalDefault()
    {
        if (!IsLoaded || busy || closing || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error)
            || lightChat != null || lightStart != null) return;
        var supported = settings.Mode == AppMode.Programming && BasaltCandidate.Supports(settings, hardware?.SelectedGpu);
        var index = LocalEngine.SelectedIndex;
        if (!supported || index == 1 && !OptimizedBasalt.Available || index == 2 && !GlimmerAvailable())
            index = 0;
        else if (preferGlimmer && settings.UseRecommendedEngine && GlimmerAvailable())
            index = 2;
        if (index == LocalEngine.SelectedIndex) return;
        selectingDefault = true;
        try { LocalEngine.SelectedIndex = index; }
        finally { selectingDefault = false; }
    }

    private static readonly string GlimmerArtifacts = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "../../../../../../artifacts"));
    private static readonly GlimmerProfile OptimizedGlimmer = new(GlimmerArtifacts);
    private static readonly BasaltCandidate OptimizedBasalt = new(GlimmerArtifacts);
    private static readonly string GlimmerExe = OptimizedGlimmer.Binary;
    private static readonly string GlimmerPack = OptimizedGlimmer.Pack;

    private bool GlimmerAvailable() =>
        hardware?.SelectedGpu is { IsRtx3090: false, IsSupported: true, HasRequiredMemory: true } gpu &&
        !string.IsNullOrWhiteSpace(gpu.Uuid) && File.Exists(GlimmerExe) && File.Exists(GlimmerPack);

    private void RefreshGlimmer(bool available)
    {
        var supported = settings.Mode == AppMode.Programming && BasaltCandidate.Supports(settings, hardware?.SelectedGpu);
        var hasBasalt = OptimizedBasalt.Available;
        var hasGlimmer = GlimmerAvailable();
        CandidateChoice.IsEnabled = hasBasalt;
        GlimmerChoice.IsEnabled = hasGlimmer;
        LocalEnginePanel.Visibility = supported && (hasBasalt || hasGlimmer)
            ? Visibility.Visible : Visibility.Collapsed;
        LocalEngine.IsEnabled = available && lightChat == null && lightStart == null;
        if (available && supported && (hasGlimmer || runtime.Candidate != null))
            StartButton.Content = runtime.Glimmer != null ? "Iniciar Glimmer" :
                runtime.Candidate != null ? "Iniciar Qwen4 · 0.12" : "Iniciar Qwen4";
        if (runtime.Glimmer != null)
        {
            ModelFolderButton.IsEnabled = ImportButton.IsEnabled = false;
            MemoryTest.IsEnabled = false;
            MemoryTest.ToolTip = "Esta prueba está disponible con Qwen4.";
            ReasoningPanel.Visibility = Visibility.Collapsed;
        }
        GlimmerPanel.Visibility = GlimmerAvailable() ? Visibility.Visible : Visibility.Collapsed;
        GlimmerLaunch.IsEnabled = GlimmerContext.IsEnabled = available && lightChat == null && lightStart == null;
    }

    private void LocalEngine_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (runtime == null || !IsLoaded) return;
        if (!selectingDefault) preferGlimmer = false;
        runtime.Candidate = LocalEngine.SelectedIndex == 1 ? OptimizedBasalt : null;
        runtime.Glimmer = LocalEngine.SelectedIndex == 2 ? OptimizedGlimmer : null;
        StandardChoice.Content = runtime.Glimmer != null ? "Glimmer 1.5 · Alto · RTX 50" :
            "Qwen4 original · Basalt NVFP4 + DFlash 2 · RTX 50";
        ApplyModeToUi();
        UpdateContextDetail();
        if (!selectingDefault) RefreshControls();
    }

    private async void GlimmerLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (!GlimmerLaunch.IsEnabled || !GlimmerAvailable() || hardware?.SelectedGpu is not { } gpu ||
            GlimmerContext.SelectedItem is not ComboBoxItem { Tag: string size } ||
            size is not ("96K" or "128K" or "192K" or "256K" or "auto")) return;
        await RunOperationAsync(async ct =>
        {
            var memory = await HardwareDetector.ReadMemoryAsync(gpu.Index, ct);
            if (memory.FreeMiB < GlimmerProfile.MinimumFreeMiB)
                throw new InvalidOperationException("Liberá al menos 14.600 MiB de VRAM para abrir Glimmer.");
            var start = new ProcessStartInfo(GlimmerExe)
            {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(GlimmerExe)!,
                ArgumentList = { GlimmerPack, "--ctx", size, "--reasoning-effort", "high", "--hide-reasoning" }
            };
            start.Environment["CUDA_VISIBLE_DEVICES"] = gpu.Uuid;
            start.Environment["PATH"] = paths.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
            ct.ThrowIfCancellationRequested();
            using var chat = Process.Start(start) ?? throw new InvalidOperationException("No se pudo abrir Glimmer.");
            StatusLabel.Text = "Glimmer abierto en consola. Escribí /exit para cerrar.";
            try { await chat.WaitForExitAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                try { if (!chat.HasExited) chat.Kill(); }
                catch (InvalidOperationException) { }
                await chat.WaitForExitAsync();
                StatusLabel.Text = "Glimmer detenido.";
                return;
            }
            StatusLabel.Text = chat.ExitCode == 0 ? "Glimmer cerrado." : $"Glimmer terminó con código {chat.ExitCode}.";
        });
    }
#else
    private void LocalEngine_Changed(object sender, SelectionChangedEventArgs e) { }
    private void RefreshGlimmer(bool available) { }
    private void GlimmerLaunch_Click(object sender, RoutedEventArgs e) { }
#endif
}
