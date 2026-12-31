// Prueba aislada. No se incluye en el proyecto de producción.
global using System;
global using System.Collections.Generic;
global using System.Linq;
using MiIALocal.Core;
#if MARCADOR
using static MiIALocal.Core.Scoreboard;
#endif
using System.Text.Json;

var failures = new List<string>();
int checks = 0;
void Check(bool ok, string label)
{
    checks++;
    if (!ok) failures.Add(label);
}

#if FORMATOS
foreach (bool ltx in new[] {false, true})
foreach (bool detail in new[] {false, true})
{
    int step = ltx ? 32 : 16, limit = ltx ? 1280 : 832;
    int budget = ltx ? 921600 : detail ? 460800 : 331776;
    int scale = Enumerable.Range(1, limit).Last(x => x % step == 0 &&
        4 * x <= limit && 12 * x * x <= budget);
    foreach (int f in new[] {-1, 0, 1, 2, 3, 4, 5})
    {
        var landscape = ltx ? (1280, 704) : detail ? (832, 480) : (768, 448);
        int side = ltx ? 960 : detail ? 672 : 576;
        var expected = f switch {
            1 => landscape, 2 => (landscape.Item2, landscape.Item1),
            3 => (4*scale, 3*scale), 4 => (3*scale, 4*scale), _ => (side, side)
        };
        Check(VisualAnimation.Dimensions(f, detail, ltx) == expected, $"{f}-{detail}-{ltx}");
    }
}
#else
const string table = "NAME|DAMAGE\n---|---\nAna|1999\nBen|2000\nCris|2001\nTOTAL|6000";
const string a = "Ana · 1999 de daño", b = "Ben · 2000 de daño", c = "Cris · 2001 de daño";
foreach (var (phrase, mode, limit, summary) in new[] {
    ("al menos 2.000 de daño", "DamageAtLeast", 2000, b+"\n"+c),
    ("AL MENOS 2,000 DAMAGE", "DamageAtLeast", 2000, b+"\n"+c),
    ("como máximo 2 000 daño", "DamageAtMost", 2000, a+"\n"+b),
    ("COMO MAXIMO 2000 DE DAMAGE", "DamageAtMost", 2000, a+"\n"+b),
    ("al menos 0 daño", "DamageAtLeast", 0, a+"\n"+b+"\n"+c),
    ("como máximo 2147483647 daño", "DamageAtMost", int.MaxValue, a+"\n"+b+"\n"+c),
    ("como máximo 0 daño", "DamageAtMost", 0, "Ningún jugador cumple esa condición."),
    ("al menos 2147483647 daño", "DamageAtLeast", int.MaxValue, "Ningún jugador cumple esa condición."),
    ("más de 2000 daño", "DamageAbove", 2000, c),
    ("menos de 2.000 daño", "DamageBelow", 2000, a)
})
{
    var q = Classify(phrase);
    Check(q.Mode.ToString() == mode && q.Limit == limit && q.DamageOnly, "parse " + phrase);
    Check(Summary(table, q) == summary, "format " + phrase);
    Check(Summary(table.Replace("6000","6001"), q) == null, "total " + phrase);
}
Check((int)Mode.Lechear == 5 && (int)Mode.DamageBelow == 3 && (int)Mode.DamageAbove == 4, "enum");
Check(Classify("marcador").Mode == Mode.Full && Classify("puntaje").Mode == Mode.Points, "old modes");
#endif
Console.WriteLine(JsonSerializer.Serialize(new {checks, failures}));
