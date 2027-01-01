using System.Windows;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private enum ModelId { Glimmer, Fast, Uncensored, Qwen, Swift, Inkling, Candidate }
    private sealed record ModelOption(ModelId Id, string Label);

    private ModelId CurrentModel => settings.EngineMode switch
    {
        EngineMode.Glimmer => ModelId.Glimmer,
        EngineMode.Basalt when settings.UseUncensored => ModelId.Uncensored,
        EngineMode.Basalt when runtime?.Glimmer != null => ModelId.Glimmer,
        EngineMode.Basalt when runtime?.Candidate != null => ModelId.Candidate,
        EngineMode.Basalt => ModelId.Fast,
        EngineMode.Qwen4 => ModelId.Qwen,
        EngineMode.Inkling => ModelId.Inkling,
        _ => ModelId.Swift
    };

    private IEnumerable<ModelOption> ModelOptions()
    {
        if (hardware?.SelectedGpu is not { } gpu) yield break;
        if (gpu.IsRtx4080)
        {
            yield return new(ModelId.Fast, "Qwen4 · Alto · 96K · Recomendado");
            yield return new(ModelId.Swift, "Qwen Swift · Respaldo");
            yield return new(ModelId.Qwen, "Qwen4 · llama.cpp · Alternativo");
            yield break;
        }
        if (gpu.IsRtx3090)
        {
            yield return new(ModelId.Qwen, "Qwen4 · Recomendado");
            yield return new(ModelId.Swift, "Qwen Swift · Alternativo");
            yield break;
        }
        var localContext = settings.EngineMode != EngineMode.Basalt || !BasaltProfile.Expanded(settings.ContextTokens);
        var glimmer = BundledGlimmer && !string.IsNullOrWhiteSpace(gpu.Uuid);
        var candidate = false;
#if FORJA_DEVELOPMENT
        glimmer |= localContext && GlimmerAvailable();
        candidate = localContext && OptimizedBasalt.Available;
#endif
        if (glimmer) yield return new(ModelId.Glimmer, "Glimmer 1.5 · Alto · Recomendado");
        yield return new(ModelId.Fast, glimmer ? "Qwen4 · Rápido" : "Qwen4 · Recomendado");
        // Un perfil avanzado activo sigue visible al cerrar la lista de alternativas.
        bool Show(ModelId id) => AdvancedModels.IsChecked == true || CurrentModel == id;
        if (Show(ModelId.Uncensored)) yield return new(ModelId.Uncensored, "Qwen4 Uncensored · Opcional");
        if (Show(ModelId.Qwen)) yield return new(ModelId.Qwen, "Qwen4 · llama.cpp · Respaldo");
        // Conservar perfiles previos e importaciones sin ofrecer una descarga nueva.
        if (Show(ModelId.Inkling) && (CurrentModel == ModelId.Inkling ||
            !string.IsNullOrWhiteSpace(settings.ImportedInklingModel) ||
            File.Exists(Path.Combine(paths.ModelDirectoryPath(settings), InklingProfile.Model.FileName)) ||
            File.Exists(paths.InklingDraftPath(settings))))
            yield return new(ModelId.Inkling, "Inkling 2 Mini · Compatibilidad");
        if (Show(ModelId.Swift)) yield return new(ModelId.Swift, "Qwen Swift · Compatibilidad");
        if (candidate && Show(ModelId.Candidate)) yield return new(ModelId.Candidate, "Qwen4 · Basalt 0.12 · Experimental");
    }

    private void RefreshModelChoices()
    {
        var guard = populatingMode;
        populatingMode = true;
        try
        {
            var options = ModelOptions().ToArray();
            if (!ModeChoice.Items.Cast<ModelOption>().SequenceEqual(options)) ModeChoice.ItemsSource = options;
            ModeChoice.SelectedValue = options.Length == 0 ? null : CurrentModel;
            ModeChoice.Visibility = options.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            AdvancedModels.Visibility = hardware?.SelectedGpu is { IsRtx50: true } ? Visibility.Visible : Visibility.Collapsed;
            if (options.Length == 0) ModeHint.Text = hardware?.Problem ?? "Detectando la placa de video…";
        }
        finally { populatingMode = guard; }
    }

    private void AdvancedModels_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) RefreshControls();
    }
}
