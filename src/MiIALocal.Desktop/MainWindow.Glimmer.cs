using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private static readonly bool BundledGlimmer = File.Exists(GlimmerProfile.BundledBinary);

    private void SyncInstalledGlimmer()
    {
        if (settings.EngineMode == EngineMode.Glimmer)
        {
            runtime.Glimmer = GlimmerProfile.Installed(paths, settings);
            runtime.Candidate = null;
        }
        else if (runtime.Glimmer?.Binary == GlimmerProfile.BundledBinary)
            runtime.Glimmer = null;
    }
#if FORJA_DEVELOPMENT
    private bool preferGlimmer;

    private void SelectLocalDefault()
    {
        if (BundledGlimmer || !IsLoaded || busy || closing || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error)
            || lightChat != null || lightStart != null) return;
        var supported = settings.Mode == AppMode.Programming && BasaltCandidate.Supports(settings, hardware?.SelectedGpu);
        var glimmer = supported && GlimmerAvailable() && (runtime.Glimmer != null || preferGlimmer && settings.UseRecommendedEngine);
        var candidate = supported && !glimmer && runtime.Candidate != null && OptimizedBasalt.Available;
        if (glimmer == (runtime.Glimmer != null) && candidate == (runtime.Candidate != null)) return;
        runtime.Glimmer = glimmer ? OptimizedGlimmer : null;
        runtime.Candidate = candidate ? OptimizedBasalt : null;
        ApplyModeToUi();
        UpdateContextDetail();
    }

    private static readonly string GlimmerArtifacts = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "../../../../../../artifacts"));
    private static readonly GlimmerProfile OptimizedGlimmer = new(GlimmerArtifacts);
    private static readonly BasaltCandidate OptimizedBasalt = new(GlimmerArtifacts);
    private static readonly string GlimmerExe = OptimizedGlimmer.Binary;
    private static readonly string GlimmerPack = OptimizedGlimmer.Pack;

    private bool GlimmerAvailable() =>
        hardware?.SelectedGpu is { IsRtx50: true, HasRequiredMemory: true } gpu &&
        !string.IsNullOrWhiteSpace(gpu.Uuid) && File.Exists(GlimmerExe) && File.Exists(GlimmerPack);

    private void RefreshGlimmer(bool available)
    {
        var supported = settings.Mode == AppMode.Programming && BasaltCandidate.Supports(settings, hardware?.SelectedGpu);
        var hasGlimmer = GlimmerAvailable();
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
        GlimmerPanel.Visibility = hasGlimmer && AdvancedModels.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GlimmerLaunch.IsEnabled = GlimmerContext.IsEnabled = available && lightChat == null && lightStart == null;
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
    private void RefreshGlimmer(bool available)
    {
        if (available && runtime.Glimmer != null) StartButton.Content = "Iniciar Glimmer";
        else if (available && settings.EngineMode == EngineMode.Basalt) StartButton.Content = "Iniciar Qwen4";
    }
    private void GlimmerLaunch_Click(object sender, RoutedEventArgs e) { }
#endif
}
