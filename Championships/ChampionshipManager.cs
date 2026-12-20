using System.Text.Json;
using GPLChamp.Models;

namespace GPLChamp.Championships;

public sealed record ChampionshipInfo(string Name, DateTime CreatedAt);
public sealed record ChampionshipRace(int Number, DateTime ImportedAt, RaceDocument Race);

public sealed class ChampionshipManager
{
    private readonly string _rootDirectory;
    private readonly string _lastChampionshipFile;
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public ChampionshipManager(string? baseDirectory = null)
    {
        var basePath = baseDirectory ?? Environment.CurrentDirectory;
        _rootDirectory = Path.Combine(basePath, "Championships");
        _lastChampionshipFile = Path.Combine(_rootDirectory, "last-championship.txt");
        Directory.CreateDirectory(_rootDirectory);
    }

    public string SelectOrCreate()
    {
        Console.WriteLine("Championnat à gérer :");
        Console.WriteLine("  1 - Nouveau");
        Console.WriteLine("  2 - Spécifique");
        Console.WriteLine("  3 - Dernier");
        Console.Write("Choix : ");

        var choice = Console.ReadLine()?.Trim();
        var directory = choice switch
        {
            "1" => CreateChampionship(),
            "2" => SelectChampionship(),
            "3" => GetLastChampionship(),
            _ => throw new InvalidOperationException("Choix invalide.")
        };

        if (directory is null)
            throw new InvalidOperationException("Aucun championnat sélectionné.");

        File.WriteAllText(_lastChampionshipFile, Path.GetFileName(directory));
        return directory;
    }

    public string SaveRace(string championshipDirectory, RaceDocument race)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(championshipDirectory);
        ArgumentNullException.ThrowIfNull(race);

        var existingFiles = Directory.GetFiles(championshipDirectory, "race-*.json");
        var nextNumber = existingFiles
            .Select(Path.GetFileName)
            .Select(name => name!.Split('-', 3))
            .Where(parts => parts.Length >= 2 && int.TryParse(parts[1], out _))
            .Select(parts => int.Parse(parts[1]))
            .DefaultIfEmpty(0)
            .Max() + 1;

        var fileName = $"race-{nextNumber:D3}-{MakeFileNamePart(race.TrackName)}.json";
        var filePath = Path.Combine(championshipDirectory, fileName);
        var championshipRace = new ChampionshipRace(nextNumber, DateTime.Now, race);
        File.WriteAllText(filePath, JsonSerializer.Serialize(championshipRace, _jsonOptions));
        return filePath;
    }

    public List<ChampionshipRace> LoadRaces(string championshipDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(championshipDirectory);

        var races = new List<ChampionshipRace>();
        foreach (var filePath in Directory.GetFiles(championshipDirectory, "race-*.json"))
        {
            var json = File.ReadAllText(filePath);
            var race = JsonSerializer.Deserialize<ChampionshipRace>(json);
            if (race is not null)
                races.Add(race);
        }

        return races.OrderBy(race => race.Number).ToList();
    }

    private string CreateChampionship()
    {
        Console.Write("Nom du nouveau championnat : ");
        var name = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Le nom du championnat est obligatoire.");

        var folderName = MakeUniqueFolderName(name);
        var directory = Path.Combine(_rootDirectory, folderName);
        Directory.CreateDirectory(directory);

        var info = new ChampionshipInfo(name, DateTime.Now);
        File.WriteAllText(Path.Combine(directory, "championship.json"),
            JsonSerializer.Serialize(info, _jsonOptions));
        return directory;
    }

    private string SelectChampionship()
    {
        var championships = GetChampionships();
        if (championships.Count == 0)
            throw new InvalidOperationException("Aucun championnat existant.");

        Console.WriteLine();
        Console.WriteLine("Championnats disponibles :");
        for (var i = 0; i < championships.Count; i++)
            Console.WriteLine($"  {i + 1} - {championships[i].Info.Name}");

        Console.Write("Numéro du championnat : ");
        if (!int.TryParse(Console.ReadLine(), out var selection) ||
            selection < 1 || selection > championships.Count)
            throw new InvalidOperationException("Sélection invalide.");

        return championships[selection - 1].Directory;
    }

    private string GetLastChampionship()
    {
        if (!File.Exists(_lastChampionshipFile))
            throw new InvalidOperationException("Aucun dernier championnat enregistré.");

        var folderName = File.ReadAllText(_lastChampionshipFile).Trim();
        if (string.IsNullOrWhiteSpace(folderName))
            throw new InvalidOperationException("Aucun dernier championnat enregistré.");

        var directory = Path.Combine(_rootDirectory, folderName);
        if (!File.Exists(Path.Combine(directory, "championship.json")))
            throw new InvalidOperationException("Le dernier championnat enregistré est introuvable.");

        return directory;
    }

    private List<(string Directory, ChampionshipInfo Info)> GetChampionships()
    {
        var result = new List<(string Directory, ChampionshipInfo Info)>();
        foreach (var directory in Directory.GetDirectories(_rootDirectory))
        {
            var file = Path.Combine(directory, "championship.json");
            if (!File.Exists(file))
                continue;

            try
            {
                var info = JsonSerializer.Deserialize<ChampionshipInfo>(File.ReadAllText(file));
                if (info is not null)
                    result.Add((directory, info));
            }
            catch (JsonException)
            {
                // Ignore les dossiers dont les métadonnées sont invalides.
            }
        }

        return result.OrderBy(item => item.Info.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private string MakeUniqueFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var slug = new string(name.Trim()
            .Select(c => invalid.Contains(c) || c == ' ' ? '-' : c).ToArray()).Trim('-');

        if (string.IsNullOrWhiteSpace(slug))
            slug = "Championship";

        var candidate = slug;
        var suffix = 2;
        while (Directory.Exists(Path.Combine(_rootDirectory, candidate)))
            candidate = $"{slug}-{suffix++}";

        return candidate;
    }

    private static string MakeFileNamePart(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var slug = new string(value.Trim()
            .Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray()).Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? "circuit" : slug;
    }
}