using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class AssistantChat
{
    private sealed record Turn(string Question, string Prompt, string Reply, Uri[] Sources, AjaxPdfExport? Pdf, bool Previous);
    private readonly List<Turn> turns = [];
    private string? archive;
    private Guid current;
    private bool unsaved;
    private string ChatFile(Guid id) => Path.Combine(archive!, $"{id:N}.chat");

    private static byte[] Encrypt<T>(T value) => ProtectedData.Protect(
        JsonSerializer.SerializeToUtf8Bytes(value), null, DataProtectionScope.CurrentUser);

    private static T Decrypt<T>(byte[] bytes) => JsonSerializer.Deserialize<T>(
        ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser)) ?? throw new InvalidDataException();

    // El menú puede leer el título sin descifrar los mensajes ni los PDF de cada conversación.
    private void WriteChat()
    {
        if (privateChat || archive == null || !unsaved) return;
        Directory.CreateDirectory(archive);
        var path = ChatFile(current);
        var temp = Path.Combine(archive, $"{Guid.NewGuid():N}.tmp");
        try
        {
            var title = Encrypt(turns[0].Question);
            var data = Encrypt(turns);
            using (var output = new BinaryWriter(new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
            {
                output.Write(title.Length);
                output.Write(title);
                output.Write(data);
            }
            File.Move(temp, path, true);
            SelectChat(current);
            unsaved = false;
        }
        finally { File.Delete(temp); }
    }

    private void SelectChat(Guid id)
    {
        if (archive == null) return;
        AppPaths.AtomicWrite(Path.Combine(archive, "ultimo"), id.ToString("N"));
    }

    private static string ReadTitle(BinaryReader input)
    {
        var size = input.ReadInt32();
        if (size is < 1 or > 65536) throw new InvalidDataException();
        return Decrypt<string>(input.ReadBytes(size));
    }

    private bool SavePending()
    {
        try { WriteChat(); return true; }
        catch (Exception)
        {
            Bubble("No pude guardar el chat. Revisá el espacio y los permisos antes de cambiar de conversación.", false);
            return false;
        }
    }

    private void Remember(string question, string prompt, string reply, AjaxPdfExport? pdf = null, bool previous = false)
    {
        if (privateChat) return;
        turns.Add(new(question, prompt, reply, [.. lastSources], pdf, previous));
        unsaved = true;
        SavePending();
    }

    internal void LoadHistory(AppPaths paths)
    {
        archive = Path.Combine(paths.Root, "assistant", "historial");
        try
        {
            var marker = Path.Combine(archive, "ultimo");
            if (File.Exists(marker) && Guid.TryParseExact(File.ReadAllText(marker), "N", out var id) && id != Guid.Empty)
                OpenChat(id);
        }
        catch (Exception) { Bubble("No pude recuperar el último chat. Revisá el historial.", false); }
    }

    private void OpenChat(Guid id)
    {
        if (sending != null || reading || !SavePending()) return;
        try
        {
            using var input = new BinaryReader(File.OpenRead(ChatFile(id)));
            ReadTitle(input);
            var saved = Decrypt<List<Turn>>(input.ReadBytes(checked((int)(input.BaseStream.Length - input.BaseStream.Position))));
            if (saved.Count == 0) throw new InvalidDataException();
            SelectChat(id);
            ResetChat(id);
            Messages.Children.Clear();
            turns.AddRange(saved);
            foreach (var item in turns)
                if (!item.Previous) history.Add((item.Prompt, item.Reply));
            lastSources = turns[^1].Sources;
            RenderTurns(turns.Count);
            Scroll.ScrollToEnd();
        }
        catch (Exception) { Bubble("No pude abrir ese chat con el usuario actual de Windows.", false); }
    }

    private void RenderTurns(int end)
    {
        var start = Math.Max(0, end - 20);
        var offset = Messages.Children.Count;
        if (start > 0)
        {
            var earlier = new Button { Content = "Ver mensajes anteriores", Margin = new(0,0,0,8) };
            earlier.Click += (_, _) =>
            {
                var height = Scroll.ExtentHeight;
                Messages.Children.Remove(earlier);
                RenderTurns(start);
                Scroll.UpdateLayout();
                Scroll.ScrollToVerticalOffset(Math.Max(0, Scroll.ExtentHeight - height));
            };
            Messages.Children.Add(earlier);
        }
        foreach (var item in turns.GetRange(start, end - start))
        {
            Bubble(item.Question, true);
            if (item.Pdf != null) PdfCard(item.Pdf);
            else Bubble(item.Reply, false, item.Sources);
        }
        if (offset == 0) return;
        var added = Messages.Children.Count - offset;
        for (int i = 0; i < added; i++)
        {
            var child = Messages.Children[offset + i];
            Messages.Children.RemoveAt(offset + i);
            Messages.Children.Insert(i, child);
        }
    }

    private void PopulateHistory(ContextMenu menu)
    {
        if (privateChat || !Directory.Exists(archive)) return;
        var files = new DirectoryInfo(archive).EnumerateFiles("*.chat")
            .Where(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "N", out _))
            .OrderByDescending(f => f.LastWriteTimeUtc).ToArray();
        void Page(int offset, int position)
        {
            foreach (var file in files.Skip(offset).Take(25))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out var id)) continue;
                string title;
                try
                {
                    using var input = new BinaryReader(file.OpenRead());
                    title = ReadTitle(input).ReplaceLineEndings(" ");
                }
                catch (Exception) { title = "Chat no disponible"; }
                var row = new StackPanel { Width = 216 };
                row.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(new TextBlock { Text = file.LastWriteTime.ToString("dd/MM/yyyy HH:mm") +
                    (id == current ? "  ·  Actual" : ""), FontSize = 11, Opacity = 0.75 });
                var entry = new MenuItem { Header = row };
                entry.Click += (_, _) => OpenChat(id);
                menu.Items.Insert(position++, entry);
            }
            if (files.Length <= offset+25) return;
            var next = new MenuItem { Header = "Ver chats anteriores…", StaysOpenOnClick = true };
            next.Click += (_, _) =>
            {
                menu.Items.Remove(next);
                Page(offset+25, position);
            };
            menu.Items.Insert(position, next);
        }
        Page(0, 0);
    }

    private void ShowHistory(object sender, RoutedEventArgs e)
    {
        if (privateChat || archive == null || sending != null || reading || !SavePending()) return;
        var menu = new ContextMenu { PlacementTarget = HistoryButton, MaxHeight = 340 };
        try
        {
            PopulateHistory(menu);
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "Todavía no hay chats guardados", IsEnabled = false });
            if (turns.Count > 0)
            {
                menu.Items.Add(new Separator());
                var delete = new MenuItem { Header = "Eliminar chat actual…" };
                delete.Click += (_, _) =>
                {
                    if (sending != null || reading || MessageBox.Show(this,
                        "¿Eliminar esta conversación y sus PDF del historial? Las copias que guardaste aparte se conservan.",
                        "Eliminar chat", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    try
                    {
                        SelectChat(Guid.Empty);
                        File.Delete(ChatFile(current));
                        ResetChat(Guid.NewGuid());
                    }
                    catch (Exception) { Bubble("No pude eliminar el chat.", false); }
                };
                menu.Items.Add(delete);
            }
            menu.IsOpen = true;
        }
        catch (Exception) { Bubble("No pude leer el historial del asistente.", false); }
    }
}
