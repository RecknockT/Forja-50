using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public sealed record MatchAlert(int Team, int Minutes, string Event = "", string Title = "",
    DateTimeOffset? Kickoff = null, DateTimeOffset Checked = default)
{
    public string Club => Team == 16 ? "River Plate" : "Selección argentina";
    public string Display => $"{(Title.Length > 0 ? Title : Club)} · " +
        (Kickoff is {} at ? $"{at.LocalDateTime:dd/MM/yyyy HH:mm}" : "horario pendiente") + $" · {Minutes} min antes";
    public static MatchAlert? Parse(string input)
    {
        var match = Regex.Match(AjaxContext.Normalize(input.Trim()).TrimEnd('.','!','?'),
            @"^(?:avisame|recordame|recuerdame) (\d{1,3}) (?:minutos?|min) antes (?:del (?:proximo )?partido de |de que juegue )(?:la )?(river(?: plate)?|(?:seleccion(?: argentina)?|argentina))$");
        return match.Success && int.TryParse(match.Groups[1].Value,out var min) && min>0
            ? new(match.Groups[2].Value.StartsWith("river") ? 16 : 202,min) : null;
    }

    public async Task<MatchAlert> RefreshAsync(CancellationToken ct)
    {
        if (Team is not (16 or 202)) throw new InvalidDataException();
        var json = await OfficialCatalog.FetchAsync($"https://site.api.espn.com/apis/site/v2/sports/soccer/all/teams/{Team}/schedule?fixture=true",ct);
        return Resolve(json,DateTimeOffset.UtcNow);
    }

    internal MatchAlert Resolve(string json, DateTimeOffset now)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var teamId=Team.ToString(CultureInfo.InvariantCulture);
        if (root.GetProperty("team").GetProperty("id").GetString()!=teamId) throw new InvalidDataException();
        var updated=this with { Checked=now, Kickoff=null };
        DateTimeOffset? first=null;
        foreach(var item in root.GetProperty("events").EnumerateArray())
        {
            var id=item.GetProperty("id").GetString();
            if (string.IsNullOrEmpty(id) || Event.Length>0 && Event!=id) continue;
            var competition=item.GetProperty("competitions")[0];
            var status=competition.GetProperty("status").GetProperty("type");
            if (status.GetProperty("name").GetString()!="STATUS_SCHEDULED") continue;
            var teams=competition.GetProperty("competitors").EnumerateArray().Select(t=>t.GetProperty("team")).ToArray();
            if (teams.Length!=2 || !teams.Any(t=>t.GetProperty("id").GetString()==teamId)) continue;
            var date=item.GetProperty("date").GetString();
            if (date==null || !date.EndsWith('Z') || !DateTimeOffset.TryParse(date,CultureInfo.InvariantCulture,DateTimeStyles.None,out var time)
                || time<=now || first<=time) continue;
            first=time;
            var valid=competition.TryGetProperty("timeValid",out var confirmed) && confirmed.ValueKind==JsonValueKind.True &&
                !(status.TryGetProperty("detail",out var detail) && detail.GetString()?.Contains("TBD",StringComparison.OrdinalIgnoreCase)==true);
            var title=string.Join(" vs. ",teams.Select(t=>t.GetProperty("displayName").GetString()));
            updated=updated with { Event=id,Title=title,Kickoff=valid ? time : null };
        }
        return updated;
    }
}
