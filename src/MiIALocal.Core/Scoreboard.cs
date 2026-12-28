using System.Globalization;

namespace MiIALocal.Core;

internal static class Scoreboard
{
    internal static bool Requested(string question)
    {
        var words = question.Split([' ', '\n', '\r', '\t', ',', '.', ':', ';', '¿', '?', '¡', '!'],
            StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return words.Overlaps(["bajas", "kills", "marcador", "scoreboard", "puntajes"]) ||
            (words.Overlaps(["daño", "damage", "score", "puntaje", "estadísticas"]) &&
             words.Overlaps(["jugadores", "jugador", "usuarios", "equipo", "players", "cada", "player"]));
    }

    internal static string? Summary(string? table)
    {
        if (string.IsNullOrWhiteSpace(table)) return null;
        var rows = table.Trim().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim('|').Split('|').Select(cell => cell.Trim().Trim('*').Trim()).ToArray()).ToArray();
        if (rows.Length < 4 || rows.Length > 67 || rows[1].Any(c => c.Trim(':', '-').Length != 0))
            return null;
        var headers = rows[0].Select(c => c.ToUpperInvariant()).ToArray();
        if (rows.Any(r => r.Length != headers.Length) || headers.Distinct().Count() != headers.Length) return null;
        int Column(params string[] names) => Array.FindIndex(headers, names.Contains);
        var name = Column("NAME", "PLAYER", "NOMBRE", "JUGADOR");
        var kills = Column("KILLS", "BAJAS");
        var damage = Column("DAMAGE", "DAÑO");
        var score = Column("SCORE", "PUNTAJE", "PUNTOS");
        var eliminations = Column("ELIMINATIONS", "ELIMINACIONES");
        var assists = Column("ASSISTS", "ASISTENCIAS");
        if (name < 0 || kills < 0 || damage < 0 ||
            rows[^1][name].ToUpperInvariant() is not ("SQUAD TOTALS" or "TOTAL" or "TOTALES" or "TOTAL DEL EQUIPO"))
            return null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sums = new long[headers.Length];
        var output = new List<string>();
        for (int i = 2; i < rows.Length; i++)
        {
            var total = i == rows.Length - 1;
            var row = rows[i];
            var player = row[name];
            if (player.Length is 0 or > 80 || player.Contains('?') || player.Contains('�') ||
                player.Contains('@') || player.Contains('`') || !seen.Add(player)) return null;
            var values = new long[headers.Length];
            foreach (int col in new[] { kills, damage, score, eliminations, assists })
            {
                if (col < 0) continue;
                if (!int.TryParse(row[col], NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return null;
                if (total && sums[col] != value) return null;
                values[col] = value;
                sums[col] += value;
            }
            if (eliminations >= 0 && assists >= 0 && values[kills] + values[assists] != values[eliminations])
                return null;
            var points = score < 0 ? "" : $"{values[score]} puntos · ";
            output.Add($"{(total ? "**Total del equipo**" : player)} · {points}{values[kills]} bajas · {values[damage]} de daño");
        }
        return string.Join("\n", output);
    }
}
