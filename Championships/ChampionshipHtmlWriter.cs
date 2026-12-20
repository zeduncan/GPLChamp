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
        var pointsByPosition = LoadPointsTable();
        var drivers = BuildStandings(races, pointsByPosition);
        var html = BuildHtml(Path.GetFileName(championshipDirectory), races, drivers);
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
        var totals = new Dictionary<string, DriverStanding>(StringComparer.OrdinalIgnoreCase);

        foreach (var race in races.OrderBy(item => item.Number))
        {
            var racePoints = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var result in race.Race.Results)
            {
                if (string.IsNullOrWhiteSpace(result.DriverName))
                    continue;

                var points = pointsByPosition.GetValueOrDefault(result.Position);
                racePoints[result.DriverName] = points;
            }

            foreach (var driverName in racePoints.Keys)
            {
                if (!totals.TryGetValue(driverName, out var standing))
                {
                    standing = new DriverStanding(driverName);
                    totals.Add(driverName, standing);
                }

                standing.PointsByRace[race.Number] = racePoints[driverName];
            }
        }

        foreach (var standing in totals.Values)
            standing.TotalPoints = standing.PointsByRace.Values.Sum();

        return totals.Values
            .OrderByDescending(item => item.TotalPoints)
            .ThenBy(item => item.DriverName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string BuildHtml(
        string championshipName,
        IReadOnlyList<ChampionshipRace> races,
        IReadOnlyList<DriverStanding> standings)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>");
        html.AppendLine("<html lang=\"fr\"><head><meta charset=\"utf-8\">");
        html.AppendLine($"<title>{Encode(championshipName)}</title>");
        html.AppendLine("""
<style>
body{font-family:Arial,sans-serif;margin:32px;color:#222;background:#f5f6f8}
h1{margin-bottom:24px}
table{border-collapse:collapse;background:white;width:100%;font-size:14px}
th,td{border:1px solid #d5d9df;padding:8px 10px;text-align:center;white-space:nowrap}
th{background:#26384a;color:white}
th.driver,td.driver{text-align:left}
td.total{font-weight:bold;background:#edf1f5}
tr:nth-child(even){background:#f7f8fa}
.note{color:#555;font-size:13px;margin-top:16px}
</style></head><body>
""");
        html.AppendLine($"<h1>{Encode(championshipName)}</h1>");
        html.AppendLine("<table><thead><tr><th>Pos.</th><th class=\"driver\">Pilote</th>");

        foreach (var race in races.OrderBy(item => item.Number))
            html.AppendLine($"<th>{race.Number}. {Encode(race.Race.TrackName)}</th>");

        html.AppendLine("<th>Total</th></tr></thead><tbody>");

        var previousPoints = int.MinValue;
        var currentRank = 0;
        for (var index = 0; index < standings.Count; index++)
        {
            var driver = standings[index];
            if (driver.TotalPoints != previousPoints)
                currentRank = index + 1;
            previousPoints = driver.TotalPoints;

            html.AppendLine("<tr>");
            html.AppendLine($"<td>{currentRank}</td>");
            html.AppendLine($"<td class=\"driver\">{Encode(driver.DriverName)}</td>");

            foreach (var race in races.OrderBy(item => item.Number))
            {
                var value = driver.PointsByRace.GetValueOrDefault(race.Number);
                html.AppendLine($"<td>{value}</td>");
            }

            html.AppendLine($"<td class=\"total\">{driver.TotalPoints}</td>");
            html.AppendLine("</tr>");
        }

        html.AppendLine("</tbody></table>");
        html.AppendLine("<p class=\"note\">Les pilotes à égalité de points partagent le même rang. L'ordre alphabétique est utilisé uniquement pour l'affichage.</p>");
        html.AppendLine("</body></html>");
        return html.ToString();
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private sealed class DriverStanding(string driverName)
    {
        public string DriverName { get; } = driverName;
        public Dictionary<int, int> PointsByRace { get; } = [];
        public int TotalPoints { get; set; }
    }
}
