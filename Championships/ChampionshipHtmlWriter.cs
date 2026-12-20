using System.Globalization;
using System.Net;
using System.Text;
using GPLChamp.Models;

namespace GPLChamp.Championships;

public sealed class ChampionshipHtmlWriter
{
    private readonly string _pointsFilePath;

    public ChampionshipHtmlWriter(string? baseDirectory = null)
    {
        _pointsFilePath = Path.Combine(baseDirectory ?? Environment.CurrentDirectory, "points.csv");
    }

    public string Generate(string championshipDirectory, IReadOnlyList<ChampionshipRace> races)
    {
        var orderedRaces = races.OrderBy(item => item.Number).ToList();
        var pointsByPosition = LoadPointsTable();
        var standings = BuildStandings(orderedRaces, pointsByPosition);
        var constructorStandings = BuildConstructorStandings(orderedRaces, pointsByPosition);

        foreach (var race in orderedRaces)
        {
            var raceHtml = BuildRaceHtml(race);
            File.WriteAllText(
                Path.Combine(championshipDirectory, GetRaceHtmlFileName(race.Number)),
                raceHtml,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        var html = BuildChampionshipHtml(
            Path.GetFileName(championshipDirectory), orderedRaces, standings, constructorStandings, pointsByPosition);
        var outputPath = Path.Combine(championshipDirectory, "Championship.html");
        File.WriteAllText(outputPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return outputPath;
    }

    private Dictionary<int, int> LoadPointsTable()
    {
        if (!File.Exists(_pointsFilePath))
        {
            File.WriteAllText(_pointsFilePath,
                "pos;n\n1;9\n2;6\n3;4\n4;3\n5;2\n6;1\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        var points = new Dictionary<int, int>();
        foreach (var line in File.ReadLines(_pointsFilePath).Skip(1))
        {
            var cells = line.Split(';');
            if (cells.Length >= 2 &&
                int.TryParse(cells[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var position) &&
                int.TryParse(cells[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) &&
                position > 0)
            {
                points[position] = value;
            }
        }

        if (points.Count == 0)
            throw new InvalidDataException($"Le barème de points est vide ou invalide : {_pointsFilePath}");

        return points;
    }

    private static List<DriverStanding> BuildStandings(
        IReadOnlyList<ChampionshipRace> races,
        IReadOnlyDictionary<int, int> pointsByPosition)
    {
        var drivers = new Dictionary<string, DriverStanding>(StringComparer.OrdinalIgnoreCase);

        foreach (var race in races)
        {
            foreach (var result in race.Race.Results)
            {
                if (string.IsNullOrWhiteSpace(result.DriverName))
                    continue;

                if (!drivers.TryGetValue(result.DriverName, out var standing))
                {
                    standing = new DriverStanding(result.DriverName, result.TeamCode);
                    drivers.Add(result.DriverName, standing);
                }

                standing.Results.Add((race.Number, result.Position, pointsByPosition.GetValueOrDefault(result.Position)));
            }
        }

        foreach (var standing in drivers.Values)
            standing.TotalPoints = standing.Results.Sum(result => result.Points);

        return drivers.Values
            .OrderBy(item => item, Comparer<DriverStanding>.Create((a, b) =>
                CompareSportingStandings(a, b, pointsByPosition)))
            .ThenBy(item => item.DriverName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<ConstructorStanding> BuildConstructorStandings(
        IReadOnlyList<ChampionshipRace> races,
        IReadOnlyDictionary<int, int> pointsByPosition)
    {
        var pointsByConstructor = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var race in races)
        {
            var raceResultsByConstructor = race.Race.Results
                .Where(result => !string.IsNullOrWhiteSpace(result.TeamCode))
                .GroupBy(result => result.TeamCode.Trim(), StringComparer.OrdinalIgnoreCase);

            foreach (var group in raceResultsByConstructor)
            {
                // A constructor scores only its two best-placed cars in each race.
                var points = group
                    .OrderBy(result => result.Position)
                    .Take(2)
                    .Sum(result => pointsByPosition.GetValueOrDefault(result.Position));

                pointsByConstructor[group.Key] = pointsByConstructor.GetValueOrDefault(group.Key) + points;
            }
        }

        return pointsByConstructor
            .Select(item => new ConstructorStanding(item.Key, item.Value))
            .OrderByDescending(item => item.TotalPoints)
            .ThenBy(item => item.TeamCode, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static int CompareCountback(
        DriverStanding first,
        DriverStanding second,
        IReadOnlyDictionary<int, int> pointsByPosition,
        bool scoringResultsOnly)
    {
        var maxPosition = Math.Max(
            first.Results.Select(result => result.Position).DefaultIfEmpty(0).Max(),
            second.Results.Select(result => result.Position).DefaultIfEmpty(0).Max());

        for (var position = 1; position <= maxPosition; position++)
        {
            if (scoringResultsOnly && pointsByPosition.GetValueOrDefault(position) <= 0)
                continue;

            var firstCount = first.Results.Count(result => result.Position == position);
            var secondCount = second.Results.Count(result => result.Position == position);
            if (firstCount != secondCount)
                return secondCount.CompareTo(firstCount);
        }

        return 0;
    }

    private static string BuildChampionshipHtml(
        string championshipName,
        IReadOnlyList<ChampionshipRace> races,
        IReadOnlyList<DriverStanding> standings,
        IReadOnlyList<ConstructorStanding> constructorStandings,
        IReadOnlyDictionary<int, int> pointsByPosition)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"fr\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Encode(championshipName)}</title>");
        html.AppendLine(CommonStyles);
        html.AppendLine("</head><body>");
        html.AppendLine($"<h1>{Encode(championshipName)}</h1>");
        html.AppendLine("<table><thead><tr><th>Pos.</th><th class=\"driver\">Pilote</th><th>Voiture</th>");

        foreach (var race in races)
        {
            var fileName = GetRaceHtmlFileName(race.Number);
            html.AppendLine($"<th><a href=\"{fileName}\">{race.Number}. {Encode(race.Race.TrackName)}</a></th>");
        }

        html.AppendLine("<th>Total</th></tr></thead><tbody>");

        var currentRank = 0;
        DriverStanding? previous = null;
        for (var index = 0; index < standings.Count; index++)
        {
            var driver = standings[index];
            if (previous is null || CompareSportingStandings(previous, driver, pointsByPosition) != 0)
                currentRank = index + 1;

            html.AppendLine("<tr>");
            html.AppendLine($"<td>{currentRank}</td>");
            html.AppendLine($"<td class=\"driver\">{Encode(driver.DriverName)}</td>");
            html.AppendLine($"<td>{Encode(driver.TeamCode)}</td>");

            foreach (var race in races)
            {
                var result = driver.Results.FirstOrDefault(item => item.RaceNumber == race.Number);
                if (result == default)
                {
                    html.AppendLine("<td>–</td>");
                }
                else
                {
                    html.AppendLine($"<td class=\"race-cell\"><span>{result.Points.ToString(CultureInfo.InvariantCulture)}</span><span class=\"race-tooltip\">P {result.Position}</span></td>");
                }
            }

            html.AppendLine($"<td class=\"total\">{driver.TotalPoints}</td>");
            html.AppendLine("</tr>");
            previous = driver;
        }

        html.AppendLine("</tbody></table>");
        html.AppendLine("<h2>Classement des constructeurs</h2>");
        html.AppendLine("<table><thead><tr><th>Pos.</th><th class=\"driver\">Constructeur</th><th>Points</th></tr></thead><tbody>");
        for (var index = 0; index < constructorStandings.Count; index++)
        {
            var constructor = constructorStandings[index];
            html.AppendLine($"<tr><td>{index + 1}</td><td class=\"driver\">{Encode(constructor.TeamCode)}</td><td class=\"total\">{constructor.TotalPoints}</td></tr>");
        }
        html.AppendLine("</tbody></table>");
        html.AppendLine("<script>document.querySelectorAll('.race-cell').forEach(cell => { const tooltip = cell.querySelector('.race-tooltip'); cell.addEventListener('mousemove', event => { tooltip.style.left = (event.clientX + 12) + 'px'; tooltip.style.top = (event.clientY + 12) + 'px'; }); });</script>");
        html.AppendLine("<p class=\"note\">Les égalités sont départagées par le nombre de places obtenues : d'abord les places ayant rapporté des points, puis toutes les places en cas d'égalité persistante.</p>");
        html.AppendLine("</body></html>");
        return html.ToString();
    }

    private static int CompareSportingStandings(
        DriverStanding first,
        DriverStanding second,
        IReadOnlyDictionary<int, int> pointsByPosition)
    {
        var pointsComparison = second.TotalPoints.CompareTo(first.TotalPoints);
        if (pointsComparison != 0)
            return pointsComparison;

        if (first.TotalPoints == 0)
        {
            var firstPositionSum = first.Results.Sum(result => result.Position);
            var secondPositionSum = second.Results.Sum(result => result.Position);
            return firstPositionSum.CompareTo(secondPositionSum);
        }

        var scoredComparison = CompareCountback(first, second, pointsByPosition, scoringResultsOnly: true);
        if (scoredComparison != 0)
            return scoredComparison;

        return CompareCountback(first, second, pointsByPosition, scoringResultsOnly: false);
    }

    private static string BuildRaceHtml(ChampionshipRace race)
    {
        var document = race.Race;
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"fr\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Encode(document.TrackName)} - Course {race.Number}</title>");
        html.AppendLine(CommonStyles);
        html.AppendLine("</head><body>");
        html.AppendLine("<p><a href=\"Championship.html\">← Retour au championnat</a></p>");
        html.AppendLine($"<h1>{race.Number}. {Encode(document.TrackName)}</h1>");
        html.AppendLine("<dl class=\"metadata\">");
        AddMetadata(html, "Session", document.SessionName);
        AddMetadata(html, "Date", document.RaceDate?.ToString("dd/MM/yyyy") ?? "Inconnue");
        AddMetadata(html, "Pilote joueur", document.PlayerName ?? "Inconnu");
        AddMetadata(html, "Durée", document.RaceLength ?? "Non renseignée");
        AddMetadata(html, "Participants", document.Results.Count.ToString(CultureInfo.InvariantCulture));
        html.AppendLine("</dl>");

        html.AppendLine("<h2>Classement officiel</h2>");
        html.AppendLine("<table><thead><tr><th>Pos.</th><th>N°</th><th class=\"driver\">Pilote</th><th>Équipe</th><th>Qualification</th><th>Résultat</th></tr></thead><tbody>");
        foreach (var result in document.Results.OrderBy(item => item.Position))
        {
            html.AppendLine($"<tr><td>{result.Position}</td><td>{result.CarNumber}</td><td class=\"driver\">{Encode(result.DriverName)}</td><td>{Encode(result.TeamCode)}</td><td>{Encode(result.QualifyingTime ?? "–")}</td><td>{Encode(result.ResultText)}</td></tr>");
        }
        html.AppendLine("</tbody></table>");

        if (document.FastestLap is not null)
        {
            var lap = document.FastestLap;
            html.AppendLine($"<p class=\"note\">Meilleur tour : #{lap.CarNumber} {Encode(lap.DriverName)} ({Encode(lap.TeamCode)}) — {Encode(lap.LapTime)}</p>");
        }

        if (document.PracticeResults.Count > 0)
        {
            html.AppendLine("<h2>Essais</h2>");
            html.AppendLine("<table><thead><tr><th>Pos.</th><th>N°</th><th class=\"driver\">Pilote</th><th>Équipe</th><th>Temps</th></tr></thead><tbody>");
            foreach (var result in document.PracticeResults.OrderBy(item => item.Position))
                html.AppendLine($"<tr><td>{result.Position}</td><td>{result.CarNumber}</td><td class=\"driver\">{Encode(result.DriverName)}</td><td>{Encode(result.TeamCode)}</td><td>{Encode(result.LapTime)}</td></tr>");
            html.AppendLine("</tbody></table>");
        }

        if (document.Grid.Count > 0)
        {
            html.AppendLine("<h2>Grille de départ</h2>");
            html.AppendLine("<table><thead><tr><th>Position</th><th>N°</th><th class=\"driver\">Pilote</th><th>Temps</th></tr></thead><tbody>");
            foreach (var entry in document.Grid.OrderBy(item => item.Row).ThenBy(item => item.Column))
                html.AppendLine($"<tr><td>{entry.QualifyingPosition?.ToString(CultureInfo.InvariantCulture) ?? "–"}</td><td>{entry.CarNumber}</td><td class=\"driver\">{Encode(entry.DriverName)}</td><td>{Encode(entry.LapTime ?? "–")}</td></tr>");
            html.AppendLine("</tbody></table>");
        }

        html.AppendLine("</body></html>");
        return html.ToString();
    }

    private static void AddMetadata(StringBuilder html, string label, string value) =>
        html.AppendLine($"<dt>{Encode(label)}</dt><dd>{Encode(value)}</dd>");

    private static string GetRaceHtmlFileName(int number) => $"race-{number:D3}.html";

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private const string CommonStyles = """
<style>
:root{
    color-scheme:light;
    --paper:#eee5d2;
    --paper-light:#f7f1e5;
    --ink:#29271f;
    --muted:#756d5d;
    --green:#234536;
    --green-dark:#172f25;
    --red:#8b3c32;
    --gold:#b18a4d;
    --rule:#c9bda6;
}
*{box-sizing:border-box}
body{
    max-width:1400px;
    margin:36px auto;
    padding:30px 34px;
    color:var(--ink);
    background:
        repeating-linear-gradient(0deg,rgba(100,75,35,.018) 0,rgba(100,75,35,.018) 1px,transparent 1px,transparent 4px),
        var(--paper);
    border-top:7px solid var(--green);
    border-bottom:3px solid var(--gold);
    font-family:Georgia,"Times New Roman",serif;
    line-height:1.5;
}
h1{
    margin:0 0 28px;
    padding:0 0 14px;
    color:var(--green-dark);
    border-bottom:2px solid var(--gold);
    font-size:clamp(28px,4vw,40px);
    font-weight:normal;
    letter-spacing:.045em;
    text-transform:uppercase;
}
h1:after{
    content:"GRAND PRIX LEGENDS  •  MOTOR RACING";
    display:block;
    margin-top:7px;
    color:var(--muted);
    font: bold 10px/1.4 Arial,sans-serif;
    letter-spacing:.2em;
}
h2{
    margin:32px 0 12px;
    padding-bottom:6px;
    color:var(--green);
    border-bottom:1px solid var(--rule);
    font-size:21px;
    font-weight:normal;
}
a{color:var(--red);text-decoration:none}
a:hover{text-decoration:underline;color:var(--green)}
body>p:first-child{margin:0 0 20px;font: bold 12px Arial,sans-serif;letter-spacing:.04em}
table{
    width:100%;
    margin:0 0 24px;
    border-collapse:collapse;
    background:var(--paper-light);
    font:13px/1.4 Arial,sans-serif;
    font-variant-numeric:tabular-nums;
    box-shadow:0 2px 7px rgba(48,38,22,.08);
}
th,td{
    padding:9px 11px;
    border-bottom:1px solid #d9cfbc;
    text-align:center;
    white-space:nowrap;
}
th{
    color:#f7f1e5;
    background:var(--green);
    border-color:var(--green-dark);
    font-size:11px;
    letter-spacing:.06em;
    text-transform:uppercase;
}
th a{color:#f7f1e5}
th a:hover{color:#e4c78e}
td{color:#38352d}
tbody tr:nth-child(even){background:#eee7d9}
tbody tr:hover{background:#e5dcc9}
td.driver,th.driver{text-align:left}
td.total{font-weight:bold;color:var(--green-dark);background:#e4ddcb}
td.race-cell{position:relative;cursor:help}
.race-tooltip{
    position:fixed;
    left:0;
    top:0;
    z-index:20;
    padding:6px 10px;
    color:#f7f1e5;
    background:var(--green-dark);
    border:1px solid var(--gold);
    border-radius:3px;
    box-shadow:0 3px 9px rgba(0,0,0,.22);
    font:12px/1.3 Arial,sans-serif;
    white-space:nowrap;
    opacity:0;
    visibility:hidden;
    transition:opacity .15s ease,visibility .15s;
    pointer-events:none;
}
td.race-cell:hover .race-tooltip,
td.race-cell:focus-within .race-tooltip{
    opacity:1;
    visibility:visible;
}
.note{
    margin:18px 0;
    padding:10px 14px;
    color:var(--muted);
    background:rgba(255,255,255,.28);
    border-left:3px solid var(--gold);
    font:12px/1.6 Arial,sans-serif;
}
.metadata{
    display:grid;
    grid-template-columns:max-content 1fr;
    gap:6px 16px;
    margin:0 0 24px;
    padding:15px 18px;
    background:rgba(255,255,255,.3);
    border:1px solid var(--rule);
    font:13px Arial,sans-serif;
}
.metadata dt{color:var(--green);font-weight:bold}
.metadata dd{margin:0}
@media(max-width:700px){
    body{margin:0;padding:20px 12px}
    table{font-size:12px}
    th,td{padding:7px 8px}
    body{overflow-x:auto}
}
</style>
""";

    private sealed class DriverStanding(string driverName, string teamCode)
    {
        public string DriverName { get; } = driverName;
        public string TeamCode { get; } = teamCode;
        public List<(int RaceNumber, int Position, int Points)> Results { get; } = [];
        public int TotalPoints { get; set; }
    }

    private sealed record ConstructorStanding(string TeamCode, int TotalPoints);
}
