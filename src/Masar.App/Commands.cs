using Masar.Core;
namespace Masar.App;

public readonly record struct Ans(Vtx? P = null, double? Num = null, string? Key = null, string? Text = null) { public bool Empty => P == null && Num == null && Key == null && Text == null; }

/// <summary>AutoCAD-style command line: commands await points, numbers or keywords typed or picked.</summary>
public sealed partial class CommandLine
{
    sealed record Req(string Prompt, Vtx? Base, string[] Keys, bool Num, bool Text, bool Select, TaskCompletionSource<Ans> Done, bool Angle = false);
    readonly Doc doc; readonly PlanView view; readonly Dictionary<string, (string Name, Func<Task> Run)> table = new(); Req? req; string? lastCmd; bool running; int run;
    public event Action<string>? Log, Started; public event Action<string>? Prompt; public bool Busy => running; /// <summary>The command waits for an answer, so it can be cancelled.</summary>
    public bool AtPrompt => req != null; public bool Waiting => req is { Text: false }; public bool WantsWords => req?.Text == true; public bool WantsText => req is { Text: true } or { Select: true };

    public CommandLine(Doc d, PlanView v) { doc = d; view = v; v.Clicked += p => { if (req is { Select: false, Text: false }) Finish(new(p)); }; v.Picked += Found; Drawing(); Selecting(); Dynamics(); d.GetView = () => v.Look; d.SetView = x => v.Look = ((Pt, double, double))x; }
    public void Add(string name, string aliases, Func<Task> run) { names[name] = aliases.Split(' ', StringSplitOptions.RemoveEmptyEntries); foreach (var a in (name + " " + aliases).Split(' ', StringSplitOptions.RemoveEmptyEntries)) table[a] = (name, run); }
    public void Say(string s) => Log?.Invoke(s);
    readonly List<string> recent = new(); /// <summary>Commands used last, newest first.</summary>
    public IReadOnlyList<string> Recent => recent;
    static readonly Dictionary<string, string> Osnap = new(StringComparer.OrdinalIgnoreCase) { ["END"] = "end", ["MID"] = "mid", ["CEN"] = "center", ["QUA"] = "quad", ["INT"] = "int", ["NOD"] = "node", ["PER"] = "perp", ["TAN"] = "tan", ["NEA"] = "near", ["NON"] = "none" };

