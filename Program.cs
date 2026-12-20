using GPLChamp.Championships;
using GPLChamp.Import;

Console.WriteLine("GPLChamp - Gestion des championnats Grand Prix Legends");
Console.WriteLine();

string championshipDirectory;
var championshipManager = new ChampionshipManager();

try
{
    championshipDirectory = championshipManager.SelectOrCreate();
    Console.WriteLine();
    Console.WriteLine($"Championnat sélectionné : {Path.GetFileName(championshipDirectory)}");
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Erreur de sélection du championnat : {exception.Message}");
    Environment.ExitCode = 1;
    return;
}

Console.WriteLine();
var lastPathFile = Path.Combine(Environment.CurrentDirectory, "last-export-path.txt");

Console.Write("Chemin du fichier export HTML (Entrée pour reprendre le précédent) : ");

var inputPath = Console.ReadLine()?.Trim().Trim('"');
string? filePath;

if (string.IsNullOrWhiteSpace(inputPath))
{
    filePath = File.Exists(lastPathFile)
        ? File.ReadAllText(lastPathFile).Trim()
        : null;

    if (string.IsNullOrWhiteSpace(filePath))
    {
        Console.Error.WriteLine("Aucun chemin précédent enregistré.");
        Environment.ExitCode = 1;
        return;
    }
}
else
{
    filePath = Path.GetFullPath(inputPath, Environment.CurrentDirectory);
}

if (!File.Exists(filePath))
{
    Console.Error.WriteLine($"Fichier introuvable : {filePath}");
    Environment.ExitCode = 1;
    return;
}

if (!string.IsNullOrWhiteSpace(inputPath))
    File.WriteAllText(lastPathFile, filePath);

try
{
    var race = new GplRaceImporter().Import(filePath);
    var savedRacePath = championshipManager.SaveRace(championshipDirectory, race);

    Console.WriteLine();
    Console.WriteLine($"Course enregistrée : {Path.GetFileName(savedRacePath)}");
    Console.WriteLine($"Circuit       : {race.TrackName}");
    Console.WriteLine($"Session       : {race.SessionName}");
    Console.WriteLine($"Date          : {race.RaceDate?.ToString("dd/MM/yyyy") ?? "inconnue"}");
    Console.WriteLine($"Pilote joueur : {race.PlayerName ?? "inconnu"}");
    Console.WriteLine($"Course        : {race.RaceLength ?? "non renseignée"}");
    Console.WriteLine($"Participants  : {race.Results.Count}");
    Console.WriteLine();

    Console.WriteLine("Classement officiel");
    Console.WriteLine("-------------------");
    Console.WriteLine($"{"Pos.",4} {"N°",4} {"Pilote",-22} {"Éq.",-4} {"Qualif.",-10} Résultat");
    Console.WriteLine(new string('-', 76));

    foreach (var result in race.Results)
    {
        Console.WriteLine(
            $"{result.Position,4} {result.CarNumber,4} {result.DriverName,-22} {result.TeamCode,-4} {result.QualifyingTime ?? "-", -10} {result.ResultText}");
    }

    if (race.FastestLap is not null)
    {
        Console.WriteLine();
        Console.WriteLine(
            $"Meilleur tour : #{race.FastestLap.CarNumber} {race.FastestLap.DriverName} ({race.FastestLap.TeamCode}) - {race.FastestLap.LapTime}");
    }

    Console.WriteLine();
    Console.WriteLine($"Essais : {race.PracticeResults.Count} pilotes | Grille : {race.Grid.Count} pilotes");

    var savedRaces = championshipManager.LoadRaces(championshipDirectory);
    var championshipPath = new ChampionshipHtmlWriter().Generate(championshipDirectory, savedRaces);

    Console.WriteLine();
    Console.WriteLine($"Courses prises en compte : {savedRaces.Count}");
    Console.WriteLine($"Classement championnat : {championshipPath}");
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Erreur d'import, d'enregistrement ou de calcul du championnat : {exception.Message}");
    Environment.ExitCode = 1;
}
