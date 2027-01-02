using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Text.RegularExpressions;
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
    private AjaxConversation conversation = new();
    private CancellationTokenSource? sending;
    internal bool IsResponding => sending != null;
    internal event Action? TurnFinished;
    internal event Action? ChatMoved;
    internal bool DraggingChat { get; private set; }

    private void MoveChat(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        e.Handled = true;
        bool moved = false;
        void Follow(object? sender, EventArgs args)
        {
            moved = true;
            ChatMoved?.Invoke();
        }
        DraggingChat = true;
        LocationChanged += Follow;
        try { DragMove(); }
        finally
        {
            LocationChanged -= Follow;
            DraggingChat = false;
            if (moved) ChatMoved?.Invoke();
        }
    }
    private string status = "";
    private readonly AssistantMotion motion;
    internal AssistantChat(Action configure, AssistantMotion motion)
    {
        InitializeComponent();
        Closed += (_, _) => ClearPreviews();
        this.configure = configure;
        this.motion = motion;
        AllowDrop = true;
        PreviewDragOver += DragAttachment;
        PreviewDragEnter += DragAttachment;
        PreviewDragLeave += (_, _) => Sync();
        PreviewDrop += DropAttachment;
        PreviewKeyDown += PasteImage;
        PreviewKeyDown += (_, _) => motion.Wake();
        PreviewMouseDown += (_, _) => motion.Wake();
        Prompt.PreviewKeyDown += Prompt_KeyDown;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        ClearChat(this, new());
    }

    private AjaxAttachment? attachment;
    private bool reading;
    private bool allowImages = true, web = true;
    private const string ImagesOff = "Activá Visión e Imágenes en Asistente → Ajustes avanzados.";
    internal void Update(string name, AjaxAssistant? model, string state, bool imagesEnabled, bool webEnabled)
    {
        allowImages = imagesEnabled;
        if (web && !webEnabled) conversation.ForgetSources();
        web = webEnabled;
        Attach.ToolTip = "Adjuntar PDF o documento · Ctrl+V o arrastrar al chat" + (allowImages ? " · También imágenes" : "");
        Heading.Text = name;
        engine = model;
        status = state;
        Sync();
    }

    private void Sync()
    {
        var ready = engine?.Alive == true;
        StateLabel.Text = sending != null ? "Pensando…" : engine?.Suspended == true ? "Ajax 9B · En suspensión" :
            ready ? "Ajax 9B · En línea" : "Ajax 9B · Sin conexión";
        Send.IsEnabled = !reading && (ready || sending != null || hub != null);
        Attach.IsEnabled = !reading && sending == null;
        Attached.Visibility = attachment == null ? Visibility.Collapsed : Visibility.Visible;
        Attached.IsEnabled = !reading && sending == null;
        FileLabel.Text = attachment?.Name ?? "";
        if (attachment?.Image == null) Thumbnail.Source = null;
        else if (!ReferenceEquals(Thumbnail.Tag, attachment.Image))
            Thumbnail.Source = AssistantPortrait.Decode(attachment.Image, 192).Frames[0];
        Thumbnail.Tag = attachment?.Image;
        Thumbnail.Visibility = Thumbnail.Source == null ? Visibility.Collapsed : Visibility.Visible;
        Send.Content = sending != null ? "■" : "↑";
        Send.ToolTip = sending != null ? "Cancelar respuesta" : "Enviar";
        NewChat.IsEnabled = !reading && sending == null;
        HistoryButton.IsEnabled = NewChat.IsEnabled && !privateChat;
        PrivateButton.IsEnabled = NewChat.IsEnabled;
        ScreenButton.IsEnabled = NewChat.IsEnabled && allowImages;
        MicButton.IsEnabled = !reading;
        OpenSetup.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        Notice.Text = reading ? "Leyendo archivo…" : attachment != null ? "Adjunto local · Sin búsqueda web" :
            ready ? $"{(web ? "Web automática" : "Solo local")} · {engine!.Device}" : status;
        if (!reading && attachment?.IsPdf == true) Notice.Text = "PDF local · Para consultar una hoja, escribí «Página 2: …»";
        if (!allowImages && attachment?.NeedsVision == true) Notice.Text = ImagesOff;
        if (privateChat) Notice.Text = "Privado · Sin historial ni web · " + Notice.Text.Replace("Web automática", "Solo local");
    }

    private static AjaxAttachment LoadFile(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg"))
            return AjaxAttachment.ReadDocument(path);
        var image = AssistantPortrait.Decode(AssistantPortrait.Read(path), 1280);
        return EncodeImage(image.Frames[0], Path.GetFileName(path));
    }

    private static AjaxAttachment EncodeImage(BitmapSource image, string name)
    {
        if (image.PixelWidth > 8192 || image.PixelHeight > 8192) throw new InvalidDataException();
        var ratio = 1280d / Math.Max(image.PixelWidth, image.PixelHeight);
        if (ratio < 1) image = new TransformedBitmap(image, new ScaleTransform(ratio, ratio));
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return new(name, null, stream.ToArray());
    }

    private async void Attach_Click(object sender, RoutedEventArgs e)
    {
        const string documents = "*.pdf;*.txt;*.md;*.csv;*.json;*.log;*.xml;*.cs;*.js;*.ts;*.py;*.html;*.css;*.yaml;*.yml;*.docx";
        var dialog = new OpenFileDialog { Title = "Adjuntar a Ajax", Filter = (allowImages ? "Imágenes y documentos|*.png;*.jpg;*.jpeg;" : "Documentos|") + documents };
        var wasTopmost = Topmost;
        try
        {
            Topmost = false;
            Activate();
            Notice.Text = "Elegí un archivo en la ventana de Windows…";
            if (dialog.ShowDialog(this) != true) return;
        }
        catch (Exception) { Bubble("No se pudo abrir el selector. Arrastrá el archivo al chat o pegá una captura con Ctrl+V.", false); return; }
        finally { if (IsVisible) Topmost = wasTopmost; Sync(); }
        var path = dialog.FileName;
        await PrepareAttachment(() => LoadFile(path));
    }

    private async Task PrepareAttachment(Func<AjaxAttachment> load)
    {
        if (reading || sending != null) return;
        attachment = null;
        reading = true;
        Sync();
        try
        {
            var loaded = await Task.Run(load);
            if (loaded.NeedsVision && !allowImages) Bubble(ImagesOff, false);
            else attachment = loaded;
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("PDF") || ex.Message.Contains("página"))
        { Bubble(ex.Message, false); }
        catch (Exception) { Bubble("No pude leer el archivo. Elegí un PDF de hasta 16 MiB y 32 páginas, o un PNG, JPG, DOCX o texto UTF-8 de hasta 8 MiB.", false); }
        finally { reading = false; Sync(); Prompt.Focus(); }
    }

    private static bool HasImageOrFile(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) || data.GetDataPresent(DataFormats.Bitmap) || data.GetDataPresent("PNG");

    private void DragAttachment(object sender, DragEventArgs e)
    {
        if (!HasImageOrFile(e.Data)) return;
        var accept = Attach.IsEnabled && e.AllowedEffects.HasFlag(DragDropEffects.Copy);
        e.Effects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (accept) Notice.Text = allowImages ? "Soltá una imagen o documento para adjuntarlo" : "Soltá un documento para adjuntarlo";
    }

    private async void DropAttachment(object sender, DragEventArgs e)
    {
        if (!HasImageOrFile(e.Data)) return;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (!Attach.IsEnabled || !e.AllowedEffects.HasFlag(DragDropEffects.Copy)) return;
        e.Effects = DragDropEffects.Copy;
        await Receive(e.Data);
    }

    private async void PasteImage(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control || !Attach.IsEnabled) return;
        try
        {
            var data = Clipboard.GetDataObject();
            if (data == null || !HasImageOrFile(data)) return;
            e.Handled = true;
            await Receive(data);
        }
        catch (System.Runtime.InteropServices.COMException) { Notice.Text = "El portapapeles está ocupado. Volvé a intentar."; }
    }

    private async Task Receive(IDataObject data)
    {
        try
        {
            if (data.GetData(DataFormats.FileDrop) is string[] files)
            {
                if (files.Length != 1) { Notice.Text = "Adjuntá un archivo por mensaje."; return; }
                await PrepareAttachment(() => LoadFile(files[0]));
            }
            else if (data.GetData("PNG") is MemoryStream png && png.Length is > 0 and <= 8388608)
            {
                var bytes = png.ToArray();
                await PrepareAttachment(() => EncodeImage(AssistantPortrait.Decode(bytes, 1280).Frames[0], "Captura.png"));
            }
            else if (data.GetData(DataFormats.Bitmap) is BitmapSource bitmap)
            {
                var copy = bitmap.Clone();
                copy.Freeze();
                await PrepareAttachment(() => EncodeImage(copy, "Captura.png"));
            }
            else Notice.Text = "No encontré una imagen compatible.";
        }
        catch (Exception) { Notice.Text = "No pude leer el adjunto. Probá con el botón +."; }
    }

    private void RemoveFile(object sender, RoutedEventArgs e) { attachment = null; Sync(); }

    private void Bubble(string message, bool own, IReadOnlyList<Uri>? links = null)
    {
        var paragraph = new Paragraph { Margin = new(0), LineHeight = 21 };
        var plain = message;
        if (own) paragraph.Inlines.Add(new Run(message));
        else
        {
            var lines = message.ReplaceLineEndings("\n").Split('\n');
            var code = false;
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) paragraph.Inlines.Add(new LineBreak());
                var line = lines[i];
                if (line.TrimStart().StartsWith("```")) code = !code;
                if (code || line.TrimStart().StartsWith("```")) { paragraph.Inlines.Add(new Run(line)); continue; }
                line = Regex.Replace(line, @"^(\s*)[-*]\s+", "$1• ");
                var heading = Regex.IsMatch(line, @"^#{1,6}\s+");
                line = Regex.Replace(line, @"^#{1,6}\s+", "");
                var formatted = new System.Text.StringBuilder();
                void Append(string value, bool bold)
                {
                    formatted.Append(value);
                    paragraph.Inlines.Add(new Run(value) { FontWeight = bold || heading ? FontWeights.Bold : FontWeights.Normal });
                }
                var start = 0;
                foreach (Match match in Regex.Matches(line, @"`[^`]+`|\*\*([^*]+)\*\*"))
                {
                    Append(line[start..match.Index], false);
                    Append(match.Groups[1].Success ? match.Groups[1].Value : match.Value, match.Groups[1].Success);
                    start = match.Index + match.Length;
                }
                Append(line[start..], false);
                lines[i] = formatted.ToString();
            }
            plain = string.Join(Environment.NewLine, lines);
        }
        var text = new RichTextBox(new FlowDocument(paragraph) { PagePadding = new(0), ColumnWidth = double.PositiveInfinity })
        {
            IsReadOnly = true, AcceptsTab = false,
            Background = Brushes.Transparent, Foreground = Foreground, BorderThickness = new(0),
            Padding = new(0), FontSize = 14, IsUndoEnabled = false, IsReadOnlyCaretVisible = false,
            IsInactiveSelectionHighlightEnabled = true, SelectionBrush = Brushes.MediumPurple,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        text.PreviewMouseWheel += (_, e) =>
        {
            Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta * 0.4);
            e.Handled = true;
        };
        var panel = new StackPanel();
        panel.Children.Add(text);
        if (own)
        {
            var size = new FormattedText(message, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
                text.FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.MaxWidth = Math.Min(292, Math.Ceiling(size.WidthIncludingTrailingWhitespace) + 10);
        }
        var bubble = new Border
        {
            Background = own ? new SolidColorBrush(Color.FromRgb(98,66,151)) : Brushes.Transparent,
            CornerRadius = new(14), Padding = new(11,8,11,8), Margin = new(0,2,0,7), MaxWidth = 314,
            HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = panel
        };
        void Copy(string value)
        {
            try { Clipboard.SetText(value); Notice.Text = "Copiado al portapapeles."; }
            catch (System.Runtime.InteropServices.COMException) { Notice.Text = "El portapapeles está ocupado."; }
        }
        var selected = new MenuItem { Header = "Copiar selección", InputGestureText = "Ctrl+C" };
        text.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,
            (_, e) => { Copy(text.Selection.Text); e.Handled = true; },
            (_, e) => { e.CanExecute = !text.Selection.IsEmpty; e.Handled = true; }));
        selected.Click += (_, _) => Copy(text.Selection.Text);
        var all = new MenuItem { Header = "Copiar todo" };
        all.Click += (_, _) => Copy(plain);
        text.ContextMenu = new ContextMenu { Items = { selected, all } };
        text.ContextMenu.Opened += (_, _) => selected.IsEnabled = !text.Selection.IsEmpty;
        if (!own)
        {
            var copy = new Button { Content = "Copiar", ToolTip = "Copiar respuesta completa", FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Left, Padding = new(4,2,4,2), Margin = new(0,4,0,0),
                Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Brushes.LightGray };
            copy.Click += (_, _) => Copy(plain);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(copy);
            if (links is { Count: > 0 })
            {
                var sources = new Button { Content = $"Fuentes ({links.Count}) ▾", FontSize = 12,
                    Padding = new(5,2,5,2), Margin = new(6,4,0,0), Background = Brushes.Transparent,
                    BorderThickness = new(0), Foreground = new SolidColorBrush(Color.FromRgb(184, 226, 218)) };
                var menu = new ContextMenu { PlacementTarget = sources, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                foreach (var link in links)
                {
                    var item = new MenuItem { Header = $"[{menu.Items.Count + 1}]  {link.IdnHost}", ToolTip = link.AbsoluteUri };
                    item.Click += (_, _) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true }); }
                        catch (Exception) { Notice.Text = "No se pudo abrir la fuente en el navegador."; }
                    };
                    menu.Items.Add(item);
                }
                menu.Items.Add(new Separator());
                var copySources = new MenuItem { Header = "Copiar con fuentes" };
                copySources.Click += (_, _) => Copy(plain + "\n\n" + string.Join("\n", links.Select((url,i) => $"[{i+1}] {url.AbsoluteUri}")));
                menu.Items.Add(copySources);
                sources.Click += (_, _) => menu.IsOpen = true;
                actions.Children.Add(sources);
            }
            panel.Children.Add(actions);
        }
        Messages.Children.Add(bubble);
        Scroll.ScrollToEnd();
    }

    private void Settings(object sender, RoutedEventArgs e) { Hide(); configure(); }
    private void HideChat(object sender, RoutedEventArgs e) => Hide();
    private void ClearChat(object sender, RoutedEventArgs e)
    {
        if (sending != null || reading || !SavePending()) return;
        try { if (!privateChat) SelectChat(Guid.Empty); }
        catch (Exception) { Bubble("No pude guardar la selección del chat.", false); return; }
        ResetChat(Guid.NewGuid());
    }
    private void ResetChat(Guid id)
    {
        StopListening();
        StopVoice();
        turns.Clear();
        current = id;
        history.Clear();
        lastSources = [];
        ClearPreviews();
        conversation = new();
        attachment = null;
        Sync();
        Messages.Children.Clear();
        Bubble(privateChat ? "Chat privado. Al salir, se descartan los mensajes y adjuntos." : hub?.Data.Greeting(DateTime.Now) ?? "¡Hola! ¿En qué te puedo ayudar?", false);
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
        if (reading || (question.Length == 0 && file == null)) { Sync(); return; }
        StopVoice();
        if (file == null && await PersonalReplyAsync(question)) return;
        if (engine?.Alive != true) { Sync(); Notice.Text = "Iniciá Ajax para conversar. Agenda y recordatorios siguen disponibles."; return; }
        if (file?.NeedsVision == true && (!allowImages || !engine.Vision)) { Bubble(ImagesOff, false); return; }
        if (question.Length == 0) question = file?.Image != null ? "Describí esta imagen." : "Resumí este documento.";
        if (file?.IsPdf != true) attachment = null;
        Prompt.Clear();
        var shown = file == null ? question : file.Name + "\n" + question;
        Bubble(shown, true);
        using var source = sending = new CancellationTokenSource();
        TextBlock? draft = null;
        var updates = new Progress<string>(value =>
        {
            if (sending != source || source.IsCancellationRequested) return;
            if (draft == null)
            {
                draft = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21,
                    Foreground = Foreground, Margin = new(11,10,11,12), MaxWidth = 292, HorizontalAlignment = HorizontalAlignment.Left };
                Messages.Children.Add(draft);
                StateLabel.Text = "Escribiendo…";
            }
            var follow = Scroll.ScrollableHeight - Scroll.VerticalOffset < 35;
            draft.Text = value.Replace("**", "");
            if (follow) Scroll.ScrollToEnd();
        });
        motion.Think(true);
        Sync();
        try
        {
            var export = AjaxPdfRequest.Parse(question);
            var prompt = export?.Prompt ?? question;
            var intent = file == null ? AjaxContext.Intent(prompt) : AjaxIntent.Chat;
            if (intent == AjaxIntent.Computer) StateLabel.Text = "Leyendo procesos…";
            if (intent == AjaxIntent.Web && web && !privateChat) StateLabel.Text = "Consultando la web…";
            string reply;
            if (export?.Previous == true)
            {
                if (history.Count == 0) { Bubble("¿Qué querés incluir en el PDF?", false); return; }
                reply = history[^1].Reply;
            }
            else
            {
                var links = new List<Uri>();
                conversation.PersonalContext = privateChat ? "" : hub?.Data.Context(prompt) ?? "";
                reply = await engine.ReplyAsync(history, prompt, source.Token, file, web && !privateChat,
                    new Progress<string>(status => { if (sending == source) StateLabel.Text = status; }),
                    links, export == null ? ((IProgress<string>)updates).Report : null, conversation);
                source.Token.ThrowIfCancellationRequested();
                history.Add((prompt, reply));
                lastSources = links;
                if (export == null || AjaxPdfRequest.IsNotice(reply))
                {
                    Bubble(reply, false, links);
                    Remember(shown, prompt, reply);
                    if (file==null && intent==AjaxIntent.Chat) SuggestPreference(question);
                    motion.Speak(reply.Length);
                    ReadAloud(reply);
                    return;
                }
            }
            StateLabel.Text = "Preparando PDF…";
            try
            {
                var sources = lastSources;
                var pdf = await Task.Run(() => AjaxPdfExport.Create(reply, sources, source.Token), source.Token);
                source.Token.ThrowIfCancellationRequested();
                PdfCard(pdf);
                Remember(shown, prompt, reply, pdf, export?.Previous == true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Bubble("No pude crear el PDF. Podés pedir una versión más corta.", false);
                if (export?.Previous != true) Bubble(reply, false, lastSources);
                if (export?.Previous != true) Remember(shown, prompt, reply);
            }
            motion.Speak(reply.Length);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Bubble("Respuesta cancelada.", false); }
        catch (Exception) when (engine?.Suspended == true)
        {
            if (Prompt.Text.Length == 0) Prompt.Text = question;
            attachment ??= file;
            Bubble("Ajax no pudo reactivarse. Revisá la memoria disponible y volvé a enviar el mensaje.", false);
        }
        catch (Exception) { Bubble("Ajax no pudo responder. Revisá el motor en Asistente.", false); }
        finally
        {
            if (draft != null) Messages.Children.Remove(draft);
            motion.Think(false);
            sending = null;
            Sync();
            TurnFinished?.Invoke();
        }
    }
}
