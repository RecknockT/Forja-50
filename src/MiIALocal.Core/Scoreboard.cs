using System.Globalization;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

internal static class Scoreboard
{
    internal enum Mode { None, Points, Full, DamageBelow, DamageAbove, Lechear }
    internal sealed record DamageRow(string name, int damage);
    internal sealed record DamageReport(DamageRow[] players, int total);
    internal readonly record struct Request(Mode Mode, int Limit = 0)
    {
        internal static Request None => default;
        internal static Request Points => new(Mode.Points);
        internal static Request Full => new(Mode.Full);
        internal bool DamageOnly => Mode is Mode.DamageBelow or Mode.DamageAbove or Mode.Lechear;
    }

    internal static Request Classify(string question)
    {
        if (Regex.IsMatch(question, @"(?:^|\s|:)\s*(?:@Forjita\s+)?leche[aá]\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))
            return new(Mode.Lechear, 2000);
        var comparison = Regex.Match(question,
            @"\b(menos|más|mas)\s+de\s+([0-9]{1,3}(?:[., ][0-9]{3})+|[0-9]+)\s+(?:de\s+)?(?:daño|damage)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        if (comparison.Success && int.TryParse(Regex.Replace(comparison.Groups[2].Value, @"[., ]", ""),
            NumberStyles.None, CultureInfo.InvariantCulture, out var limit))
            return new(comparison.Groups[1].Value.Equals("menos", StringComparison.OrdinalIgnoreCase)
                ? Mode.DamageBelow : Mode.DamageAbove, limit);
        var words = Regex.Matches(question, @"\p{L}+")
            .Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var points = words.Overlaps(["score", "scores", "puntaje", "puntajes", "puntuación", "puntuaciones"]) ||
            (words.Contains("puntos") && words.Overlaps(["jugadores", "jugador", "usuarios", "equipo", "cada"]));
        if (words.Overlaps(["bajas", "kills", "kill", "eliminaciones", "asistencias"]) ||
            (words.Overlaps(["daño", "damage", "estadísticas"]) &&
             (points || words.Overlaps(["jugadores", "jugador", "usuarios", "equipo", "players", "cada", "player"]))))
            return Request.Full;
        if (points) return Request.Points;
        return words.Overlaps(["marcador", "scoreboard"]) ? Request.Full : Request.None;
    }

    internal static string? Summary(string? table) => Summary(table, Request.Full);

    internal static string? Summary(string? table, Request request) => Summary(table, request, out _);

    internal static string? Summary(string? table, Request request, out DamageReport? report)
    {
        report = null;
        var players = new List<DamageRow>();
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
        var pointsOnly = request == Request.Points;
        var damageOnly = request.DamageOnly;
        if (name < 0 || (pointsOnly ? score < 0 : damage < 0 || (!damageOnly && kills < 0)) ||
            rows[^1][name].ToUpperInvariant() is not ("SQUAD TOTALS" or "TOTAL" or "TOTALES" or "TOTAL DEL EQUIPO"))
            return null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sums = new long[headers.Length];
        var output = new List<string>();
        int[] columns = pointsOnly ? [score] : damageOnly ? [damage] : [kills, damage, score, eliminations, assists];
        for (int i = 2; i < rows.Length; i++)
        {
            var total = i == rows.Length - 1;
            var row = rows[i];
            var player = row[name];
            if (!total && player.ToUpperInvariant() is "SQUAD TOTALS" or "TOTAL" or "TOTALES" or "TOTAL DEL EQUIPO")
                return null;
            if (player.Length is 0 or > 80 || player.Contains('?') || player.Contains('�') ||
                player.Contains('@') || player.Contains('`') || !seen.Add(player)) return null;
            var values = new long[headers.Length];
            foreach (int col in columns)
            {
                if (col < 0) continue;
                if (!int.TryParse(row[col], NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return null;
                if (total && sums[col] != value) return null;
                values[col] = value;
                sums[col] += value;
            }
            if (damageOnly)
            {
                if (request.Mode == Mode.Lechear)
                {
                    if (!total) players.Add(new(player, (int)values[damage]));
                    else if (players.Count <= 8) report = new(players.ToArray(), (int)values[damage]);
                }
                if (!total && (request.Mode == Mode.DamageAbove ? values[damage] > request.Limit : values[damage] < request.Limit))
                    output.Add($"{player} · {values[damage]} de daño");
                continue;
            }
            if (pointsOnly)
            {
                output.Add($"{(total ? "**Total del equipo**" : player)} · {values[score]} puntos");
                continue;
            }
            if (eliminations >= 0 && assists >= 0 && values[kills] + values[assists] != values[eliminations])
                return null;
            var points = score < 0 ? "" : $"{values[score]} puntos · ";
            var unit = values[kills] == 1 ? "baja" : "bajas";
            output.Add($"{(total ? "**Total del equipo**" : player)} · {points}{values[kills]} {unit} · {values[damage]} de daño");
        }
        return output.Count == 0 ? "Ningún jugador cumple esa condición." : string.Join("\n", output);
    }
}
