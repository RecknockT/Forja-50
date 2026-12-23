using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private async Task SmokeProfileAsync()
    {
        var temp = new AppPaths(Path.Combine(paths.Root, "profile-test"));
        var initial = new LocalProfile("Ángel Díaz");
        ApplyProfile(initial);
        if (((Grid)DeskAvatar.Content).Children[1] is not TextBlock { Text: "Á" })
            throw new InvalidDataException("Inicial de perfil incorrecta.");

        void Capture(FrameworkElement element, string file)
        {
            if (App.Argument("--preview-profile") is not { } folder) return;
            Directory.CreateDirectory(folder);
            element.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * 2),
                (int)Math.Ceiling(element.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(element), null, new Rect(element.RenderSize));
            bitmap.Render(drawing);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var output = File.Create(Path.Combine(folder, file));
            png.Save(output);
        }

        var menu = CreateProfileMenu();
        menu.IsOpen = true;
        await Task.Delay(250);
        if (!menu.IsOpen || menu.Items.Count < 5) throw new InvalidDataException("No se abrió el menú de perfil.");
        Capture(menu, "menu.png");
        menu.IsOpen = false;
        var file = Path.Combine(temp.Root, "photo.png");
        Directory.CreateDirectory(temp.Root);
        using (var source = Application.GetResourceStream(new Uri("Assets/logo.png", UriKind.Relative)).Stream)
        using (var output = File.Create(file)) source.CopyTo(output);
        var photo = initial with { Photo = LocalProfile.ReadPhoto(file) };
        photo.Save(temp);
        if (LocalProfile.Load(temp) != photo || photo.Avatar(24).Children.Count != 1)
            throw new InvalidDataException("No se pudo recuperar la foto.");
        var editor = new ProfileWindow(temp, photo) { Owner = this };
        editor.ContentRendered += (_, _) =>
        {
            editor.RemovePhoto.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            editor.NameInput.Text = "María López";
            Capture((FrameworkElement)editor.Content, "perfil.png");
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (editor.IsVisible) editor.Close();
        };
        if (editor.ShowDialog() != true || LocalProfile.Load(temp) != new LocalProfile("María López"))
            throw new InvalidDataException("No se guardaron el nombre y la eliminación de la foto.");
    }
}
