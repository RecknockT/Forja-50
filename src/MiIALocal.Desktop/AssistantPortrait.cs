using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MiIALocal.Desktop;

internal sealed record AssistantPortrait(BitmapSource[] Frames, int[] Delays)
{
    internal static byte[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is 0 or > 8388608) throw new InvalidDataException("Elegí una imagen de hasta 8 MiB.");
        var data = new byte[file.Length];
        file.ReadExactly(data);
        return data;
    }

    internal static AssistantPortrait Decode(byte[] data, int maxSide = 320)
    {
        using var stream = new MemoryStream(data, false);
        if (maxSide == 320 && data.AsSpan().StartsWith("GIF8"u8)) return ReadGif(stream);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
        if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder)) throw new InvalidDataException();
        var frame = decoder.Frames[0];
        if (frame.PixelWidth > 8192 || frame.PixelHeight > 8192) throw new InvalidDataException();
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        if (frame.PixelWidth >= frame.PixelHeight) bitmap.DecodePixelWidth = Math.Min(maxSide, frame.PixelWidth);
        else bitmap.DecodePixelHeight = Math.Min(maxSide, frame.PixelHeight);
        bitmap.EndInit();
        bitmap.Freeze();
        return new([bitmap], []);
    }

    // Validar el lienzo, los rectángulos y el coste total antes de pedirle los cuadros a WIC.
    private static AssistantPortrait ReadGif(MemoryStream stream)
    {
        using var reader = new BinaryReader(stream);
        stream.Position = 6;
        int w = reader.ReadUInt16(), h = reader.ReadUInt16();
        if (w is 0 or > 1024 || h is 0 or > 1024) throw new InvalidDataException();
        static int Palette(int flags) => (flags & 128) == 0 ? 0 : 6 << (flags & 7);
        var flags = reader.ReadByte();
        stream.Position += 2 + Palette(flags);
        var areas = new List<Int32Rect>();
        while (true)
        {
            var marker = reader.ReadByte();
            if (marker == 59) break;
            if (marker == 44)
            {
                int x = reader.ReadUInt16(), y = reader.ReadUInt16(), width = reader.ReadUInt16(), height = reader.ReadUInt16();
                if (width == 0 || height == 0 || x + width > w || y + height > h ||
                    areas.Count >= 240 || (areas.Count + 1) * w * h > 16777216)
                    throw new InvalidDataException("El GIF excede el límite de cuadros o de memoria.");
                areas.Add(new(x, y, width, height));
                var table = Palette(reader.ReadByte());
                stream.Position += table + 1;
            }
            else if (marker == 33) reader.ReadByte();
            else throw new InvalidDataException();
            int length;
            while ((length = reader.ReadByte()) != 0) stream.Position += length;
        }
        stream.Position = 0;
        var gif = new GifBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
        if (areas.Count == 0 || gif.Frames.Count != areas.Count) throw new InvalidDataException();
        var frames = new BitmapSource[areas.Count];
        var delays = new int[areas.Count];
        var canvas = new int[w * h];
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = gif.Frames[i];
            var r = areas[i];
            if (frame.PixelWidth != r.Width || frame.PixelHeight != r.Height) throw new InvalidDataException();
            var meta = frame.Metadata as BitmapMetadata;
            int Field(string key) => Convert.ToInt32(meta?.GetQuery("/grctlext/" + key));
            var delay = Field("Delay");
            delays[i] = delay == 0 ? 100 : Math.Max(20, delay * 10);
            var disposal = Field("Disposal");
            var saved = disposal == 3 ? (int[])canvas.Clone() : null;
            var pixels = new int[r.Width * r.Height];
            new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, r.Width * 4, 0);
            for (int y = 0; y < r.Height; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    var pixel = pixels[y * r.Width + x];
                    if (pixel < 0) canvas[(r.Y + y) * w + r.X + x] = pixel;
                }
            var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, canvas, w * 4);
            image.Freeze();
            frames[i] = image;
            if (saved != null) canvas = saved;
            else if (disposal == 2)
                for (int y = r.Y; y < r.Y + r.Height; y++) Array.Clear(canvas, y * w + r.X, r.Width);
        }
        return new(frames, delays);
    }
}
