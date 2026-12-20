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

        foreach (var race in orderedRaces)
        {
            var raceHtml = BuildRaceHtml(race);
            File.WriteAllText(
                Path.Combine(championshipDirectory, GetRaceHtmlFileName(race.Number)),
                raceHtml,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        var html = BuildChampionshipHtml(
            Path.GetFileName(championshipDirectory), orderedRaces, standings, pointsByPosition);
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
                    standing = new DriverStanding(result.DriverName);
                    drivers.Add(result.DriverName, standing);
                }

                standing.Results.Add((race.Number, result.Position, pointsByPosition.GetValueOrDefault(result.Position)));
            }
        }

        foreach (var standing in drivers.Values)
            standing.TotalPoints = standing.Results.Sum(result => result.Points);

        return drivers.Values
            .OrderByDescending(item => item.TotalPoints)
            .ThenBy(item => item, Comparer<DriverStanding>.Create((a, b) =>
                CompareCountback(a, b, pointsByPosition, scoringResultsOnly: true)))
            .ThenBy(item => item, Comparer<DriverStanding>.Create((a, b) =>
                CompareCountback(a, b, pointsByPosition, scoringResultsOnly: false)))
            .ThenBy(item => item.DriverName, StringComparer.CurrentCultureIgnoreCase)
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
        IReadOnlyDictionary<int, int> pointsByPosition)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"fr\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Encode(championshipName)}</title>");
        html.AppendLine(CommonStyles);
        html.AppendLine("</head><body>");
        html.AppendLine($"<h1>{Encode(championshipName)}</h1>");
        html.AppendLine("<table><thead><tr><th>Pos.</th><th class=\"driver\">Pilote</th>");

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

            foreach (var race in races)
            {
                var result = driver.Results.FirstOrDefault(item => item.RaceNumber == race.Number);
                html.AppendLine($"<td>{(result == default ? "–" : result.Points.ToString(CultureInfo.InvariantCulture))}</td>");
            }

            html.AppendLine($"<td class=\"total\">{driver.TotalPoints}</td>");
            html.AppendLine("</tr>");
            previous = driver;
        }

        html.AppendLine("</tbody></table>");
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
body{font-family:Arial,sans-serif;margin:32px;color:#222;background:#f5f6f8}
h1{margin-bottom:24px}
h2{margin-top:30px}
table{border-collapse:collapse;background:white;width:100%;font-size:14px;margin-bottom:20px}
th,td{border:1px solid #d5d9df;padding:8px 10px;text-align:center;white-space:nowrap}
th{background:#26384a;color:white}
th a{color:white}
td.driver,th.driver{text-align:left}
td.total{font-weight:bold;background:#edf1f5}
tr:nth-child(even){background:#f7f8fa}
.note{color:#555;font-size:13px;margin-top:16px}
.metadata{display:grid;grid-template-columns:max-content 1fr;gap:6px 16px}
.metadata dt{font-weight:bold}.metadata dd{margin:0}
</style>
""";

    private sealed class DriverStanding(string driverName)
    {
        public string DriverName { get; } = driverName;
        public List<(int RaceNumber, int Position, int Points)> Results { get; } = [];
        public int TotalPoints { get; set; }
    }
}
