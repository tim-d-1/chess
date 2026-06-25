using System.Text.Json;

namespace Server.Engine;

public static class PieceDefinitionLoader
{
    private static readonly Dictionary<string, PieceDefinition> _definitions = new(StringComparer.OrdinalIgnoreCase);

    static PieceDefinitionLoader()
    {
        LoadDefinitions();
    }

    public static void LoadDefinitions()
    {
        string baseDir = AppContext.BaseDirectory;
        string definitionsDir = Path.Combine(baseDir, "Definitions");
        if (!Directory.Exists(definitionsDir))
        {
            definitionsDir = Path.Combine(Directory.GetCurrentDirectory(), "Definitions");
        }

        Console.WriteLine($"[PieceDefinitionLoader] BaseDir: {baseDir}, CurrentDir: {Directory.GetCurrentDirectory()}");
        Console.WriteLine($"[PieceDefinitionLoader] Loading definitions from: {definitionsDir}");

        if (Directory.Exists(definitionsDir))
        {
            var files = Directory.GetFiles(definitionsDir, "*.json");
            Console.WriteLine($"[PieceDefinitionLoader] Found {files.Length} json files.");
            foreach (var file in files)
            {
                try
                {
                    var content = File.ReadAllText(file);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var def = JsonSerializer.Deserialize<PieceDefinition>(content, options);
                    if (def != null)
                    {
                        _definitions[def.Name] = def;
                        Console.WriteLine($"[PieceDefinitionLoader] Successfully loaded piece: '{def.Name}'. Vectors: {def.Vectors?.Count}, MoveOnly: {def.MoveOnlyVectors?.Count}, CaptureOnly: {def.CaptureOnlyVectors?.Count}");
                    }
                    else
                    {
                        Console.WriteLine($"[PieceDefinitionLoader] Deserialized null from {file}");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[PieceDefinitionLoader] ERROR parsing {file}: {ex}");
                    throw new Exception($"Failed to parse piece definition from {file}: {ex.Message}", ex);
                }
            }
        }
        else
        {
            Console.WriteLine($"[PieceDefinitionLoader] Directory does not exist: {definitionsDir}");
        }
    }

    public static IEnumerable<string> LoadedKeys => _definitions.Keys;

    public static PieceDefinition? GetDefinition(string type)
    {
        if (_definitions.TryGetValue(type, out var def))
        {
            return def;
        }
        return null;
    }
}
