using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class AssistantChat : Window
{
    private readonly Action configure;
    private readonly List<(string User, string Reply)> history = [];
    private AjaxAssistant? engine;
    private CancellationTokenSource? sending;
    internal bool IsResponding => sending != null;
    private string status = "";
    private readonly AssistantMotion motion;
    internal AssistantChat(Action configure, AssistantMotion motion)
    {
        InitializeComponent();
        this.configure = configure;
        this.motion = motion;
        PreviewKeyDown += (_, _) => motion.Wake();
        PreviewMouseDown += (_, _) => motion.Wake();
        Prompt.PreviewKeyDown += Prompt_KeyDown;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        ClearChat(this, new());
    }

    private bool web;
    private AjaxAttachment? attachment;
    private bool reading;
    internal void Update(string name, AjaxAssistant? model, string state, bool webEnabled)
    {
        web = webEnabled;
        Heading.Text = name;
        engine = model;
        status = state;
        Sync();
    }

    private void Sync()
    {
        var ready = engine?.Alive == true;
        StateLabel.Text = sending != null ? "Pensando…" : ready ? "Ajax 9B · En línea" : "Ajax 9B · Sin conexión";
        Send.IsEnabled = !reading && (ready || sending != null);
        Attach.IsEnabled = !reading && sending == null;
        Attached.Visibility = attachment == null ? Visibility.Collapsed : Visibility.Visible;
        Attached.IsEnabled = !reading && sending == null;
        Attached.Content = attachment == null ? null : new TextBlock { Text = "×  " + attachment.Name, MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis };
        Send.Content = sending != null ? "■" : "↑";
        Send.ToolTip = sending != null ? "Cancelar respuesta" : "Enviar";
        NewChat.IsEnabled = !reading && sending == null;
        OpenSetup.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        Notice.Text = reading ? "Leyendo archivo…" : attachment != null ? "Adjunto local · Sin búsqueda web" :
            ready ? $"{(web ? "Web automática" : "Local")} · {engine!.Device}" : status;
    }

    private static AjaxAttachment LoadFile(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg"))
            return AjaxAttachment.ReadDocument(path);
        var image = AssistantPortrait.Decode(AssistantPortrait.Read(path), 1280);
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(image.Frames[0]));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return new(Path.GetFileName(path), null, stream.ToArray());
    }

    private async void Attach_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Adjuntar a Ajax", Filter = "Imágenes y documentos|*.png;*.jpg;*.jpeg;*.txt;*.md;*.csv;*.json;*.log;*.xml;*.cs;*.js;*.ts;*.py;*.html;*.css;*.yaml;*.yml;*.docx" };
        if (dialog.ShowDialog(this) != true) return;
        reading = true;
        Sync();
        try { attachment = await Task.Run(() => LoadFile(dialog.FileName)); }
        catch (Exception) { Bubble("No pude leer el archivo. Elegí un PNG, JPG, DOCX o texto UTF-8 de hasta 8 MiB.", false); }
        finally { reading = false; Sync(); }
    }

    private void RemoveFile(object sender, RoutedEventArgs e) { attachment = null; Sync(); }

    private void Bubble(string message, bool own)
    {
        var bubble = new Border
        {
            Background = own ? new SolidColorBrush(Color.FromRgb(98,66,151)) : Brushes.Transparent,
            CornerRadius = new(14), Padding = new(11,8,11,8), Margin = new(0,2,0,7), MaxWidth = 314,
            HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21 }
        };
        var copy = new MenuItem { Header = "Copiar" };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(message); }
            catch (System.Runtime.InteropServices.COMException) { Notice.Text = "El portapapeles está ocupado."; }
        };
        bubble.ContextMenu = new ContextMenu();
        bubble.ContextMenu.Items.Add(copy);
        Messages.Children.Add(bubble);
        Scroll.ScrollToEnd();
    }

    private void Settings(object sender, RoutedEventArgs e) { Hide(); configure(); }
    private void HideChat(object sender, RoutedEventArgs e) => Hide();
    private void ClearChat(object sender, RoutedEventArgs e)
    {
        history.Clear();
        attachment = null;
        Sync();
        Messages.Children.Clear();
        Bubble("¡Hola! ¿En qué te puedo ayudar?", false);
        Prompt.Clear();
    }
    private void Prompt_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
        e.Handled = true;
        if (sending == null && Send.IsEnabled) Send_Click(sender, e);
    }
    internal void Cancel() => sending?.Cancel();
    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (sending != null) { Cancel(); return; }
        var question = Prompt.Text.Trim();
        var file = attachment;
        if (reading || (question.Length == 0 && file == null) || engine?.Alive != true) { Sync(); return; }
        if (file?.Image != null && !engine.Vision) { Bubble("Activá Visión desde Asistente y reiniciá Ajax.", false); return; }
        if (question.Length == 0) question = file?.Image != null ? "Describí esta imagen." : "Resumí este documento.";
        attachment = null;
        Prompt.Clear();
        Bubble(file == null ? question : file.Name + "\n" + question, true);
        using var source = sending = new CancellationTokenSource();
        motion.Think(true);
        Sync();
        try
        {
            var intent = file == null ? AjaxContext.Intent(question) : AjaxIntent.Chat;
            if (intent == AjaxIntent.Computer) StateLabel.Text = "Leyendo procesos…";
            if (intent == AjaxIntent.Web && web) StateLabel.Text = "Consultando la web…";
            var reply = await engine.ReplyAsync(history, question, web, source.Token, file);
            source.Token.ThrowIfCancellationRequested();
            history.Add((question, reply));
            Bubble(reply, false);
            motion.Speak(reply.Length);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Bubble("Respuesta cancelada.", false); }
        catch (Exception) { Bubble("Ajax no pudo responder. Revisá el motor en Asistente.", false); }
        finally { motion.Think(false); sending = null; Sync(); }
    }
}
