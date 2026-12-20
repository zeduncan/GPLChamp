using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GPLChamp.Models;
using HtmlAgilityPack;

namespace GPLChamp.Import;

/// <summary>
/// Lit les tableaux d'un export HTML Papyrus Grand Prix Legends.
/// L'encodage Latin-1 est celui annoncé par les exports GPL.
/// </summary>
public sealed class GplRaceImporter
{
    private static readonly Regex RaceLengthPattern =
        new(@"Race\\s*Length\\s*:\\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex GridCellPattern =
        new(@"^#(?<car>\\d+)\\s*\\((?<position>\\d+)\\)$", RegexOptions.Compiled);

    public RaceDocument Import(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var document = new HtmlDocument();
        document.Load(filePath, Encoding.Latin1);

        return Import(document);
    }

    public RaceDocument ImportFromHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);

        var document = new HtmlDocument();
        document.LoadHtml(html);

        return Import(document);
    }

    private static RaceDocument Import(HtmlDocument html)
    {
        var race = new RaceDocument();

        ReadHeader(html, race);

        var tables = html.DocumentNode.SelectNodes("//table")?.ToList() ?? [];
        foreach (var table in tables)
        {
            var caption = CleanText(table.SelectSingleNode("./caption")?.InnerText);

            if (caption.Equals("Practice", StringComparison.OrdinalIgnoreCase) ||
                caption.Equals("Practice results", StringComparison.OrdinalIgnoreCase))
                ReadPractice(table, race);
            else if (caption.Equals("Provisional Grid", StringComparison.OrdinalIgnoreCase))
                ReadGrid(table, race);
            else if (caption.Equals("Official Standings", StringComparison.OrdinalIgnoreCase))
                ReadOfficialStandings(table, race);
        }

        if (string.IsNullOrWhiteSpace(race.TrackName))
            throw new InvalidDataException("Le nom du circuit est absent de l'en-tête HTML.");

        if (race.Results.Count == 0)
            throw new InvalidDataException("Aucun résultat trouvé dans le tableau « Official Standings ».");

        return race;
    }

    private static void ReadHeader(HtmlDocument html, RaceDocument race)
    {
        var heading = html.DocumentNode.SelectSingleNode("//h2");
        var headingLines = GetLines(heading);

        if (headingLines.Count > 0)
            race.TrackName = headingLines[0];

        if (headingLines.Count > 1)
            race.SessionName = headingLines[1];

        var subHeading = html.DocumentNode.SelectSingleNode("//h3");
        var subHeadingLines = GetLines(subHeading);

        if (subHeadingLines.Count > 0)
            race.PlayerName = subHeadingLines[0];

        if (subHeadingLines.Count > 1 &&
            DateOnly.TryParseExact(
                subHeadingLines[1],
                ["d/M/yy", "dd/MM/yy", "d/M/yyyy", "dd/MM/yyyy"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            race.RaceDate = date;
        }
    }

    private static void ReadPractice(HtmlNode table, RaceDocument race)
    {
        foreach (var row in GetRows(table))
        {
            var cells = GetCells(row);
            if (cells.Count != 5)
                continue;

            if (!TryReadInt(cells[0], out var position) ||
                !TryReadInt(cells[1], out var carNumber))
                continue;

            race.PracticeResults.Add(new PracticeResult(
                position,
                carNumber,
                CellText(cells[2]),
                CellText(cells[3]),
                CellText(cells[4])));
        }
    }

    private static void ReadGrid(HtmlNode table, RaceDocument race)
    {
        var rows = GetRows(table);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var cells = GetCells(rows[rowIndex]);

            for (var columnIndex = 0; columnIndex < cells.Count; columnIndex++)
            {
                var lines = GetLines(cells[columnIndex]);
                if (lines.Count < 2)
                    continue;

                var match = GridCellPattern.Match(lines[0]);
                if (!match.Success || !int.TryParse(match.Groups["car"].Value, out var carNumber))
                    continue;

                int? qualifyingPosition = int.TryParse(
                    match.Groups["position"].Value, out var parsedPosition)
                    ? parsedPosition
                    : null;

                race.Grid.Add(new GridEntry(
                    rowIndex + 1,
                    columnIndex + 1,
                    carNumber,
                    qualifyingPosition,
                    lines[1],
                    lines.Count > 2 ? lines[2] : null));
            }
        }
    }

    private static void ReadOfficialStandings(HtmlNode table, RaceDocument race)
    {
        var readingFastestLap = false;

        foreach (var row in GetRows(table))
        {
            var header = row.SelectSingleNode("./th");
            if (header is not null)
            {
                var headerText = CellText(header);

                if (headerText.StartsWith("Race Length", StringComparison.OrdinalIgnoreCase))
                {
                    var match = RaceLengthPattern.Match(headerText);
                    race.RaceLength = match.Success
                        ? match.Groups[1].Value
                        : headerText["Race Length:".Length..].Trim();
                    readingFastestLap = false;
                    continue;
                }

                if (headerText.Equals("Fastest Lap", StringComparison.OrdinalIgnoreCase))
                {
                    readingFastestLap = true;
                    continue;
                }
            }

            var cells = GetCells(row);
            if (cells.Count != 5)
                continue;

            if (!TryReadInt(cells[0], out var positionOrBlank) ||
                !TryReadInt(cells[1], out var carNumber))
            {
                // The fastest-lap row has an intentionally blank first cell.
                if (readingFastestLap && string.IsNullOrWhiteSpace(CellText(cells[0])) &&
                    TryReadInt(cells[1], out carNumber))
                {
                    race.FastestLap = new FastestLap(
                        carNumber,
                        CellText(cells[2]),
                        CellText(cells[3]),
                        CellText(cells[4]));
                }

                continue;
            }

            if (readingFastestLap)
            {
                race.FastestLap = new FastestLap(
                    carNumber,
                    CellText(cells[2]),
                    CellText(cells[3]),
                    CellText(cells[4]));
                readingFastestLap = false;
                continue;
            }

            var qualifyingTime = race.PracticeResults
                .FirstOrDefault(entry => entry.CarNumber == carNumber)
                ?.LapTime;

            race.Results.Add(new RaceResult(
                positionOrBlank,
                carNumber,
                CellText(cells[2]),
                CellText(cells[3]),
                CellText(cells[4]))
            {
                QualifyingTime = qualifyingTime
            });
        }
    }

    private static List<HtmlNode> GetRows(HtmlNode table) =>
        table.SelectNodes(".//tr")?.ToList() ?? [];

    private static List<HtmlNode> GetCells(HtmlNode row) =>
        row.SelectNodes("./td|./th")?.ToList() ?? [];

    private static string CellText(HtmlNode cell) => CleanText(cell.InnerText);

    private static string CleanText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        return Regex.Replace(HtmlEntity.DeEntitize(value), @"\\s+", " ").Trim();
    }

    private static List<string> GetLines(HtmlNode? node)
    {
        if (node is null)
            return [];

        var lines = new List<string> { "" };

        void Visit(HtmlNode current)
        {
            foreach (var child in current.ChildNodes)
            {
                if (child.Name.Equals("br", StringComparison.OrdinalIgnoreCase))
                {
                    lines.Add("");
                }
                else if (child.NodeType == HtmlNodeType.Text)
                {
                    lines[^1] += HtmlEntity.DeEntitize(child.InnerText);
                }
                else
                {
                    Visit(child);
                }
            }
        }

        Visit(node);

        return lines
            .Select(CleanText)
            .Where(line => line.Length > 0)
            .ToList();
    }

    private static bool TryReadInt(HtmlNode cell, out int value) =>
        int.TryParse(CellText(cell), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
