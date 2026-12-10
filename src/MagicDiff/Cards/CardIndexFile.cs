using System.Text.Json;

namespace MagicDiff.Cards;

/// <summary>
/// Saves the card index to a small JSON file and loads it back. See docs/player-log.md, under
/// "Building the index".
/// </summary>
public static class CardIndexFile
{
    public static void Save(string path, StoredCardIndex index)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        var options = new JsonSerializerOptions
        {
            WriteIndented = true
        };
        
        JsonSerializer.Serialize(file, index, options);
    }

    public static StoredCardIndex? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<StoredCardIndex>(json: File.ReadAllText(path));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
