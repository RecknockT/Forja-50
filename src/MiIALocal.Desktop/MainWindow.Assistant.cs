using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private sealed record Companion(string Name = "Forjita", int Size = 1, AjaxMode Mode = AjaxMode.Automatic, bool Custom = false, bool Gif = false, bool Web = false, bool Vision = true);
    private AssistantMotion? motion;
    private AssistantPortrait? customPortrait;
    private Companion companion = new();
    private string CompanionFolder => Path.Combine(paths.Root, "assistant");
    private string CompanionFile => Path.Combine(CompanionFolder, "preferences.json");
    private string PortraitFile(bool gif) => Path.Combine(CompanionFolder, gif ? "portrait.gif" : "portrait.png");
    private Window? mascot;
    private Image? sprite;
    private AssistantChat? mini;
    private AjaxAssistant? ajax;
    private CancellationTokenSource? ajaxStart;
    private Task pendingAjax = Task.CompletedTask;
    private bool loadingAssistant, stoppingAjax;
    private string assistantNote = "";

    private void AssistantMenu_Click(object sender, RoutedEventArgs e)
    {
        if (closing) return;
        loadingAssistant = true;
        try
        {
            if (mascot == null)
            {
                if (File.Exists(CompanionFile))
                {
                    try { companion = JsonSerializer.Deserialize<Companion>(File.ReadAllText(CompanionFile)) ?? new(); }
                    catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { LogError(ex); }
                }
                companion = companion with { Mode = Enum.IsDefined(companion.Mode) ? companion.Mode : AjaxMode.Automatic, Size = Math.Clamp(companion.Size, 0, 2), Name = CleanName(companion.Name) };
                CreateCompanion();
                Closed += (_, _) => { mascot?.Close(); mini?.Close(); };
            }
            AssistantName.Text = companion.Name;
            AssistantSize.SelectedIndex = companion.Size;
            AssistantDevice.SelectedIndex = (int)companion.Mode;
            AssistantWeb.IsChecked = companion.Web;
            AssistantVision.IsChecked = companion.Vision;
            PaintCompanion();
            UpdateAssistant();
            AssistantMenu.IsOpen = true;
            AssistantToggle.Focus();
        }
        finally { loadingAssistant = false; }
    }

    private static string CleanName(string? name) => string.IsNullOrWhiteSpace(name) ? "Forjita" : name.Trim()[..Math.Min(28, name.Trim().Length)];
    private void CreateCompanion()
    {
        sprite = new Image { Stretch = Stretch.Uniform, Cursor = Cursors.Hand, ToolTip = "Abrir o cerrar el mini chat · Arrastrar para mover" };
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
        motion = new AssistantMotion(sprite);
        var area = SystemParameters.WorkArea;
        var pet = mascot = new Window
        {
            Title = "Avatar de Forja", AllowsTransparency = true, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
            Background = Brushes.Transparent, Content = sprite, Left = area.Right - 154, Top = area.Bottom - 154
        };
        mini = new AssistantChat(() =>
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            AssistantMenu_Click(this, new());
        }, motion);
        AssistantPreview.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Source") { Source = sprite });
        mini.Portrait.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Source") { Source = sprite });
        AssistantScreens.Pixel origin = default;
        Point anchor = default;
        bool moved = false;
        sprite.MouseLeftButtonDown += (_, e) =>
        {
            if (!AssistantScreens.GetCursorPos(out origin)) return;
            var point = e.GetPosition(pet);
            anchor = new(point.X / pet.ActualWidth, point.Y / pet.ActualHeight);
            moved = false;
            sprite.CaptureMouse();
        };
        sprite.MouseMove += (_, e) =>
        {
            if (!sprite.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            if (!AssistantScreens.GetCursorPos(out var cursor)) return;
            if (!moved && Math.Abs(cursor.X - origin.X) < 5 && Math.Abs(cursor.Y - origin.Y) < 5) return;
            moved = true;
            AssistantScreens.Drag(pet, cursor, anchor, false);
            if (mini.IsVisible) AssistantScreens.Arrange(pet, mini, false);
        };
        sprite.MouseLeftButtonUp += (_, _) =>
        {
            if (!sprite.IsMouseCaptured) return;
            sprite.ReleaseMouseCapture();
            if (moved)
            {
                if (AssistantScreens.GetCursorPos(out var cursor)) AssistantScreens.Drag(pet, cursor, anchor, true);
                PositionMini();
                return;
            }
            motion.Jump();
            if (mini.IsVisible) mini.Hide(); else ShowMini();
        };
        sprite.MouseRightButtonUp += (_, _) => { mini.Hide(); pet.Hide(); };
        pet.IsVisibleChanged += (_, _) => { if (pet.IsVisible) PositionMini(); };
        pet.DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { if (!sprite.IsMouseCaptured) PositionMini(); });
        mini.DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { if (!sprite.IsMouseCaptured) PositionMini(); });
        pet.Closing += (_, e) => { if (!closing && !exiting) { e.Cancel = true; pet.Hide(); mini.Hide(); } };
        mini.Closing += (_, e) => { if (!closing && !exiting) { e.Cancel = true; mini.Hide(); } };
    }

    private void PaintCompanion()
    {
        if (mascot == null || sprite == null) return;
        if (companion.Custom && customPortrait == null)
        {
            try
            {
                customPortrait = AssistantPortrait.Decode(AssistantPortrait.Read(PortraitFile(companion.Gif)));
                motion!.Set(customPortrait);
            }
            catch (Exception ex) { LogError(ex); companion = companion with { Custom = false }; }
        }
        mascot.Width = mascot.Height = 82 + 32 * companion.Size;
        PositionMini();
    }

    private void PositionMini()
    {
        if (mini == null || mascot == null) return;
        AssistantScreens.Arrange(mascot, mini, true);
    }

    private void ShowMini()
    {
        motion?.Wake();
        mascot!.Show();
        new System.Windows.Interop.WindowInteropHelper(mini!).EnsureHandle();
        PositionMini();
        UpdateAssistant();
        mini!.Show(); PositionMini(); mini.Activate(); mini.Prompt.Focus();
    }

    private void AssistantSave(object sender, RoutedEventArgs e)
    {
        if (loadingAssistant || mascot == null) return;
        companion = companion with { Name = CleanName(AssistantName.Text), Size = Math.Clamp(AssistantSize.SelectedIndex, 0, 2),
            Mode = (AjaxMode)Math.Clamp(AssistantDevice.SelectedIndex, 0, 2), Web = AssistantWeb.IsChecked == true, Vision = AssistantVision.IsChecked == true };
        AssistantName.Text = companion.Name;
        try { AppPaths.AtomicWrite(CompanionFile, JsonSerializer.Serialize(companion)); }
        catch (Exception ex) { LogError(ex); assistantNote = "No se guardaron las preferencias."; }
        PaintCompanion();
        UpdateAssistant();
    }

    private void AssistantSize_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (loadingAssistant || mascot == null) return;
        if (sender == AssistantDevice) assistantNote = "";
        AssistantSave(sender, e);
    }
    private void AssistantReset_Click(object sender, RoutedEventArgs e)
    {
        customPortrait = null;
        motion!.Set(null);
        companion = companion with { Custom = false, Gif = false };
        AssistantSave(sender, e);
    }
    private void AssistantImage_Click(object sender, RoutedEventArgs e)
    {
        AssistantMenu.IsOpen = false;
        var dialog = new OpenFileDialog { Title = "Elegir avatar", Filter = "Imágenes y GIF animados|*.png;*.jpg;*.jpeg;*.gif" };
        if (dialog.ShowDialog(this) == true)
        {
            try
            {
                ImportPortrait(dialog.FileName);
                AssistantSave(sender, e);
            }
            catch (Exception ex) { LogError(ex); MessageBox.Show(this, "Elegí un PNG, JPG o GIF de hasta 8 MiB. Para GIF usá hasta 1024 × 1024, 240 cuadros y 16 megapíxeles acumulados.", "Asistente"); }
        }
        AssistantMenu_Click(sender, e);
    }
    private void ImportPortrait(string path)
    {
        var bytes = AssistantPortrait.Read(path);
        var image = AssistantPortrait.Decode(bytes);
        var gif = bytes.AsSpan().StartsWith("GIF8"u8);
        Directory.CreateDirectory(CompanionFolder);
        var file = PortraitFile(gif);
        var temp = file + ".tmp";
        if (gif) File.WriteAllBytes(temp, bytes);
        else
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image.Frames[0]));
            using var output = File.Create(temp);
            encoder.Save(output);
        }
        File.Move(temp, file, true);
        companion = companion with { Custom = true, Gif = gif };
        customPortrait = image;
        motion!.Set(image);
    }
    private void AssistantClose_Click(object sender, RoutedEventArgs e) => AssistantMenu.IsOpen = false;
    private void AssistantMenu_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { AssistantMenu.IsOpen = false; e.Handled = true; AssistantButton.Focus(); }
    }
    private void AssistantToggle_Click(object sender, RoutedEventArgs e)
    {
        AssistantMenu.IsOpen = false;
        if (mascot!.IsVisible) { mini!.Hide(); mascot.Hide(); } else mascot.Show();
        UpdateAssistant();
    }
    private void AssistantChat_Click(object sender, RoutedEventArgs e)
    {
        AssistantMenu.IsOpen = false;
        ShowMini();
    }

    private void UpdateAssistant()
    {
        if (mini == null || sprite == null) return;
        var ready = ajax?.Alive == true;
        var active = ajaxStart != null;
        var unavailable = GpuProfiles.Is4080(settings);
        AssistantToggle.Content = mascot!.IsVisible ? "Ocultar avatar" : "Mostrar avatar";
        AssistantDevice.IsEnabled = !active && !ready && !stoppingAjax;
        AssistantVision.IsEnabled = AssistantDevice.IsEnabled;
        AssistantAction.IsEnabled = !stoppingAjax && (!unavailable || ready || active);
        var missing = active || ready ? 0 : AjaxAssistant.MissingBytes(paths, settings, companion.Mode, companion.Vision);
        AssistantAction.Content = stoppingAjax ? "Deteniendo…" : active ? "Cancelar" : ready ? "Detener Ajax" :
            missing > 0 ? $"Descargar e iniciar · {missing / 1e9:0.00} GB" : "Iniciar Ajax";
        AssistantStatus.Text = unavailable ? "Ajax no está disponible en la RTX 4080 experimental." :
            ready ? $"Ajax activo en {ajax!.Device}. Ocultar el avatar no detiene el motor." :
            assistantNote.Length > 0 ? assistantNote : companion.Mode switch
            {
                AjaxMode.Cpu => "8K de contexto · CPU con cuatro hilos. Puede responder más lento.",
                AjaxMode.Mixed => "Adapta el reparto entre RAM y GPU con un objetivo de hasta 4 GiB de VRAM. Recarga entre respuestas.",
                _ => "Adapta las capas a la memoria libre entre respuestas. Si falta VRAM, pasa a CPU. El chat se conserva."
            };
        mini.Update(companion.Name, ready ? ajax : null, AssistantStatus.Text, companion.Web);
    }

    private async void AssistantAction_Click(object sender, RoutedEventArgs e)
    {
        if (closing || stoppingAjax) return;
        if (ajaxStart != null) { ajaxStart.Cancel(); return; }
        if (ajax != null)
        {
            var running = ajax.Alive;
            pendingAjax = StopAjaxAsync();
            await pendingAjax;
            if (running || closing) return;
        }
        pendingAjax = StartAjaxAsync();
        await pendingAjax;
    }

    private void AdjustAssistantMemory(int index, long free)
    {
        if (closing || exiting || stoppingAjax || ajaxStart != null || ajax is not { Alive: true } current) return;
        try
        {
            var target = current.SuggestBudget(index, free, mini?.IsResponding != false || busy);
            if (target == null) return;
            ajax = null;
            pendingAjax = StartAjaxAsync(current, target.Value);
        }
        catch (IOException ex) { LogError(ex); }
    }

    private async Task StartAjaxAsync(AjaxAssistant? previous = null, int target = 0)
    {
        using var source = ajaxStart = new CancellationTokenSource();
        assistantNote = previous == null ? "Preparando Ajax…" : "Reajustando RAM y VRAM de Ajax… El chat se conserva.";
        UpdateAssistant();
        var report = new Progress<PreparationProgress>(p =>
        {
            if (source != ajaxStart || closing) return;
            assistantNote = p.Stage + (p.Percentage is double n ? $" · {n:0} %" : "");
            AssistantStatus.Text = assistantNote;
        });
        try
        {
            ajax = previous == null
                ? await AjaxAssistant.StartAsync(paths, settings, http, companion.Mode, report, source.Token, companion.Vision)
                : await previous.ReloadAsync(target, report, source.Token);
            assistantNote = "";
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { assistantNote = "Preparación cancelada. Podés retomarla."; }
        catch (Exception ex)
        {
            LogError(ex);
            assistantNote = ex is InvalidOperationException ? ex.Message : "Ajax no se pudo iniciar. Revisá Diagnóstico y volvé a intentar.";
        }
        finally { ajaxStart = null; if (!closing) UpdateAssistant(); }
    }

    private async Task StopAjaxAsync()
    {
        stoppingAjax = true;
        mini?.Cancel();
        var current = ajax;
        ajax = null;
        assistantNote = "Deteniendo Ajax…";
        UpdateAssistant();
        try { if (current != null) await current.DisposeAsync(); }
        finally { stoppingAjax = false; assistantNote = ""; if (!closing) UpdateAssistant(); }
    }
    private async Task CloseAssistantAsync()
    {
        ajaxStart?.Cancel();
        await pendingAjax;
        await StopAjaxAsync();
        mini?.Close(); mascot?.Close();
        mini = null; mascot = null;
    }
}
