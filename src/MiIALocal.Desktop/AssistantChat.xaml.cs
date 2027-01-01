using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

    internal void Update(string name, AjaxAssistant? model, string state)
    {
        Heading.Text = name;
        engine = model;
        status = state;
        Sync();
    }

    private void Sync()
    {
        var ready = engine?.Alive == true;
        StateLabel.Text = sending != null ? "Pensando…" : ready ? "Ajax 9B · En línea" : "Ajax 9B · Sin conexión";
        Send.IsEnabled = ready || sending != null;
        Send.Content = sending != null ? "■" : "↑";
        Send.ToolTip = sending != null ? "Cancelar respuesta" : "Enviar";
        NewChat.IsEnabled = sending == null;
        OpenSetup.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        Notice.Text = ready ? $"Local · {engine!.Device}" : status;
    }

    private void Bubble(string message, bool own)
    {
        Messages.Children.Add(new Border
        {
            Background = own ? new SolidColorBrush(Color.FromRgb(98,66,151)) : Brushes.Transparent,
            CornerRadius = new(14), Padding = new(11,8,11,8), Margin = new(0,2,0,7), MaxWidth = 314,
            HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21 }
        });
        Scroll.ScrollToEnd();
    }

    private void Settings(object sender, RoutedEventArgs e) { Hide(); configure(); }
    private void HideChat(object sender, RoutedEventArgs e) => Hide();
    private void ClearChat(object sender, RoutedEventArgs e)
    {
        history.Clear();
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
        if (question.Length == 0 || engine?.Alive != true) { Sync(); return; }
        Prompt.Clear();
        Bubble(question, true);
        using var source = sending = new CancellationTokenSource();
        motion.Think(true);
        Sync();
        try
        {
            var reply = await engine.ReplyAsync(history, question, source.Token);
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
