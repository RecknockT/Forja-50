using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class AssistantChat
{
    private IReadOnlyList<Uri> lastSources = [];
    private readonly List<string> previews = [];

    private void ClearPreviews()
    {
        foreach (var path in previews.ToArray())
        {
            try { File.Delete(path); previews.Remove(path); }
            catch (IOException) { } // El lector todavía tiene el PDF abierto.
            catch (UnauthorizedAccessException) { }
        }
    }

    private string Preview(AjaxPdfExport pdf)
    {
        var path = Path.Combine(Path.GetTempPath(), $"Ajax-{Guid.NewGuid():N}.pdf");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        previews.Add(path);
        output.Write(pdf.Bytes);
        return path;
    }

    private void PdfCard(AjaxPdfExport pdf)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = pdf.Name, FontSize = 14, FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White });
        panel.Children.Add(new TextBlock { Text = $"PDF  ·  {pdf.Pages} {(pdf.Pages == 1 ? "página" : "páginas")}  ·  {Math.Ceiling(pdf.Bytes.Length / 1024d)} KiB",
            Foreground = new SolidColorBrush(Color.FromRgb(166, 236, 216)), FontSize = 12, Margin = new(0,3,0,10) });
        var buttons = new WrapPanel();
        Button Add(string name, Action action)
        {
            var button = new Button { Content = name, FontSize = 12, Margin = new(0,0,5,0), Padding = new(8,5,8,5) };
            button.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception) { Bubble($"No se pudo completar «{name}». El PDF sigue disponible en el chat.", false); }
            };
            buttons.Children.Add(button);
            return button;
        }
        Add("Abrir", () => Process.Start(new ProcessStartInfo(Preview(pdf)) { UseShellExecute = true })?.Dispose());
        Add("Guardar como", () =>
        {
            var save = new SaveFileDialog { FileName = pdf.Name, DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf",
                OverwritePrompt = true, AddExtension = true };
            if (save.ShowDialog(this) != true) return;
            if (!string.Equals(Path.GetExtension(save.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                Bubble("Guardá el documento con la extensión .pdf.", false);
                return;
            }
            try { pdf.SaveAs(save.FileName); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Bubble("No pude guardar el PDF. Si el archivo está abierto, cerralo o elegí otro nombre o carpeta.", false);
                return;
            }
            Notice.Text = "PDF guardado.";
        });
        var menu = new ContextMenu();
        var copy = new MenuItem { Header = "Copiar PDF para pegar en otra app" };
        copy.Click += (_, _) =>
        {
            try
            {
                System.Windows.Clipboard.SetDataObject(Transfer(pdf), true);
                Notice.Text = "PDF copiado. Pegalo con Ctrl+V antes de cambiar de chat.";
            }
            catch (Exception) { Bubble("No pude copiar el archivo. Podés arrastrarlo desde Compartir.", false); }
        };
        var drag = new MenuItem { Header = "Arrastrá este PDF al destino", StaysOpenOnClick = true };
        drag.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
            menu.IsOpen = false;
            try { DragDrop.DoDragDrop(drag, Transfer(pdf), DragDropEffects.Copy); }
            catch (Exception) { Bubble("No pude arrastrar el archivo. Podés guardarlo y adjuntarlo.", false); }
        };
        menu.Items.Add(copy);
        menu.Items.Add(drag);
        menu.PlacementTarget = Add("Compartir", () => menu.IsOpen = true);
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        panel.Children.Add(buttons);
        Messages.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(49,48,58)),
            CornerRadius = new(12), Padding = new(12), Margin = new(0,4,4,10), Child = panel,
            HorizontalAlignment = HorizontalAlignment.Left });
        Scroll.ScrollToEnd();
    }

    private DataObject Transfer(AjaxPdfExport pdf)
    {
        var data = new DataObject();
        data.SetFileDropList(new() { Preview(pdf) });
        return data;
    }
}
