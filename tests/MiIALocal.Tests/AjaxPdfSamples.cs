using System.IO;
using SkiaSharp;

internal static class AjaxPdfSamples
{
    public static string Create(string root, params string[] pages)
    {
        var path = Path.Combine(root, Guid.NewGuid() + ".pdf");
        using var output = File.Create(path);
        using var doc = SKDocument.CreatePdf(output);
        using var font = new SKFont(SKTypeface.Default, 19);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        foreach (var kind in pages)
        {
            var canvas = doc.BeginPage(600, 480);
            void Print(string value, int x, int y) => canvas.DrawText(value, x, y, SKTextAlign.Left, font, ink);
            switch (kind)
            {
                case "scan":
                    using (var bitmap = new SKBitmap(600, 480))
                    using (var scan = new SKCanvas(bitmap))
                    {
                        scan.Clear(SKColors.White);
                        scan.DrawText("Pedido 7824", 45, 90, SKTextAlign.Left, font, ink);
                        scan.DrawText("Destino: Rosario", 45, 135, SKTextAlign.Left, font, ink);
                        using var paint = new SKPaint { Color = SKColors.Red };
                        scan.DrawCircle(275, 260, 60, paint);
                        canvas.DrawBitmap(bitmap, 0, 0);
                    }
                    break;
                case "table":
                    Print("Producto", 50, 50); Print("Unidades", 245, 50); Print("Precio", 420, 50);
                    Print("Peras", 50, 95); Print("19", 245, 95); Print("410", 420, 95);
                    Print("Manzanas", 50, 140); Print("37", 245, 140); Print("850", 420, 140);
                    break;
                case "blank": break;
                case "long":
                    for (int i = 0; i < 17; i++) Print("Resumen de entregas semanales al centro de ventas.", 10, 28 + i * 25);
                    break;
                default: Print(kind, 40, 80); break;
            }
            doc.EndPage();
        }
        doc.Close();
        return path;
    }
}
