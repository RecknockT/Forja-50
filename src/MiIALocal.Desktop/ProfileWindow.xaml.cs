using System.IO;
using System.Windows;
using Microsoft.Win32;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class ProfileWindow : Window
{
    private readonly AppPaths paths;
    internal LocalProfile Result { get; private set; }

    internal ProfileWindow(AppPaths paths, LocalProfile profile)
    {
        this.paths = paths;
        Result = profile;
        InitializeComponent();
        NativeWindowTheme.Attach(this);
        NameInput.Text = profile.DisplayName;
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        var hasPhoto = !string.IsNullOrEmpty(Result.Photo);
        ChoosePhoto.Content = hasPhoto ? "Cambiar foto" : "Elegir foto";
        RemovePhoto.Visibility = hasPhoto ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = !string.IsNullOrWhiteSpace(NameInput.Text);
        PhotoPreview.Content = Result.Avatar(84);
    }

    private void Name_Changed(object sender, RoutedEventArgs e)
    {
        if (SaveButton == null) return;
        Result = Result with { Name = NameInput.Text.Trim() };
        SaveButton.IsEnabled = Result.Name.Length > 0;
        if (Result.Photo == null) RefreshPreview();
    }

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Elegir foto de perfil", Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            Result = Result with { Photo = LocalProfile.ReadPhoto(picker.FileName) };
            ErrorText.Visibility = Visibility.Collapsed;
            RefreshPreview();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            ErrorText.Text = error is InvalidDataException ? error.Message : "No se pudo abrir la foto. Probá con otra imagen.";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        Result = Result with { Photo = null };
        ErrorText.Visibility = Visibility.Collapsed;
        RefreshPreview();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!SaveButton.IsEnabled) return;
        try { Result.Save(paths); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = "No se pudo guardar el perfil. Revisá el acceso a la carpeta de datos.";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }
        DialogResult = true;
    }
}
