using Masar.Core;
namespace Masar.App;

/// <summary>The "Select objects" prompt and the selection commands, with AutoCAD's options.</summary>
public sealed partial class CommandLine
{
    const string Options = "Pick objects, or type: Window, Crossing, WPolygon, CPolygon, Fence, ALL, Last, Previous, Group (point group), Remove, Add, Undo, or a layer name. Enter ends.";
    static readonly (string Short, string Name)[] Words = { ("W", "WINDOW"), ("C", "CROSSING"), ("WP", "WPOLYGON"), ("CP", "CPOLYGON"), ("F", "FENCE"), ("ALL", "ALL"), ("L", "LAST"), ("P", "PREVIOUS"), ("G", "GROUP"), ("R", "REMOVE"), ("A", "ADD"), ("U", "UNDO"), ("?", "?") };
    static string? Word(string t) => Ar.Word(t) is var s ? Words.FirstOrDefault(w => w.Short.Equals(s, StringComparison.OrdinalIgnoreCase) || w.Name.Equals(s, StringComparison.OrdinalIgnoreCase)).Name : null;
    /// <summary>True when the text is a complete selection option, so Space may end it.</summary>
    public bool IsOption(string? s) => req is { Select: true } && s != null && Word(s.Trim()) != null;
    bool group;

    void Found(int found, int changed)
    {
        if (req is not { Select: true }) return; int total = doc.Sel.Count + doc.SelPts.Count, same = found - changed; Say($"{found} found" + (view.Removing ? $", {changed} removed" : same > 0 && changed >= 0 ? $" ({same} unchanged)" : "") + $", {total} total");
    }
    void Ask(string s) => Prompt?.Invoke(s);
    void Choice(string s, Req r)
    {
        void Again() => Ask((view.Removing ? "Remove objects" : r.Prompt.TrimEnd(':')) + ":");
        if (group) { group = false; Again(); if (s.Length > 0) ByGroup(s); return; }
        if (view.AreaOn)
        {
            if (s.Length == 0) { view.FinishArea(); Again(); return; } if (Word(s) == "UNDO") { if (!view.AreaUndo()) Say("Nothing to undo in this area."); return; }
            if (ParsePoint(s, view.AreaLast is { } l ? Vtx.Of(l) : null) is { } v) { view.AreaPoint(v.P()); if (!view.AreaOn) Again(); return; }
        }
        if (s.Length == 0) { Finish(new()); return; }
        switch (Word(s))
        {
            case "WINDOW": view.StartArea(PlanView.Kind.Window); Ask("Specify first corner, then opposite corner:"); return;
            case "CROSSING": view.StartArea(PlanView.Kind.Crossing); Ask("Specify first corner, then opposite corner:"); return;
            case "WPOLYGON": view.StartArea(PlanView.Kind.WPolygon); Ask("Specify polygon points, Enter to close [Undo]:"); return;
            case "CPOLYGON": view.StartArea(PlanView.Kind.CPolygon); Ask("Specify polygon points, Enter to close [Undo]:"); return;
            case "FENCE": view.StartArea(PlanView.Kind.Fence); Ask("Specify fence points, Enter to finish [Undo]:"); return;
            case "ALL": Take(doc.P.Entities, doc.P.Points); return;
            case "LAST": { var e = doc.P.Entities.LastOrDefault(x => doc.Usable(x) && view.PickEnts(x)); if (e == null) Say("There is no last object."); else Take(new[] { e }, Array.Empty<SurveyPoint>()); return; }
            case "PREVIOUS": { var e = doc.Previous.E.ToHashSet<Entity>(ReferenceEqualityComparer.Instance); var p = doc.Previous.P.ToHashSet(); if (Take(doc.P.Entities.Where(e.Contains), doc.P.Points.Where(p.Contains)) == 0) Say("There is no previous selection."); return; }
            case "GROUP": if (!view.PickPts) { Say("This command takes drawing objects only, not survey points."); return; } group = true; Ask($"Point group name [{string.Join("/", Names())}]:"); return;
            case "REMOVE": view.Removing = true; Again(); return;
            case "ADD": view.Removing = false; Again(); return;
            case "UNDO": if (!doc.UndoPick()) Say("Nothing to undo in this selection."); else Say($"{doc.Sel.Count + doc.SelPts.Count} total"); return;
            case "?": Say(Options); return;
        }
        // a layer name picks everything on it: the way to separate objects that lie on top of each other
        if (doc.P.Layers.FirstOrDefault(l => l.Name.Equals(s, StringComparison.OrdinalIgnoreCase)) is { } ly) { Take(doc.P.Entities.Where(x => x.Layer == ly.Name), doc.P.Points.Where(x => x.Layer() == ly.Name)); return; }
        Say("Invalid selection. " + Options);
    }
    IEnumerable<string> Names() => doc.P.Groups.Select(g => g.Name).Append(PointGroup.All);
    void ByGroup(string s)
    {
        try { if (doc.P.Group(s) is { } g) Take(Array.Empty<Entity>(), g.Members(doc.P.Points)); else if (s.Equals(PointGroup.All, StringComparison.OrdinalIgnoreCase)) Take(Array.Empty<Entity>(), doc.P.Points); else Say($"There is no point group \"{s}\"."); }
        catch (InvalidDataException e) { Say("Error: " + e.Message); }
    }
    /// <summary>Selects whatever of these the command accepts and the layers allow; returns the number found.</summary>
    int Take(IEnumerable<Entity> e, IEnumerable<SurveyPoint> p)
    {
        var off = doc.P.Layers.Where(l => !l.Visible || l.Locked).Select(l => l.Name).ToHashSet(); var a = e.Where(x => !off.Contains(x.Layer) && view.PickEnts(x)).ToList(); var b = view.PickPts ? p.Where(x => !off.Contains(x.Layer())).ToList() : new(); Found(a.Count + b.Count, doc.Pick(a, b, view.Removing)); return a.Count + b.Count;
    }

    void Selecting()
    {
        Add("SELECT", "SE", async () => { await Get("Select objects", select: true); doc.Remember(doc.Sel, doc.SelPts); Say($"{doc.Sel.Count + doc.SelPts.Count} selected."); });
        Add("SELECTSIMILAR", "SS", async () =>
        {
            if (doc.Sel.Count == 0) { view.PickPts = false; await Get("Select objects of the kinds you want", select: true); } var k = doc.Sel.Select(Like).ToHashSet(); if (k.Count == 0) return;
            doc.Select(doc.P.Entities.Where(x => doc.Usable(x) && k.Contains(Like(x))).ToList(), false); Say($"{doc.Sel.Count} objects of the same type, layer and colour selected."); static (Type, string, string?) Like(Entity e) => (e.GetType(), e.Layer, e.Color);
        });
    }
}
