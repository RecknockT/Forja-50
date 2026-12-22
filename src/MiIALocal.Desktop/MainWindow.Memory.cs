using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private async void MemoryTest_Click(object sender, RoutedEventArgs e)
    {
        if (!MemoryTest.IsEnabled || busy || closing) return;
        var context = settings.ContextTokens;
        if (MessageBox.Show(this, $"Se cargará Qwen4 a {context / 1024}K sin abrir el chat. La prueba usa una imagen y datos simulados, " +
            "puede tardar varios minutos y libera el motor al finalizar. Cerrá juegos y otras tareas pesadas. " +
            "El corte preventivo intenta preservar 500 MiB de VRAM, pero puede haber picos entre mediciones. ¿Continuar?",
            "Probar memoria", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunOperationAsync(async ct =>
        {
            var number = Random.Shared.Next(100000, 1000000).ToString(CultureInfo.InvariantCulture);
            var png = ProbeImage(number);
            var probe = new ContextProbe();
            StatusPanel.Visibility = Visibility.Visible;
            DetailLabel.Text = "Prueba local · Usá Cancelar para detenerla.";
            var progress = new Progress<string>(message => StatusLabel.Text = message);
            await Task.Run(() => probe.RunAsync(paths, settings, png, number, progress, ct), ct);
            if (ct.IsCancellationRequested || closing) return;
            var file = Path.Combine(paths.Logs, $"memoria-{context / 1024}K-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            var report = ReleaseProfile.ModelFor(settings).Name + "\n" + probe.Report(context) + $"\n{hardware?.SelectedGpu?.Profile} · {hardware?.InstalledRamGiB:N0} GB instalados · Forja {ReleaseProfile.Version}";
            AppPaths.AtomicWrite(file, report);
            StatusLabel.Text = probe.Report(context).Split('\n')[0];
            DetailLabel.Text = "Informe guardado en registros · " + Path.GetFileName(file);
            MessageBox.Show(this, report + "\n\nInforme guardado en " + file, "Prueba de memoria", MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    private static string ProbeImage(string number)
    {
        var visual = new DrawingVisual();
        using (var canvas = visual.RenderOpen())
        {
            canvas.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1280, 720));
            var text = new FormattedText(number, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Consolas"), 140, Brushes.Black, 1);
            canvas.DrawText(text, new Point((1280 - text.Width) / 2, 270));
        }
        var bitmap = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return Convert.ToBase64String(stream.ToArray());
    }
}
