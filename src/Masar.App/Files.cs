using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

/// <summary>Several files open at once, each on a tab. One file is in the Doc; the others are parked whole, so going back to one computes nothing again.</summary>
public sealed partial class MainWindow
{
    /// <summary>One tab. State is null while its file is the one shown. From = the drawing it was read from, when that is not where it is saved. Fit = zoom to all of it when it is first seen.</summary>
    sealed class OpenFile { public Doc.Parked? State; public Look? Seen; public string? From; public int No; public bool Fit; }
    /// <summary>What the window shows of a file.</summary>
    sealed record Look(object? Plan, Ctx? Ctx, string? Sheet, int View, int Section, (string, int)? Maxed, List<Pair>? Pairs);
    readonly List<OpenFile> files = new() { new() { No = 1 } }; int at; string filesFor = ""; readonly StackPanel fileTabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 }; readonly ScrollViewer fileRoll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    string? PathOf(OpenFile f) => f.State == null ? doc.Path : f.State.Path; bool DirtyOf(OpenFile f) => f.State?.Dirty ?? doc.Dirty; bool AnyDirty => files.Any(DirtyOf);
    string NameOf(OpenFile f) => (PathOf(f) ?? f.From) is { } p ? Path.GetFileName(p) : f.No == 1 ? "Untitled" : $"Untitled {f.No}";
    static bool Same(string? a, string b) => a != null && Path.GetFullPath(a).Equals(Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    /// <summary>The tab a file is open on; -1 = none. A drawing that was only read counts too, until it is saved under a name.</summary>
    int FileAt(string p) => files.FindIndex(f => Same(PathOf(f) ?? f.From, p));
    /// <summary>Two tabs must not be saved to one file: the second would wipe out the first.</summary>
    void OnlyHere(string p) { int i = files.FindIndex(f => Same(PathOf(f), p)); Need(i < 0 || i == at, $"{Path.GetFileName(p)} is open on another tab. Close it first or choose another name."); }

    Control FileBar()
    {
        fileRoll.Content = fileTabs; fileRoll.AddHandler(PointerWheelChangedEvent, (_, e) => { fileRoll.Offset = fileRoll.Offset.WithX(Math.Max(0, fileRoll.Offset.X - e.Delta.Y * 60)); e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        return new Border { Child = fileRoll, Background = Ui.Bg, Padding = new(6, 3, 6, 0) };
    }
    void ShowFiles()
    {
        var key = at + "\n" + string.Join("\n", files.Select(f => $"{NameOf(f)}|{PathOf(f)}|{DirtyOf(f)}")); if (key == filesFor) return; filesFor = key; fileTabs.Children.Clear();
        foreach (var f in files)
        {
            bool on = f.State == null; var x = new Button { Content = "×", FontSize = 13, Padding = new(5, 0), MinHeight = 18, Background = Brushes.Transparent, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center, Focusable = false }; ToolTip.SetTip(x, "Close this file (Ctrl+F4)"); x.Click += (_, e) => { e.Handled = true; Outside(() => CloseFiles(q => q == f)); };
            var t = Ui.Txt((DirtyOf(f) ? "* " : "") + NameOf(f), on ? Brushes.White : Ui.Dim, 12); t.TextWrapping = TextWrapping.NoWrap; t.VerticalAlignment = VerticalAlignment.Center; t.MaxWidth = 220; t.TextTrimming = TextTrimming.CharacterEllipsis;
            var b = new Border { Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { t, x } }, Padding = new(12, 3, 4, 3), Background = on ? Ui.Panel : Brushes.Transparent, BorderBrush = on ? Ui.Accent : Brushes.Transparent, BorderThickness = new(0, 2, 0, 0), CornerRadius = new(4, 4, 0, 0), Cursor = new Cursor(StandardCursorType.Hand) };
            ToolTip.SetTip(b, PathOf(f) ?? (f.From is { } o ? $"Read from {o}; not saved as a Masar project" : "Not saved yet"));
            b.PointerPressed += (_, e) => { var k = e.GetCurrentPoint(b).Properties; if (k.IsMiddleButtonPressed) { e.Handled = true; Outside(() => CloseFiles(q => q == f)); } else if (k.IsLeftButtonPressed) { e.Handled = true; GoFile(files.IndexOf(f)); } };
            MenuItem I(string h, Func<Task> a) { var i = new MenuItem { Header = h }; i.Click += (_, _) => Outside(a); return i; }
            b.ContextMenu = new() { ItemsSource = new[] { I("Save", async () => { Swap(files.IndexOf(f)); await Save(false); }), I("Close", () => CloseFiles(q => q == f)), I("Close the others", () => CloseFiles(q => q != f)), I("Close all", () => CloseFiles(_ => true)) } }; fileTabs.Children.Add(b); if (on) Dispatcher.UIThread.Post(b.BringIntoView, DispatcherPriority.Background);
        }
        var add = new Button { Content = "+", FontSize = 13, Padding = new(9, 0), MinHeight = 20, Background = Brushes.Transparent, Focusable = false }; ToolTip.SetTip(add, "New file (Ctrl+N)"); add.Click += (_, _) => Outside(() => { NewFile(); return Task.CompletedTask; }); fileTabs.Children.Add(add);
    }

    /// <summary>For the tabs, which can be clicked at any time: a command at its prompt is cancelled and let finish, one that works or a file being closed is not disturbed.</summary>
    async Task<bool> Quiet()
    {
        if (cmd.Busy && (cmd.AtPrompt || sheet.Asking)) { cmd.Cancel(); for (int i = 0; i < 100 && cmd.Busy; i++) await Task.Delay(10); } if (cmd.Busy) Say("Wait for the command to finish first."); return !cmd.Busy;
    }
    async void Outside(Func<Task> f)
    {
        if (asking) return; asking = true;
        try
        {
            if (await Quiet()) { input.Text = ""; await f(); }
        }
        catch (OperationCanceledException) { Say("*Cancel*"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Say("Error: " + e.Message); }
        finally { asking = false; input.Focus(); }
    }
    void GoFile(int i) { if (i != at && i >= 0) Outside(() => { Swap(i); return Task.CompletedTask; }); }

    /// <summary>Puts the shown file away with all that is seen of it.</summary>
    void Park()
    {
        plan.CancelArea(); sheet.Commit(); var f = files[at]; var n = sheet.IsVisible ? sheet.Name : null; int v = views.SelectedIndex; var c = ctx; f.Seen = new(plan.Seen, c, n, v, sect.Index, maxed, lastPairs); if (sheet.IsVisible) ShowLayout(null); f.State = doc.Leave();
    }
    /// <summary>Nothing of the last file may stay on the screen or in a command.</summary>
    void Bare() { start.IsVisible = false; ctx = null; plan.Glow = null; treeAt = null; treeFor = tabsFor = "\0"; roadsWere = 0; kindPick = null; vtxAt = 0; maxed = null; lastPairs = null; sect.Index = 0; ShowObjTab(false); }
    void Swap(int i)
    {
        if (i == at || i < 0 || i >= files.Count) return; if (files[at].State == null) Park(); Bare(); at = i; var f = files[i]; var s = f.Seen; var d = f.State!; f.State = null; f.Seen = null; lastPath = d.Path; plan.Seen = s?.Plan; ctx = s?.Ctx; maxed = s?.Maxed; lastPairs = s?.Pairs; sect.Index = s?.Section ?? 0;
        doc.Enter(d); if (s?.Sheet is { } n && doc.P.Layouts.Any(l => l.Name == n)) ShowLayout(n); if (s != null) views.SelectedIndex = s.View; prof.Fit(); prof.InvalidateVisual(); FitNew();
    }
    void FitNew() { var f = files[at]; if (f.Fit) Dispatcher.UIThread.Post(() => { if (f.Fit && f == files[at]) { f.Fit = false; plan.ZoomAll(); } }, DispatcherPriority.Background); }
    /// <summary>Shows a file that was just made or read, on a tab of its own. An untouched empty one gives up its place.</summary>
    void Loaded_(Project p, string? path, string? from = null)
    {
        if (!doc.Blank) { Park(); int no = Enumerable.Range(1, files.Count + 1).First(k => files.All(f => f.No != k || PathOf(f) != null || f.From != null)); files.Add(new() { No = no }); at = files.Count - 1; }
        Bare(); if (sheet.IsVisible) ShowLayout(null); files[at].From = from; files[at].Fit = true; plan.Seen = null; lastPath = null; doc.Renew(); if (path != null || p.Entities.Count + p.Points.Count + p.Roads.Count > 0) doc.Load(p, path); FitNew();
    }
    void NewFile() { if (doc.Blank) { start.IsVisible = false; Say("This file is new and empty already."); return; } Loaded_(new(), null); Say($"{NameOf(files[at])}: a new file. Ctrl+Tab goes from one file to the next."); }
    async Task OpenOne(string p) { if (FileAt(p) is >= 0 and var i) { Swap(i); start.IsVisible = false; Say($"{Path.GetFileName(p)} is open already."); return; } if (Drawing(p)) await AddDrawing(p, true); else await OpenProject(p); }

    /// <summary>Asks about each file with changes, showing it. False = the person changed their mind; then nothing is closed.</summary>
    async Task<bool> SafeAll(Func<OpenFile, bool> which)
    {
        var was = files[at]; foreach (var f in files.Where(which).Where(DirtyOf).OrderBy(f => f != was).ToList()) { Swap(files.IndexOf(f)); if (!await Safe()) { Swap(files.IndexOf(was)); return false; } } Swap(files.IndexOf(was)); return true;
    }
    async Task CloseFiles(Func<OpenFile, bool> which)
    {
        var gone = files.Where(which).ToList(); if (gone.Count == 0) return; if (files.Count == 1 && doc.Blank) { Say("No file is open. QUIT closes the program."); return; }
        if (!await SafeAll(gone.Contains)) { Say("Still open."); return; } var names = string.Join(", ", gone.Take(5).Select(NameOf)) + (gone.Count > 5 ? ", ..." : "");
        if (gone.Count == files.Count) { Bare(); if (sheet.IsVisible) ShowLayout(null); files.Clear(); files.Add(new() { No = 1 }); at = 0; plan.Seen = null; lastPath = null; doc.Renew(); StartPage(); }
        else
        {
            if (gone.Contains(files[at])) { int i = Enumerable.Range(1, files.Count).SelectMany(d => new[] { at + d, at - d }).First(k => k >= 0 && k < files.Count && !gone.Contains(files[k])); Swap(i); }
            var now = files[at]; files.RemoveAll(gone.Contains); at = files.IndexOf(now); ShowFiles();
        }
        Say($"{names} {(gone.Count == 1 ? "is" : "are")} closed. OPEN opens another; QUIT closes the program.");
    }
    void RegisterFiles()
    {
        cmd.Add("CLOSE", "", () => { var f = files[at]; return CloseFiles(q => q == f); }); cmd.Add("CLOSEALL", "", () => CloseFiles(_ => true)); cmd.Add("CLOSEALLOTHER", "", () => { var f = files[at]; return CloseFiles(q => q != f); });
        cmd.Add("SAVEALL", "", async () =>
        {
            var was = files[at]; int n = 0; try { foreach (var f in files.Where(DirtyOf).ToList()) { Swap(files.IndexOf(f)); if (!await Save(false)) break; if (!doc.Dirty) n++; } } finally { Swap(files.IndexOf(was)); }
            int left = files.Count(DirtyOf); Say($"{n} file(s) saved." + (left > 0 ? $" {left} still have changes that are not saved as a project." : ""));
        });
        foreach (var (k, t) in new[] { ("CLOSE", "Close this file, the program stays open"), ("CLOSEALL", "Close all open files"), ("CLOSEALLOTHER", "Close all files except this one"), ("SAVEALL", "Save every open file that has changes") }) cmd.Tips[k] = t;
    }
}
