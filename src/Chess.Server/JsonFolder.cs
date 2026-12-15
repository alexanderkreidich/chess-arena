using System.Text.Json;
using Chess.Protocol;

namespace Chess.Server;

/// <summary>Папка с записями: одна запись — один JSON-файл.</summary>
public sealed class JsonFolder<T>(string path)
{
    public IEnumerable<T> LoadAll() => Directory.CreateDirectory(path)
        .EnumerateFiles("*.json")
        .Select(file => JsonSerializer.Deserialize<T>(File.ReadAllText(file.FullName), ChessJson.Options)!);

    /// <summary>Пишет через временный файл: сбой посреди записи не испортит старую версию.</summary>
    public void Save(string id, T item)
    {
        File.WriteAllText(PathOf(id) + ".tmp", JsonSerializer.Serialize(item, ChessJson.Options));
        File.Move(PathOf(id) + ".tmp", PathOf(id), overwrite: true);
    }

    public void Delete(string id) => File.Delete(PathOf(id));

    private string PathOf(string id) => Path.Combine(path, id + ".json");
}
