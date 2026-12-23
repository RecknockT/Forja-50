using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MiIALocal.Core;
using Path = System.IO.Path;

namespace MiIALocal.Desktop;

internal sealed record LocalProfile(string Name = "", string? Photo = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Environment.UserName : Name.Trim();

    private static string FileName(AppPaths paths) => Path.Combine(paths.Root, "preferences", "profile.json");
    internal void Save(AppPaths paths) => AppPaths.AtomicWrite(FileName(paths), JsonSerializer.Serialize(this));
    internal static LocalProfile Load(AppPaths paths)
    {
        try
        {
            var file = new FileInfo(FileName(paths));
            if (file.Exists && file.Length < 1024 * 1024)
                return JsonSerializer.Deserialize<LocalProfile>(File.ReadAllText(file.FullName)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }

    internal Grid Avatar(double size)
    {
        var grid = new Grid { Width = size, Height = size };
        var circle = new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(32, 130, 97)) };
        grid.Children.Add(circle);
        if (Photo is { Length: > 0 })
        {
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(Photo));
                var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                circle.Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                return grid;
            }
            catch (Exception e) when (e is FormatException or IOException or ArgumentException or NotSupportedException
                or System.Runtime.InteropServices.COMException) { }
        }
        grid.Children.Add(new TextBlock
        {
            Text = StringInfo.GetNextTextElement(DisplayName).ToUpper(CultureInfo.CurrentCulture),
            Foreground = Brushes.White, FontSize = size * .47, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        });
        return grid;
    }

    internal static string ReadPhoto(string file)
    {
        using var source = File.OpenRead(file);
        if (source.Length > 20 * 1024 * 1024) throw new InvalidDataException("Elegí una imagen de hasta 20 MB.");
        var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder or BmpBitmapDecoder))
            throw new InvalidDataException("Elegí una imagen PNG, JPG o BMP.");
        var frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > 64_000_000)
            throw new InvalidDataException("Elegí una imagen de hasta 64 megapíxeles.");

        // Bake the centered crop and orientation into a small PNG without source metadata.
        var orientation = decoder is JpegBitmapDecoder && frame.Metadata is BitmapMetadata meta &&
            meta.GetQuery("/app1/ifd/{ushort=274}") is ushort value ? value : 1;
        var angle = orientation switch { 3 or 4 => 180, 6 or 7 => 90, 5 or 8 => 270, _ => 0 };
        const int side = 192;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new RotateTransform(angle, side / 2, side / 2));
            if (orientation is 2 or 4 or 5 or 7) dc.PushTransform(new ScaleTransform(-1, 1, side / 2, side / 2));
            dc.DrawRectangle(new ImageBrush(frame) { Stretch = Stretch.UniformToFill }, null, new Rect(0,0,side,side));
        }
        var bitmap = new RenderTargetBitmap(side, side, 96,96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return Convert.ToBase64String(output.ToArray());
    }
}
