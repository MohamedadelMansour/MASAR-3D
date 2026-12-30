using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;
namespace Masar.Tests;

/// <summary>The word lists of the Arabic edition.</summary>
public class ArabicTests
{
    static string App([CallerFilePath] string me = "") => Path.Combine(Path.GetDirectoryName(me)!, "../../src/Masar.App");
    static string[][] Read(string name) => File.ReadAllLines(Path.Combine(App(), "Arabic", name)).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToArray();
    static string Fold(string s) => Regex.Replace(s, "[-_]", "").Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ة', 'ه').Replace('ى', 'ي').Replace('ؤ', 'و').Replace('ئ', 'ي').ToLowerInvariant();

    [Fact] public void Texts_KeepTheirPlaceholders()
    {
        static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Order());
        foreach (var l in Read("texts.tsv")) { Assert.True(l.Length == 2 && l[1].Trim() != "", l[0]); Assert.True(Holes(l[0]) == Holes(l[1]), l[0]); }
    }
    [Fact] public void Texts_AreListedOnce() => Assert.Empty(Read("texts.tsv").GroupBy(l => l[0]).Where(g => g.Count() > 1).Select(g => g.Key));
    [Fact] public void Commands_HaveOneMeaning_AndNoSpaces()
    {
        var all = Read("commands.tsv").SelectMany(l => l[1].Split(' ').Select(w => (w, l[0]))).ToList(); Assert.DoesNotContain(all, x => x.w == "");
        Assert.Empty(all.GroupBy(x => Fold(x.w)).Where(g => g.Select(x => x.Item2).Distinct().Count() > 1).Select(g => g.Key));
    }
    [Fact] public void EveryCommand_HasAnArabicName()
    {
        var have = Read("commands.tsv").Select(l => l[0]).ToHashSet();         Assert.Empty(Directory.GetFiles(App(), "*.cs").Where(f => Path.GetFileName(f) != "Kids.cs").SelectMany(f => Regex.Matches(File.ReadAllText(f), "\\bAdd\\(\"([A-Z0-9]+)\"").Select(m => m.Groups[1].Value)).Distinct().Where(c => !have.Contains(c)));
    }
}
