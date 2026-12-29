using System.Text.Json;
using Masar.Core;
namespace Masar.App;

/// <summary>Last used choices of the tools, kept per Windows user in all projects.</summary>
public static class Prefs
{
    static readonly string File_ = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masar", "settings.json"); static Dictionary<string, string>? map;
    static Dictionary<string, string> Map { get { if (map == null) try { map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(File_)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } return map ??= new(); } }
    public static string Get(string key, string def) => Map.TryGetValue(key, out var v) && v != null ? v : def;
    public static void Set(string key, string v)
    {
        if (Get(key, "\0") == v) return; Map[key] = v; try { Directory.CreateDirectory(Path.GetDirectoryName(File_)!); File.WriteAllText(File_, JsonSerializer.Serialize(Map)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a choice that is not remembered must not stop the command */ }
    }
}
