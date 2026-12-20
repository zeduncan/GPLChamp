namespace GPLChamp.Models;

/// <summary>
/// Données extraites d'un export HTML de résultats Grand Prix Legends.
/// </summary>
public sealed class RaceDocument
{
    public string TrackName { get; set; } = "";
    public string SessionName { get; set; } = "";
    public string? PlayerName { get; set; }
    public DateOnly? RaceDate { get; set; }
    public string? RaceLength { get; set; }

    public List<PracticeResult> PracticeResults { get; set; } = [];
    public List<GridEntry> Grid { get; set; } = [];
    public List<RaceResult> Results { get; set; } = [];
    public FastestLap? FastestLap { get; set; }
}

public sealed record PracticeResult(
    int Position,
    int CarNumber,
    string DriverName,
    string TeamCode,
    string LapTime);

public sealed record GridEntry(
    int Row,
    int Column,
    int CarNumber,
    int? QualifyingPosition,
    string DriverName,
    string? LapTime);

public sealed record RaceResult(
    int Position,
    int CarNumber,
    string DriverName,
    string TeamCode,
    string ResultText)
{
    public string? QualifyingTime { get; init; }
}

public sealed record FastestLap(
    int CarNumber,
    string DriverName,
    string TeamCode,
    string LapTime);