    /// <summary>The sheet takes some commands for itself, gives up its own question, and gets what is typed while it asks.</summary>
    public Func<string, string>? Map; public Func<bool>? Drop; public Action<string>? Typed_;
    public async void Run(string cmd)
    {
        cmd = Ar.Cmd(cmd);
        if (Map != null && table.TryGetValue(cmd.ToUpperInvariant(), out var m)) cmd = Map(m.Name);
        if (!table.TryGetValue(cmd.ToUpperInvariant(), out var c)) { Say($"Unknown command \"{cmd}\"."); return; }
        if (running && !(req == null && Drop?.Invoke() == true)) { if (req == null) { Say("Finish the open dialog first."); return; } Cancel(); } int id = ++run; running = true; view.CancelArea(); lastCmd = c.Name; recent.Remove(c.Name); recent.Insert(0, c.Name); if (recent.Count > 10) recent.RemoveAt(10); Say("Command: " + c.Name); Started?.Invoke(c.Name);
        try { await c.Run(); } catch (OperationCanceledException) { Say("*Cancel*"); }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException or UnauthorizedAccessException or FormatException or System.Xml.XmlException or System.Text.Json.JsonException or InvalidOperationException) { Say("Error: " + e.Message); }
        finally { if (id == run) { running = false; req = null; Idle(); view.OrthoBase = null; view.Refresh(); Prompt?.Invoke("Command:"); } }
    }
    void Idle() { group = false; view.CancelArea(); view.Picking = view.PickLocked = view.Removing = false; view.SnapOnly = null; view.PickEnts = _ => true; view.PickPts = true; view.Preview = null; }
    public void Cancel() { if (req == null && Drop?.Invoke() == true) return; if (req == null && view.CancelArea()) return; var r = req; req = null; Idle(); doc.Select(Array.Empty<Entity>(), false); r?.Done.TrySetCanceled(); } // nothing stays selected, or the next command would act on it unasked
    void Finish(Ans a) { var r = req; req = null; Idle(); r?.Done.TrySetResult(a); }

    public void Submit(string s)
    {
        s = s.Trim(); if (req is not { } r) { if (running) { Typed_?.Invoke(s); return; } if (s.Length > 0) Run(s); else if (lastCmd != null) Run(lastCmd); return; }
        if (r.Text) { Finish(new(Text: s)); return; }
        s = Ar.In(s);
        if (r.Select) { Choice(s, r); return; }
        if (s.Length == 0) { Finish(new()); return; }
        // the capitals of an option are enough: X for eXit
        if ((r.Keys.FirstOrDefault(k => string.Concat(k.Where(char.IsUpper)).Equals(s, StringComparison.OrdinalIgnoreCase)) ?? r.Keys.FirstOrDefault(k => k.StartsWith(s, StringComparison.OrdinalIgnoreCase))) is { } key) { Finish(new(Key: key)); return; }
        if (Ar.Key(r.Keys, s) is { } word) { Finish(new(Key: word)); return; }
        if (r.Num && Ui.Num(s, out var n)) { Finish(new(Num: n)); return; }
        s = Ar.Word(s);
        if (Osnap.TryGetValue(s, out var once)) { view.SnapOnly = once; view.Retrack(); Say($"Next point: {once} only."); return; }
        if (ParsePoint(s, r.Base, Dyn) is { } p) { if (Dyn && r.Base != null && Typed.Read(s, r.Base?.P(), true, DynRel) is { Pair: true, Polar: false, From: not null }) Say(FormattableString.Invariant($"From the last point: E {p.X:0.000}   N {p.Y:0.000}   (#x,y for absolute)")); Finish(new(p)); return; } Say($"\"{s}\" is not valid here. {r.Prompt}");
    }
    Vtx? ParsePoint(string s, Vtx? b, bool dyn = false) => Typed.Read(s, b is { } k ? view.ToUcs(k).P() : null, dyn, DynRel)?.Point(view.ToUcs(view.Cursor)) is { } p ? view.FromUcs(p) : null;

    /// <summary>One selection step of a tool; objects already selected are used only when fresh is false. Empty = Enter without picking.</summary>
    public async Task<(List<Entity> E, List<SurveyPoint> P)> Choose(string prompt, Func<Entity, bool>? ents, bool pts, bool fresh = false)
    {
        var ok = ents ?? (_ => false); if (fresh || !doc.Sel.Any(ok) && !(pts && doc.SelPts.Count > 0)) { doc.Select(Array.Empty<Entity>(), false); view.PickEnts = ok; view.PickPts = pts; view.PickLocked = true; await Get(prompt, select: true); }
        var r = (doc.P.Entities.Where(e => doc.Sel.Contains(e) && ok(e)).ToList(), pts ? doc.P.Points.Where(doc.SelPts.Contains).ToList() : new()); if (r.Item1.Count + r.Item2.Count > 0) doc.Remember(r.Item1, r.Item2); doc.Select(Array.Empty<Entity>(), false); return r;
    }
    /// <summary>Height of a text: metres, or mm on paper that follow the drawing scale.</summary>
    public async Task<(double H, double? Mm)> TextHeight(Vtx? p = null)
    {
        while (true)
        {
            bool paper = Prefs.Get("TEXT_BY", "Model") == "Paper"; var key = paper ? "TEXT_MM" : "TEXT_H"; var was = Prefs.Num(key, 2.5); var r = await Get(paper ? $"Specify text height in mm on paper, scale 1:{Ui.N(doc.P.Scale)} <{Ui.N(was)}>" : $"Specify text height in metres <{Ui.N(was)}>", p, num: true, keys: new[] { paper ? "Model" : "Paper" });
            if (r.Key != null) { Prefs.Set("TEXT_BY", r.Key); continue; } var h = r.Num ?? was; if (h <= 0) throw new InvalidDataException("Height must be positive."); Prefs.Set(key, h.ToString("R", Geo.Inv)); return paper ? (doc.P.Mm(h), h) : (h, null);
        }
    }
    public Task<Ans> Get(string prompt, Vtx? b = null, Func<Vtx, IEnumerable<Entity>>? preview = null, string[]? keys = null, bool num = false, bool text = false, bool select = false, bool angle = false)
    {
        var full = prompt + (keys is { Length: > 0 } ? $" [{string.Join("/", keys)}]" : "") + ":"; req = new(full, b, keys ?? Array.Empty<string>(), num, text, select, new(TaskCreationOptions.RunContinuationsAsynchronously), angle);
        if (select) { doc.NewPick(); view.PickLocked = true; } view.Picking = !select && !text; view.OrthoBase = b?.P(); view.Preview = preview; view.Refresh(); Prompt?.Invoke(full); return req.Done.Task;
    }
    public async Task<Vtx> Point(string prompt, Vtx? b = null, Func<Vtx, IEnumerable<Entity>>? pv = null) { while (true) if ((await Get(prompt, b, pv)).P is { } p) return p; else Say("A point is required (Esc cancels)."); }
    internal static Entity[] Line(Vtx a, Vtx b) => new Entity[] { new LineEnt(a, b) };
    internal async Task<List<Entity>> Pick()
    {
        if (doc.Sel.Count == 0) { view.PickPts = false; await Get("Select objects", select: true); } if (doc.Sel.Count == 0) throw new OperationCanceledException(); var l = doc.P.Entities.Where(doc.Sel.Contains).ToList(); Say($"{l.Count} object(s) selected." + (doc.SelPts.Count > 0 ? $" {doc.SelPts.Count} survey point(s) are left as they are: this command does not change measured points." : "")); doc.Remember(l, Array.Empty<SurveyPoint>()); return l;
    }
    internal void Put(string name, params Entity[] e) => doc.Edit(name, p => p.Entities.AddRange(e.Select(x => x with { Layer = doc.Current })));
    internal void Swap(string name, List<Entity> from, Func<Entity, Entity> f, bool keep = false)
    {
        var made = from.Select(f).ToList(); var map = new Dictionary<Entity, Entity>(ReferenceEqualityComparer.Instance); for (int i = 0; i < from.Count; i++) map[from[i]] = made[i];
        doc.Edit(name, p => { if (keep) p.Entities.AddRange(made); else for (int i = 0; i < p.Entities.Count; i++) if (map.TryGetValue(p.Entities[i], out var n)) p.Entities[i] = n; }); doc.Remember(keep ? from : made, Array.Empty<SurveyPoint>()); doc.Select(Array.Empty<Entity>(), false);
    }
    internal IEnumerable<Entity> Vis => doc.P.Entities.Where(e => doc.P.Layers.FirstOrDefault(l => l.Name == e.Layer)?.Visible ?? true);
    IEnumerable<Entity> Ghost(List<Entity> s, Xf m) => s.Take(300).Select(e => e.Apply(m));

    void Drawing()
    {
        Add("LINE", "L", async () => { var a = await Point("Specify first point"); while (true) { var s = a; var r = await Get("Specify next point", a, q => Line(s, q)); if (r.P is not { } b) return; if (a.P().Dist(b.P()) < 1e-9) continue; Put("Line", new LineEnt(a, b)); a = b; } });
        Add("PLINE", "PL", async () =>
        {
            var v = new List<Vtx> { await Point("Specify start point") };
            while (true)
            {
                var r = await Get("Specify next point", v[^1], q => new[] { new PolyEnt(v.Append(q).ToArray()) }, v.Count > 2 ? new[] { "Close", "Undo" } : v.Count > 1 ? new[] { "Undo" } : null);
                if (r.P is { } p) { if (p.P().Dist(v[^1].P()) > 1e-9) v.Add(p); continue; } if (r.Key == "Undo") { v.RemoveAt(v.Count - 1); continue; } if (v.Count > 1) Put("Polyline", new PolyEnt(v.ToArray(), r.Key == "Close")); return;
            }
        });
        Add("RECTANG", "REC", async () => { var a = await Point("Specify first corner"); var b = await Point("Specify opposite corner", a, q => new[] { new PolyEnt(view.UcsRect(a, q), true) }); Pt d = view.ToUcs(b).P() - view.ToUcs(a).P(); if (Math.Abs(d.X) > 1e-9 && Math.Abs(d.Y) > 1e-9) Put("Rectangle", new PolyEnt(view.UcsRect(a, b), true)); });
        Add("CIRCLE", "C", async () => { var c = await Point("Specify center point"); var r = await Get("Specify radius", c, q => new Entity[] { new CircleEnt(c, Math.Max(1e-9, c.P().Dist(q.P()))) }, num: true); var R = r.Num ?? (r.P is { } p ? c.P().Dist(p.P()) : 0); if (R > 0) Put("Circle", new CircleEnt(c, R)); else Say("Radius must be positive."); });
        Add("ARC", "A", async () => { var a = await Point("Specify start point"); var b = await Point("Specify second point", a, q => Line(a, q)); var c = await Point("Specify end point", b, q => ArcEnt.Through(a.P(), b.P(), q.P()) is { } x ? new Entity[] { x } : Line(a, q)); if (ArcEnt.Through(a.P(), b.P(), c.P()) is { } arc) Put("Arc", arc); else Say("The three points are on one line."); });
        Add("TEXT", "DT", async () => { var p = await Point("Specify start point"); var (h, mm) = await TextHeight(p); var a = (await Get("Specify rotation angle <0>", p, num: true, angle: true)).Num ?? 0; var t = (await Get("Enter text", text: true)).Text; if (!string.IsNullOrWhiteSpace(t)) Put("Text", new TextEnt(p, h, a * Math.PI / 180, t) { Font = doc.TextFont, Paper = mm }); });
        Add("ERASE", "E DELETE", async () =>
        {
            if (doc.Sel.Count + doc.SelPts.Count == 0) await Get("Select objects", select: true); var k = new HashSet<Entity>(doc.Sel, ReferenceEqualityComparer.Instance); var q = doc.SelPts.ToHashSet(); if (k.Count + q.Count == 0) throw new OperationCanceledException();
            doc.Edit("Erase", p => { p.Entities.RemoveAll(k.Contains); p.Points.RemoveAll(q.Contains); }); Say($"Erased {k.Count} object(s)" + (q.Count > 0 ? $" and {q.Count} survey point(s)" : "") + ". UNDO restores them.");
        });
        async Task Shift(bool copy)
        {
            var s = await Pick(); var a = await Point("Specify base point"); IEnumerable<Entity> G(Vtx q) => Ghost(s, Xf.Move(q.P() - a.P()));
            do { var r = await Get("Specify second point", a, G); if (r.P is not { } b) return; Swap(copy ? "Copy" : "Move", s, e => e.Apply(Xf.Move(b.P() - a.P())), copy); } while (copy);
        }
        Add("MOVE", "M", () => Shift(false)); Add("COPY", "CO CP", () => Shift(true));
        Add("ROTATE", "RO", async () => { var s = await Pick(); var o = await Point("Specify base point"); var r = await Get("Specify rotation angle (degrees)", o, q => Ghost(s, Xf.Rotate(o.P(), (q.P() - o.P()).Angle())), num: true, angle: true); double? a = r.Num * Math.PI / 180 ?? (r.P is { } p ? (p.P() - o.P()).Angle() : null); if (a is { } t) Swap("Rotate", s, e => e.Apply(Xf.Rotate(o.P(), t))); });
        Add("ALIGN", "AL", async () =>
        {
            var s = await Pick(); var a1 = await Point("Specify first source point"); var b1 = await Point("Specify first destination point", a1, q => Ghost(s, Xf.Move(q.P() - a1.P())).Concat(Line(a1, q)));
            Vtx a2; while (true) { var r = await Get("Specify second source point (Enter = move only)", a1, q => Line(a1, q).Concat(Line(a1, b1))); if (r.P is not { } p) { Swap("Align", s, e => e.Apply(Xf.Move(b1.P() - a1.P()))); Say("Moved without rotation."); return; } if (p.P().Dist(a1.P()) > 1e-6) { a2 = p; break; } Say("Pick a point different from the first source point."); }
            Vtx b2; while (true) { b2 = await Point("Specify second destination point", b1, q => (q.P().Dist(b1.P()) < 1e-6 ? s : Ghost(s, Xf.Align(a1.P(), b1.P(), a2.P(), q.P(), false))).Concat(Line(b1, q))); if (b2.P().Dist(b1.P()) > 1e-6) break; Say("Pick a point different from the first destination point."); }
            double la = a1.P().Dist(a2.P()), lb = b1.P().Dist(b2.P()); Say(FormattableString.Invariant($"Distance between points: source {la:0.000}, destination {lb:0.000}, difference {lb - la:+0.000;-0.000;0.000} m."));
            var k = (await Get("Scale objects to fit the points? <No>", keys: new[] { "Yes", "No" })).Key == "Yes"; var m = Xf.Align(a1.P(), b1.P(), a2.P(), b2.P(), k); Swap("Align", s, e => e.Apply(m)); var t = (m.Angle(0) * 180 / Math.PI + 540) % 360 - 180;
            Say(FormattableString.Invariant($"Aligned {s.Count} object(s): rotation {t:0.0000}°, scale {m.Scale():0.000000}.") + (k ? "" : FormattableString.Invariant($" The second point misses its target by {Math.Abs(lb - la):0.000} m.")));
        });
        Add("SCALE", "SC", async () => { var s = await Pick(); var o = await Point("Specify base point"); var r = await Get("Specify scale factor", num: true); if (r.Num is > 0 and { } k) Swap("Scale", s, e => e.Apply(Xf.ScaleBy(o.P(), k))); else Say("Scale factor must be one positive number, such as 2.5."); });
        Add("MIRROR", "MI", async () => { var s = await Pick(); var a = await Point("First point of mirror line"); var b = await Point("Second point of mirror line", a, q => q.P().Dist(a.P()) < 1e-9 ? s : Ghost(s, Xf.Mirror(a.P(), q.P()))); if (a.P().Dist(b.P()) < 1e-9) return; var r = await Get("Erase source objects? <No>", keys: new[] { "Yes", "No" }); Swap("Mirror", s, e => e.Apply(Xf.Mirror(a.P(), b.P())), r.Key != "Yes"); });
        Add("OFFSET", "O", async () =>
        {
            if ((await Get("Specify offset distance", num: true)).Num is not (> 0 and { } d)) { Say("Distance must be one positive number, such as 2.5."); return; }
            while (true) { var r = await Get("Click near the object, on the side to offset"); if (r.P is not { } p) return; var e = Vis.Where(x => x is not (TextEnt or HatchEnt or PointEnt) && doc.Usable(x)).MinBy(x => x.DistTo(view.W(view.PointerPos))); if (e?.Offset(d, view.W(view.PointerPos)) is { } n) doc.Edit("Offset", q => q.Entities.Add(n)); else Say("That object cannot be offset by this distance."); }
        });
        Add("TRIM", "TR", async () => { view.PickOne = true; try { while (true) { var r = await Get("Click the part to remove"); if (r.P is null) return; var p = view.W(view.PointerPos); if (view.Hit(p) is not { } e) { Say("Nothing there."); continue; } if (Modify.Trim(e, p, Vis.Where(x => !ReferenceEquals(x, e) && x is not (TextEnt or HatchEnt))) is { } n) doc.Edit("Trim", q => { int i = q.Entities.FindIndex(x => ReferenceEquals(x, e)); q.Entities.RemoveAt(i); q.Entities.InsertRange(i, n); }); else Say("Nothing to trim: only lines and open polylines that cross another object."); } } finally { view.PickOne = false; } });
        Add("EXTEND", "EX", async () => { view.PickOne = true; try { while (true) { var r = await Get("Click near the end to extend"); if (r.P is null) return; var p = view.W(view.PointerPos); if (view.Hit(p) is not { } e) { Say("Nothing there."); continue; } if (Modify.Extend(e, p, Vis.Where(x => !ReferenceEquals(x, e) && x is not (TextEnt or HatchEnt))) is { } n) doc.Edit("Extend", q => q.Entities[q.Entities.FindIndex(x => ReferenceEquals(x, e))] = n); else Say("No object ahead to extend to."); } } finally { view.PickOne = false; } });
        Add("DIST", "DI", async () => { var a = await Point("First point"); var b = await Point("Second point", a, q => Line(a, q)); var d = b.P() - a.P(); Say(FormattableString.Invariant($"Distance {d.Len():0.000}   dE {d.X:0.000}   dN {d.Y:0.000}   azimuth {Geo.Azimuth(d.Angle())}") + (a.Z != null && b.Z != null && d.Len() > 0 ? FormattableString.Invariant($"   dZ {b.Z - a.Z:0.000}   slope {(b.Z - a.Z) / d.Len() * 100:0.00}%") : "")); });
        Add("ID", "", async () => { var p = await Point("Specify point"); Say(FormattableString.Invariant($"E {p.X:0.000}   N {p.Y:0.000}   point Z {(p.Z?.ToString("0.000", Geo.Inv) ?? "-")}   ground Z {(doc.Surf?.ElevationAt(p.P())?.ToString("0.000", Geo.Inv) ?? "-")}")); });
        Add("VROT", "", async () =>
        {
            double Now() => Math.Round(Geo.Norm(view.Twist) * 180 / Math.PI, 4) % 360; string Deg(double d) => d.ToString("0.00", Geo.Inv); double? tw = null; Say($"Current view angle: {Deg(Now())} deg. Only the view turns; coordinates do not change.");
            while (tw == null)
            {
                var last = Prefs.Get("VROT_ANG", "0"); var r = await Get($"View angle in degrees, counter-clockwise <{last}>", keys: new[] { "Object", "Points", "Reset" }, num: true);
                if (r.P != null) { Say("Type an angle, or choose Object or Points to pick on the drawing."); continue; }
                if (r.Num is { } n) { Prefs.Set("VROT_ANG", n.ToString("0.####", Geo.Inv)); tw = n * Math.PI / 180; }
                else if (r.Key == "Reset") tw = 0;
                else if (r.Key == "Points")
                {
                    var a = (await Point("First point")).P(); var b = (await Point("Second point (this direction becomes horizontal)", Vtx.Of(a), q => new[] { new LineEnt(Vtx.Of(a), q) })).P(); if (a.Dist(b) < 1e-9) { Say("The two points are the same."); return; } tw = -(b - a).Angle();
                }
                else if (r.Key == "Object") while (tw == null)
                {
                    if ((await Get("Pick a line or polyline segment to make horizontal")).P is null) return; var p = view.W(view.PointerPos);
                    if (view.Hit(p) is { } e && Curves.Along(e, p) is { } d) tw = -d; else Say("Not a line / polyline / arc, try again.");
                }
                else tw = Ui.Num(last, out var l) ? l * Math.PI / 180 : 0;
            }
            var t = Geo.Norm(tw.Value); if (t < 1e-12 || 2 * Math.PI - t < 1e-12) t = 0; if (t != view.Twist) { doc.KeepView("Turn view"); view.Twist = t; } Say($"View angle now {Deg(Now())} deg.");
        });
        Add("UNDO", "U", () => { Say(doc.Undo() is { } n ? $"Undone: {n}" : "Nothing to undo."); return Task.CompletedTask; }); Add("REDO", "", () => { Say(doc.Redo() is { } n ? $"Redone: {n}" : "Nothing to redo."); return Task.CompletedTask; });
        Add("DELPOINT", "", async () => { while (true) { var r = await Get("Click a survey point to delete"); if (r.P is not { } p) return; int i = doc.P.Points.FindIndex(x => x.P().Dist(p.P()) < 1e-6); if (i < 0) Say("Snap to a survey point (F3 on, points visible)."); else { var id = doc.P.Points[i].Id; doc.Edit("Delete point", q => q.Points.RemoveAt(i)); Say($"Point {id} deleted."); } } });
        async Task Role(PolyRole role)
        {
            var s = (await Pick()).OfType<PolyEnt>().ToList(); var lines = doc.Sel.OfType<LineEnt>().ToList(); if (role == PolyRole.Breakline && lines.Count > 0) s.AddRange(lines.Select(l => new PolyEnt(new[] { l.A, l.B }) { Layer = l.Layer })); if (s.Count == 0) { Say("Select polylines first."); return; }
            if (role == PolyRole.Boundary && s.Count != 1) { Say("Select exactly one closed polyline."); return; }
            if (role == PolyRole.Hole && s.Any(e => e.V.Length < 3)) { Say("A hole needs at least three vertices."); return; }
            var made = s.Select(e => e with { Role = role, Closed = e.Closed || role is PolyRole.Boundary or PolyRole.Hole, V = role != PolyRole.Breakline ? e.V : e.V.Select(v => v.Z != null ? v : v with { Z = doc.Surf?.ElevationAt(v.P()) ?? throw new InvalidDataException("Some vertices have no elevation. Snap to survey points when drawing, or build the ground surface first.") }).ToArray() }).ToList();
            var gone = new HashSet<Entity>(doc.Sel, ReferenceEqualityComparer.Instance); doc.Edit(role.ToString(), p => { p.Entities.RemoveAll(e => gone.Contains(e) && (e is PolyEnt || e is LineEnt && role == PolyRole.Breakline)); if (role == PolyRole.Boundary) for (int i = 0; i < p.Entities.Count; i++) if (p.Entities[i] is PolyEnt { Role: PolyRole.Boundary } o) p.Entities[i] = o with { Role = PolyRole.None }; p.Entities.AddRange(made); });
            Say(role == PolyRole.None ? "Removed from the surface definition." : doc.P.SurfaceOn && doc.P.Imported == null ? $"{role} applied; surface rebuilt." : $"{role} set. It takes effect when the surface is built from points.");
        }
        Add("SURFACEHOLE", "HOLE MASK CREATESURFACEMASK", () => Role(PolyRole.Hole)); Add("BREAKLINE", "BL ADDSURFACEBREAKLINES ADDSURFACECONTOURS", () => Role(PolyRole.Breakline)); Add("BOUNDARY", "BO ADDSURFACEBOUNDARIES", () => Role(PolyRole.Boundary)); Add("UNROLE", "", () => Role(PolyRole.None));
        Add("ALIGNMENT", "CREATEALIGNMENTLAYOUT", async () =>
        {
            var v = new List<Vtx> { await Point("Specify start of alignment") }; while (true) { var r = await Get("Specify next PI (Enter to finish)", v[^1], q => new[] { new PolyEnt(v.Append(q).ToArray()) }); if (r.P is not { } p) break; if (p.P().Dist(v[^1].P()) > 1e-6) v.Add(p); }
            if (v.Count < 2) return; double R = 0; if (v.Count > 2) { var a = await Get("Default curve radius <200>", num: true); R = Math.Max(0, a.Num ?? 200); }
            int n = 1; while (doc.P.Roads.Any(x => x.Name == $"Road {n}")) n++; doc.Edit("Alignment", p => p.Roads.Add(new($"Road {n}", v.Select((q, i) => new Pi(q.X, q.Y, i > 0 && i < v.Count - 1 ? R : 0)).ToArray()))); doc.Activate(doc.P.Roads.Count - 1); foreach (var e in doc.Calc!.Al.Errors) Say("Warning: " + e);
        });
    }
    public static string NextId(Project p) => (p.Points.Select(q => long.TryParse(q.Id, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1).ToString();
}
