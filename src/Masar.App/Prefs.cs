using System.Text.Json;
using Masar.Core;
namespace Masar.App;

/// <summary>Last used choices of the tools, kept per Windows user in all projects.</summary>
public static class Prefs
{
    /// <summary>The edition for children keeps its own settings, so it changes nothing in the other one.</summary>
#if KIDS
    public const string Folder = "MasarKids", App = "Masar Kids";
#else
    public const string Folder = "Masar", App = "Masar";
#endif
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Folder); static readonly string File_ = Path.Combine(Dir, "settings.json"); static Dictionary<string, string>? map;
    static Dictionary<string, string> Map { get { if (map == null) try { map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(File_)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } return map ??= new(); } }
    public static string Get(string key, string def) => Map.TryGetValue(key, out var v) && v != null ? v : def;
    /// <summary>A remembered number; a value that cannot be read (typed with Arabic digits, hand-edited, from another version) falls back instead of stopping the program.</summary>
    public static double Num(string key, double def) => Ui.Num(Get(key, ""), out var v) ? v : def;
    public static int Int(string key, int def) => Ui.Num(Get(key, ""), out var v) ? (int)v : def;
    /// <summary>Keeps the full text of an unexpected error beside the settings, for a bug report; never throws.</summary>
    public static void Log(Exception e) { try { var d = Path.GetDirectoryName(File_)!; Directory.CreateDirectory(d); File.AppendAllText(Path.Combine(d, "error.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Geo.Inv) + " " + e + "\n\n"); } catch { } }
    public static void Set(string key, string v)
    {
        if (Get(key, "\0") == v) return; Map[key] = v; try { Directory.CreateDirectory(Path.GetDirectoryName(File_)!); var tmp = File_ + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(Map)); File.Move(tmp, File_, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a choice that is not remembered must not stop the command */ }
    }
}
