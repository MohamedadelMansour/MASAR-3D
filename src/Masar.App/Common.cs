using Avalonia.Controls;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

/// <summary>The common AutoCAD commands: drawing, editing, dimensions, properties, layers, blocks and views.</summary>
public sealed partial class MainWindow
{
    double filletR = double.Parse(Prefs.Get("FILLET_R", "0"), Geo.Inv), cham1 = double.Parse(Prefs.Get("CHAMFER_1", "0"), Geo.Inv), cham2 = double.Parse(Prefs.Get("CHAMFER_2", "0"), Geo.Inv), dimH, dimMm = double.Parse(Prefs.Get("DIM_MM", "2.5"), Geo.Inv); int dimDec = int.Parse(Prefs.Get("DIM_DEC", "3"), Geo.Inv);
    static string F3(double v) => v.ToString("0.###", Geo.Inv);

    /// <summary>One object under the pick box; E is null when the person chose an option or pressed Enter.</summary>
    async Task<(Entity? E, Pt P, Ans A)> One(string prompt, Func<Entity, bool>? ok = null, string wrong = "That object cannot be used here.", params string[] keys)
    {
        while (true)
        {
            Ans r; plan.PickOne = true; try { r = await cmd.Get(prompt, keys: keys); } finally { plan.PickOne = false; } if (r.P == null) return (null, default, r); var p = plan.W(plan.PointerPos); var h = plan.HitAll(p); if (h.Count == 0) { Say("Nothing there."); continue; } var u = h.Where(x => ok == null || ok(x)).ToList(); if (u.Count == 0) { Say(wrong); continue; }
            if (u.Count == 1 || !plan.Cycling) return (u[0], p, r); if (await Which(u) is Entity e) return (e, p, r);
        }
    }
    static void Replace(Project p, IEnumerable<Entity> gone, IEnumerable<Entity> made)
    {
        var k = new HashSet<Entity>(gone, ReferenceEqualityComparer.Instance); int at = p.Entities.FindIndex(k.Contains); p.Entities.RemoveAll(k.Contains); p.Entities.InsertRange(at < 0 ? p.Entities.Count : Math.Min(at, p.Entities.Count), made);
    }
    static PolyEnt Poly(IEnumerable<Vtx> v, bool closed = false) => new(v.ToArray(), closed);

    void RegisterCommon() { CommonDraw(); CommonEdit(); CommonDims(); CommonProps(); CommonViews(); CommonBlocks(); }

    void CommonDraw()
    {
        cmd.Add("3DPOLY", "3P", async () =>
        {
            var v = new List<Vtx>(); double z = 0;
            while (true)
            {
                var r = await cmd.Get(v.Count == 0 ? "Specify start point of polyline" : "Specify next point", v.Count == 0 ? null : v[^1], v.Count == 0 ? null : q => new[] { Poly(v.Append(q)) }, v.Count > 2 ? new[] { "Close", "Undo" } : v.Count > 0 ? new[] { "Undo" } : null);
                if (r.Key == "Undo") { v.RemoveAt(v.Count - 1); continue; } if (r.P is not { } p) { if (v.Count > 1) cmd.Put("3D polyline", Poly(v, r.Key == "Close")); return; }
                if (p.Z is { } own) z = own; else z = (await cmd.Get($"Elevation <{F3(z)}>", num: true)).Num ?? z; v.Add(new(p.X, p.Y, z));
            }
        });
        cmd.Add("POINT", "PO", async () => { while (true) { var r = await cmd.Get("Specify a point (drawing object; ADDPOINT makes a survey point)"); if (r.P is not { } p) return; cmd.Put("Point", new PointEnt(p)); } });
        cmd.Add("SPLINE", "SPL", async () =>
        {
            var v = new List<Vtx>();
            while (true)
            {
                var r = await cmd.Get(v.Count == 0 ? "Specify first point" : "Enter next point", v.Count == 0 ? null : v[^1], v.Count == 0 ? null : q => new[] { new SplineEnt(v.Append(q).ToArray()) }, v.Count > 2 ? new[] { "Close", "Undo" } : v.Count > 0 ? new[] { "Undo" } : null);
                if (r.Key == "Undo") { v.RemoveAt(v.Count - 1); continue; } if (r.P is { } p) { if (v.Count == 0 || p.P().Dist(v[^1].P()) > 1e-9) v.Add(p); continue; } if (v.Count > 1) cmd.Put("Spline", new SplineEnt(v.ToArray(), r.Key == "Close")); return;
            }
        });
        cmd.Add("MTEXT", "MT T", async () =>
        {
            var a = await cmd.Point("Specify first corner"); var b = await cmd.Point("Specify opposite corner", a, q => new[] { Poly(plan.UcsRect(a, q), true) }); Pt p = plan.ToUcs(a).P(), q = plan.ToUcs(b).P(); double w = Math.Abs(p.X - q.X); Need(w > 0, "The box has no width.");
            var (h, mm) = await cmd.TextHeight();
            if (await Dlg.Memo(this, "Multiline text", "") is not { } t || t.Trim() == "") return; var at = plan.FromUcs(new(Math.Min(p.X, q.X), Math.Max(p.Y, q.Y))); cmd.Put("Multiline text", new MTextEnt(new(at.X, at.Y), h, plan.Ucs.A, t.TrimEnd(), w) { Paper = mm });
        });
        cmd.Add("HATCH", "H BH", async () =>
        {
            var o = await Ask("Hatch", "Spacing is in metres on the drawing. A solid fill ignores spacing and angle.", O("HATCH_KIND", "Pattern", "Lines", "Cross", "Solid"), N("HATCH_GAP", "Spacing (m)", "1"), N("HATCH_ANG", "Angle (degrees)", "45"));
            double gap = o[0] == "Solid" ? 0 : Pos(o[1], "The spacing"), ang = D(o[2]) * Math.PI / 180; HatchEnt Make(Pt[][] loops) { var h = new HatchEnt(loops, gap, ang, o[0] == "Cross"); if (gap > 0) { var b = h.Bounds(); Need(Math.Max(b.X1 - b.X0, b.Y1 - b.Y0) / gap < 20000, "The spacing is too small for this area."); } return h; }
            while (true)
            {
                var r = await cmd.Get("Pick a point inside a closed area", keys: new[] { "Select" }); if (r.Empty) return;
                if (r.Key != null)
                {
                    var (s, _) = await cmd.Choose("Select closed objects", SiteTools.IsClosed, false, true); if (s.Count == 0) continue; cmd.Put("Hatch", s.Select(e => (Entity)Make(new[] { Shapes.Loop(e) })).ToArray()); Say($"{s.Count} area(s) hatched."); continue;
                }
                var p = plan.W(plan.PointerPos); var see = Core.Box.Of(new[] { plan.W(new(0, 0)), plan.W(new(plan.Bounds.Width, 0)), plan.W(new(plan.Bounds.Width, plan.Bounds.Height)), plan.W(new(0, plan.Bounds.Height)) });
                var near = cmd.Vis.Where(e => e is not (TextEnt or MTextEnt or HatchEnt or PointEnt or DimEnt or ImageEnt) && e.Bounds().Hits(see)).Flat().Where(e => e is not (TextEnt or HatchEnt or PointEnt or ImageEnt)).ToList(); var seg = near.SelectMany(e => e.Path(.001) is var l ? l.Zip(l.Skip(1)) : null!).ToList();
                if (await Task.Run(() => Shapes.Around(seg, p)) is not { } ring) { Say("No closed area around that point. The whole outline must be visible on the screen, without gaps."); continue; }
                var loops = Shapes.Islands(ring, near).Prepend(ring).ToArray(); var h = Make(loops); cmd.Put("Hatch", h); Say(FormattableString.Invariant($"Area {AreaOf(h):#,0.000} m²") + (loops.Length > 1 ? $", {loops.Length - 1} island(s) left out." : "."));
            }
        });
    }
    /// <summary>Area as filled: what lies inside an odd number of loops.</summary>
    static double AreaOf(Entity e) => e is HatchEnt h ? Shapes.HatchArea(h.Loops) : e is CircleEnt c ? Math.PI * c.R * c.R : Geo.Area(Shapes.Loop(e));

    void CommonEdit()
    {
        const string straight = "Pick a line or a straight side of a polyline."; static bool Str(Entity e) => e is LineEnt or PolyEnt;
        async Task Corner(bool round)
        {
            string Now() => round ? $"radius {F3(filletR)}" : $"distances {F3(cham1)}, {F3(cham2)}"; bool many = false;
            while (true)
            {
                var a = await One($"Select first line ({Now()})", Str, straight, round ? "Radius" : "Distance", "Polyline", "Multiple"); if (a.A.Empty) return;
                if (a.A.Key == "Multiple") { many = true; continue; }
                if (a.A.Key == "Radius") { if ((await cmd.Get($"Fillet radius <{F3(filletR)}>", num: true)).Num is { } n) { if (n < 0) Say("The radius cannot be negative."); else Prefs.Set("FILLET_R", (filletR = n).ToString("R", Geo.Inv)); } continue; }
                if (a.A.Key == "Distance")
                {
                    var n = (await cmd.Get($"First distance <{F3(cham1)}>", num: true)).Num ?? cham1; var m = (await cmd.Get($"Second distance <{F3(n)}>", num: true)).Num ?? n; if (n < 0 || m < 0) { Say("A distance cannot be negative."); continue; } Prefs.Set("CHAMFER_1", (cham1 = n).ToString("R", Geo.Inv)); Prefs.Set("CHAMFER_2", (cham2 = m).ToString("R", Geo.Inv)); continue;
                }
                if (a.A.Key == "Polyline")
                {
                    if (round && filletR == 0 || !round && cham1 + cham2 == 0) { Say("Set the size first."); continue; }
                    if ((await One("Select polyline", e => e is PolyEnt, "That is not a polyline.")).E is not PolyEnt p) return; var (q, done, left) = Shapes.Corners(p, round ? filletR : null, cham1, cham2); if (done > 0) doc.Edit(round ? "Fillet" : "Chamfer", d => Replace(d, new[] { p }, new[] { q })); Say($"{done} corner(s) done" + (left > 0 ? $"; {left} too short for this size." : ".")); if (many) continue; return;
                }
                var b = await One("Select second line", Str, straight); if (b.E == null) return;
                try { var (gone, made) = Shapes.Join2(a.E!, a.P, b.E, b.P, round ? filletR : null, cham1, cham2); doc.Edit(round ? "Fillet" : "Chamfer", d => Replace(d, gone, made)); if (!many) return; } catch (InvalidDataException x) { Say(x.Message); }
            }
        }
        cmd.Add("FILLET", "F", () => Corner(true)); cmd.Add("CHAMFER", "CHA", () => Corner(false));
        cmd.Add("STRETCH", "S", async () =>
        {
            doc.Select(Array.Empty<Entity>(), false); var a = await cmd.Point("Specify first corner of the area to stretch (crossing window)"); Vtx[] R(Vtx q) => plan.ScreenRect(a.P(), q.P()).Select(x => Vtx.Of(x)).ToArray(); var b = await cmd.Point("Specify opposite corner", a, q => new[] { Poly(R(q), true) }); var w = R(b).Select(v => v.P()).ToArray(); Need(Geo.Area(w) > 0, "The window has no area.");
            var s = doc.P.Entities.Where(e => doc.Usable(e) && Area.Touches(e, w) && Shapes.Stretch(e, w, new(0, 0)) != null).ToList(); int pts = doc.P.Points.Count(q => Geo.Inside(q.P(), w)); Need(s.Count > 0, "No end or corner of an object is inside the window."); Say($"{s.Count} object(s) to stretch." + (pts > 0 ? $" {pts} survey point(s) are left as they are." : ""));
            var o = await cmd.Point("Specify base point"); var r = await cmd.Get("Specify second point", o, q => s.Take(300).Select(e => Shapes.Stretch(e, w, q.P() - o.P())).OfType<Entity>()); if (r.P is { } t) cmd.Swap("Stretch", s, e => Shapes.Stretch(e, w, t.P() - o.P()) ?? e);
        });
        cmd.Add("ARRAY", "AR", async () =>
        {
            var s = await cmd.Pick(); var k = (await cmd.Get("Array type <Rectangular>", keys: new[] { "Rectangular", "Polar", "PAth" })).Key ?? "Rectangular"; var m = new List<Xf>(); void Check(double n) => Need(n * s.Count <= 200000, "That would make more than 200,000 objects.");
            if (k == "Rectangular")
            {
                var o = await Ask("Rectangular array", "Spacing is centre to centre in metres; a negative value goes left or down. Rows and columns follow the UCS.", N("AR_COL", "Columns", "4"), N("AR_ROW", "Rows", "3"), N("AR_DX", "Column spacing (m)", "10"), N("AR_DY", "Row spacing (m)", "10")); int nx = (int)Pos(o[0], "Columns"), ny = (int)Pos(o[1], "Rows"); Check((double)nx * ny);
                Pt u = Pt.Polar(plan.Ucs.A), v = new(-u.Y, u.X); for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) if (i + j > 0) m.Add(Xf.Move(u * (i * D(o[2])) + v * (j * D(o[3]))));
            }
            else if (k == "Polar")
            {
                var c = await cmd.Point("Specify center point of array"); var o = await Ask("Polar array", "The number includes the original. A negative angle goes clockwise.", N("AR_N", "Number of items", "6"), N("AR_FILL", "Angle to fill (degrees)", "360"), O("AR_TURN", "Rotate items", "Yes", "No")); int n = (int)Pos(o[0], "The number"); double f = D(o[1]) * Math.PI / 180; Need(f != 0 && Math.Abs(f) <= 2 * Math.PI + 1e-9, "The angle must be between -360 and 360, not 0."); Check(n);
                bool full = Math.Abs(f) > 2 * Math.PI - 1e-6; var g = s.Aggregate(Core.Box.Empty, (x, e) => x.Add(e.Bounds())); var mid = new Pt((g.X0 + g.X1) / 2, (g.Y0 + g.Y1) / 2); for (int i = 1; i < n; i++) { var t = Xf.Rotate(c.P(), f * i / (full ? n : n - 1)); m.Add(o[2] == "Yes" ? t : Xf.Move(t.Do(mid) - mid)); }
            }
            else
            {
                if ((await One("Select path", e => Curves.Of(e).Count > 0 && e is not Compound, "Pick a line, arc, circle, polyline or spline.")).E is not { } path) return; var from = await cmd.Point("Specify base point of the objects (it is placed on the path)");
                var o = await Ask("Path array", null, N("AR_STEP", "Distance along the path (m)", "5"), O("AR_ALIGN", "Turn items along the path", "Yes", "No")); var step = Pos(o[0], "The distance"); var l = path.Path(.001); var len = l.Zip(l.Skip(1)).Sum(q => q.First.Dist(q.Second)); Check(len / step + 1); double run = 0; long i = 0;
                for (int j = 0; j + 1 < l.Count; j++) { var d = l[j + 1] - l[j]; var L = d.Len(); if (L == 0) continue; for (; i * step <= run + L + 1e-9; i++) { if (i * step < run - 1e-9) continue; var at = l[j] + d * ((i * step - run) / L); var mv = at - from.P(); m.Add(o[1] == "Yes" ? Along(from.P(), at, d.Angle()) : Xf.Move(mv)); } run += L; }
                static Xf Along(Pt a, Pt b, double t) => Xf.Align(a, b, a + new Pt(1, 0), b + Pt.Polar(t), false);
            }
            var made = m.SelectMany(x => s.Select(e => e.Apply(x))).ToList(); if (made.Count == 0) return; doc.Edit("Array", p => p.Entities.AddRange(made)); doc.Select(Array.Empty<Entity>(), false); Say($"{made.Count} object(s) added.");
        });
        cmd.Add("JOIN", "J", async () =>
        {
            var s = await cmd.Pick(); var (gone, made) = Shapes.Join(s); if (gone.Count == 0) { Say("Nothing to join: ends must meet within 1 mm, or lines must lie on one straight line."); return; } doc.Edit("Join", p => Replace(p, gone, made)); doc.Select(Array.Empty<Entity>(), false); Say($"{gone.Count} objects joined into {made.Count}." + (s.Count > gone.Count ? $" {s.Count - gone.Count} left as they were." : ""));
        });
        cmd.Add("BREAK", "BR", async () =>
        {
            var (e, p, a) = await One("Select object (the pick is the first break point)", x => x is LineEnt or PolyEnt or ArcEnt or CircleEnt, "Only lines, polylines, arcs and circles can be broken."); if (e == null) return; var q = e.DistTo(a.P!.Value.P()) < 1e-6 ? a.P.Value.P() : p;
            var r = await cmd.Get("Specify second break point", Vtx.Of(q), null, new[] { "First", "Same" }); if (r.Key == "First") { q = (await cmd.Point("Specify first break point")).P(); r = await cmd.Get("Specify second break point", Vtx.Of(q), null, new[] { "Same" }); }
            if (r.Empty) return; var t = r.Key == "Same" ? q : r.P!.Value.P(); var made = Shapes.Break(e, q, t); doc.Edit("Break", d => Replace(d, new[] { e }, made)); doc.Select(Array.Empty<Entity>(), false);
        });
        cmd.Add("PEDIT", "PE", async () =>
        {
            if ((await One("Select polyline (a line or arc is turned into one)", x => x is LineEnt or ArcEnt or PolyEnt, "Pick a polyline, line or arc.")).E is not { } e) return;
            if (e is not PolyEnt) { var first = e; e = e is LineEnt l ? Poly(new[] { l.A, l.B }) with { Layer = e.Layer, Color = e.Color } : Arc2((ArcEnt)e); doc.Edit("To polyline", d => Replace(d, new[] { first }, new[] { e })); }
            while (true)
            {
                var p = (PolyEnt)e; doc.Select(new[] { e }, false); var r = await cmd.Get("Enter an option", keys: new[] { p.Closed ? "Open" : "Close", "Join", "Insert", "Delete", "Reverse", "ELevation", "eXit" }); PolyEnt? n = null; if (r.Empty || r.Key == "eXit") { doc.Select(Array.Empty<Entity>(), false); return; } if (r.P != null) { Say("Choose an option."); continue; }
                switch (r.Key)
                {
                    case "Close": if (p.V.Length < 3) Say("Too few vertices to close."); else n = p with { Closed = true }; break; case "Open": n = p with { Closed = false, Role = p.Role is PolyRole.Boundary or PolyRole.Hole ? PolyRole.None : p.Role }; break; case "Reverse": n = Shapes.Reverse(p); Say("Direction reversed."); break;
                    case "ELevation": if ((await cmd.Get("Elevation of all vertices", num: true)).Num is { } z) n = p with { V = p.V.Select(v => v with { Z = z }).ToArray() }; break;
                    case "Join": { var (s, _) = await cmd.Choose("Select objects to join", x => x is LineEnt or ArcEnt or PolyEnt { Closed: false }, false, true); if (p.Closed) { Say("A closed polyline cannot be joined."); break; } var (gone, made) = Shapes.Join(s.Where(x => !ReferenceEquals(x, e)).Prepend(e)); if (!gone.Contains(e, ReferenceEqualityComparer.Instance)) { Say("None of them touches an end of the polyline."); break; } var nw = made[0] is PolyEnt q ? q : Poly(new[] { ((LineEnt)made[0]).A, ((LineEnt)made[0]).B }) with { Layer = p.Layer, Color = p.Color }; made[0] = nw; doc.Edit("Join", d => Replace(d, gone, made)); e = nw; continue; }
                    case "Insert": if ((await cmd.Get("Specify the new vertex; it goes into the nearest side")).P is { } at) { int c = p.V.Length; var i = Enumerable.Range(0, c - (p.Closed ? 0 : 1)).MinBy(k => Geo.SegDist(at.P(), p.V[k].P(), p.V[(k + 1) % c].P())); n = Shapes.Insert(p, i, at); } break;
                    case "Delete": if (p.V.Length < 3) { Say("Two vertices must remain."); break; } if ((await cmd.Get("Click near the vertex to delete")).P is { } x0) { var w = plan.W(plan.PointerPos); n = Shapes.Remove(p, Enumerable.Range(0, p.V.Length).MinBy(k => p.V[k].P().Dist(w))); if (n.V.Length < 3) n = n with { Closed = false }; } break;
                }
                if (n != null) { var was = e; doc.Edit("Edit polyline", d => Replace(d, new[] { was }, new[] { n })); e = n; }
            }
            static PolyEnt Arc2(ArcEnt a) { var v = a.Path(Math.Min(a.R * .0005, .001)); return Poly(v.Select(q => Vtx.Of(q, a.C.Z))) with { Layer = a.Layer, Color = a.Color, Soft = v.Count > 2 ? Enumerable.Range(1, v.Count - 2).ToArray() : null }; }
        });
        cmd.Add("EXPLODE", "X", async () =>
        {
            var s = await cmd.Pick(); var gone = new List<Entity>(); var made = new List<Entity>(); int refs = 0; foreach (var e in s) if (e is InsertEnt i && doc.P.Block(i.Block)?.Source != null) refs++; else if (Shapes.Explode(e) is { } l) { gone.Add(e); made.AddRange(l); }
            if (refs > 0) Say($"{refs} external reference(s) not exploded; use XREF, Bind first."); if (gone.Count == 0) { Say("Nothing to explode in the selection."); return; } doc.Edit("Explode", p => Replace(p, gone, made)); doc.Select(Array.Empty<Entity>(), false); Say($"{gone.Count} object(s) exploded into {made.Count}.");
        });
        cmd.Add("OVERKILL", "OV", async () =>
        {
            var s = await cmd.Pick(); var r = await Task.Run(() => Shapes.Overkill(s, 1e-5)); if (r.Gone.Count == 0) { Say("No duplicates found."); return; } doc.Edit("Overkill", p => Replace(p, r.Gone, r.Made)); doc.Select(Array.Empty<Entity>(), false); Say($"{r.Same} duplicate(s) and {r.Empty} zero-length object(s) deleted, {r.Merged} overlapping line(s) merged. Only objects of the same layer, colour and elevation are compared.");
        });
        cmd.Add("AREA", "AA", async () =>
        {
            var v = new List<Vtx>(); void Tell(double a, double l) => Say(FormattableString.Invariant($"Area {a:#,0.000} m²   perimeter {l:#,0.000} m"));
            while (true)
            {
                var r = await cmd.Get(v.Count == 0 ? "First corner" : "Next corner (Enter to finish)", v.Count == 0 ? null : v[^1], v.Count == 0 ? null : q => new[] { Poly(v.Append(q), true) }, v.Count == 0 ? new[] { "Object" } : null); if (r.P is { } p) { v.Add(p); continue; }
                if (r.Key == null) { if (v.Count > 2) Tell(Geo.Area(v.Select(x => x.P()).ToList()), Poly(v, true).Length()); return; }
                var (s, _) = await cmd.Choose("Select closed objects", e => e is HatchEnt || SiteTools.IsClosed(e), false); if (s.Count == 0) return; double sum = 0, len = 0; foreach (var e in s) { var l = Around(e); sum += AreaOf(e); len += l; if (s.Count < 21) Tell(AreaOf(e), l); } if (s.Count > 1) { Say($"Total of {s.Count} objects:"); Tell(sum, len); } return;
            }
            static double Around(Entity e) => e is CircleEnt c ? 2 * Math.PI * c.R : (e is HatchEnt h ? h.Loops : new[] { Shapes.Loop(e) }).Sum(l => l.Select((q, i) => q.Dist(l[(i + 1) % l.Length])).Sum());
        });
    }

    void CommonDims()
    {
        // the first dimension of a session gets a height that can be read at the zoom in use
        double H() { if (dimH <= 0) Say($"Dimension text {Ui.N(dimMm)} mm on paper = {F3(doc.P.Mm(dimMm))} m at {ScaleText(doc.P.Scale)}. The scale is in the bar below; DIMSTYLE changes the height."); return dimH = doc.P.Mm(dimMm); }
        DimEnt New(DimKind k, Vtx a, Vtx b, Vtx at, double dir = 0) => new(k, a, b, at, H()) { Dir = dir, Dec = dimDec, Paper = dimMm };
        async Task<(Vtx A, Vtx B)?> Two()
        {
            var r = await cmd.Get("Specify first point, or Enter to select an object"); if (r.P is { } a) { var b = await cmd.Point("Specify second point", a, q => new[] { new LineEnt(a, q) }); Need(a.P().Dist(b.P()) > 1e-9, "The two points are the same."); return (a, b); }
            var (e, p, _) = await One("Select line, arc or polyline side", x => x is LineEnt or ArcEnt or PolyEnt, "Pick a line, arc or polyline."); if (e == null) return null; var q = (e is PolyEnt ? Shapes.Explode(e)! : new() { e }).MinBy(x => x.DistTo(p)); return q is ArcEnt c ? (Vtx.Of(c.P0()), Vtx.Of(c.P1())) : ((LineEnt)q!).A is var s ? (s, ((LineEnt)q!).B) : null;
        }
        async Task Linear()
        {
            if (await Two() is not { } t) return; H(); double u = plan.Ucs.A; bool? up = null; Pt a = plan.ToUcs(t.A).P(), b = plan.ToUcs(t.B).P();
            double Dir(Vtx q) { var c = plan.ToUcs(q).P(); double ox = Math.Max(Math.Min(a.X, b.X) - c.X, c.X - Math.Max(a.X, b.X)), oy = Math.Max(Math.Min(a.Y, b.Y) - c.Y, c.Y - Math.Max(a.Y, b.Y)); return u + (up ?? ox > oy ? Math.PI / 2 : 0); }
            while (true) { var r = await cmd.Get("Specify dimension line location", t.A, q => new[] { New(DimKind.Linear, t.A, t.B, q, Dir(q)) }, new[] { "Horizontal", "Vertical" }); if (r.Key != null) { up = r.Key == "Vertical"; continue; } if (r.P is { } p) { var d = New(DimKind.Linear, t.A, t.B, p, Dir(p)); cmd.Put("Dimension", d); Say("Dimension " + d.Label()); } return; }
        }
        async Task Aligned() { if (await Two() is not { } t) return; H(); var r = await cmd.Get("Specify dimension line location", t.A, q => new[] { New(DimKind.Aligned, t.A, t.B, q) }); if (r.P is { } p) { var d = New(DimKind.Aligned, t.A, t.B, p); cmd.Put("Dimension", d); Say("Dimension " + d.Label()); } }
        Entity? Round(Entity e, Pt p) => e.Flat().SelectMany(x => x is PolyEnt ? Shapes.Explode(x)! : new() { x }).Where(x => x is ArcEnt or CircleEnt).MinBy(x => x.DistTo(p)) is { } r && r.DistTo(p) < 8 / plan.Scale ? r : null;
        async Task Radial(DimKind k)
        {
            var (e, p, _) = await One("Select arc or circle", x => Round(x, plan.W(plan.PointerPos)) != null, "Pick an arc, a circle or a curved side of a polyline."); if (e == null) return; H(); var o = Round(e, p)!; var (c, R) = o is ArcEnt a ? (a.C, a.R) : (((CircleEnt)o).C, ((CircleEnt)o).R);
            DimEnt M(Vtx q) => New(k, c, Vtx.Of(c.P() + (q.P().Dist(c.P()) > 1e-9 ? (q.P() - c.P()) * (R / q.P().Dist(c.P())) : new Pt(R, 0))), q); var r = await cmd.Get("Specify dimension line location", null, q => new[] { M(q) }); if (r.P is { } t) { cmd.Put("Dimension", M(t)); Say("Dimension " + M(t).Label()); }
        }
        async Task Angular()
        {
            static LineEnt? Side(Entity e, Pt p) => e as LineEnt ?? (e is PolyEnt q ? Shapes.Explode(q)!.OfType<LineEnt>().MinBy(x => x.DistTo(p)) : null);
            var (e, p, a) = await One("Select first line or an arc", x => x is LineEnt or ArcEnt or PolyEnt, "Pick a line, arc or polyline side.", "Vertex"); if (a.Empty) return; H(); Func<Vtx, DimEnt> m;
            if (a.Key != null) { var c = await cmd.Point("Specify angle vertex"); var s = await cmd.Point("Specify first angle end point", c, q => new[] { new LineEnt(c, q) }); var t = await cmd.Point("Specify second angle end point", c, q => new[] { new LineEnt(c, s), new LineEnt(c, q) }); Need(s.P().Dist(c.P()) > 1e-9 && t.P().Dist(c.P()) > 1e-9, "The points must be different."); m = q => New(DimKind.Angular, s, t, q) with { C = c }; }
            else if (e is ArcEnt r) m = q => New(DimKind.Angular, Vtx.Of(r.P0()), Vtx.Of(r.P1()), q) with { C = Vtx.Of(r.C.P()) };
            else
            {
                var l = Side(e!, p); var (e2, p2, _) = await One("Select second line", x => x is LineEnt or PolyEnt, "Pick a line or polyline side."); if (l == null || e2 == null || Side(e2, p2) is not { } n) return; var x0 = Geo.Intersect(l.A.P(), l.B.P(), n.A.P(), n.B.P(), false); Need(x0 != null, "The two lines are parallel."); var c = x0!.Value;
                static Pt Far(LineEnt l, Pt c) => (l.A.P().Dist(c) > l.B.P().Dist(c) ? l.A : l.B).P() - c; Pt u = Far(l, c), v = Far(n, c); m = q => { var d = q.P() - c; double k = u.Cross(v); return New(DimKind.Angular, Vtx.Of(c + (d.Cross(v) / k < 0 ? u * -1 : u)), Vtx.Of(c + (u.Cross(d) / k < 0 ? v * -1 : v)), q) with { C = Vtx.Of(c) }; };
            }
            var z = await cmd.Get("Specify dimension arc location", null, q => new[] { m(q) }); if (z.P is { } at) { cmd.Put("Dimension", m(at)); Say("Dimension " + m(at).Label()); }
        }
        cmd.Add("DIM", "", async () => { var k = (await cmd.Get("Dimension type <Linear>", keys: new[] { "Linear", "Aligned", "ANgular", "Radius", "Diameter", "Style" })).Key; await (k switch { "Aligned" => Aligned(), "ANgular" => Angular(), "Radius" => Radial(DimKind.Radius), "Diameter" => Radial(DimKind.Diameter), "Style" => Style(), _ => Linear() }); });
        cmd.Add("DIMLINEAR", "DLI", Linear); cmd.Add("DIMALIGNED", "DAL", Aligned); cmd.Add("DIMANGULAR", "DAN", Angular); cmd.Add("DIMRADIUS", "DRA", () => Radial(DimKind.Radius)); cmd.Add("DIMDIAMETER", "DDI", () => Radial(DimKind.Diameter)); cmd.Add("DIMSTYLE", "D", Style);
        async Task Style()
        {
            H(); var r = await Dlg.Form(this, "Dimensions", $"The height follows the drawing scale, now {ScaleText(doc.P.Scale)}.", new Dlg.F("Text height (mm on paper)", Ui.N(dimMm)), new Dlg.F("Decimals", dimDec.ToString(Geo.Inv)), new Dlg.F("Existing dimensions", "Leave as they are", new[] { "Leave as they are", "Change all" })); if (r == null) return;
            dimMm = Pos(r[0], "The height"); H(); dimDec = (int)Math.Clamp(D(r[1]), 0, 8); Prefs.Set("DIM_MM", dimMm.ToString("R", Geo.Inv)); Prefs.Set("DIM_DEC", dimDec.ToString(Geo.Inv)); if (r[2] == "Change all") doc.Edit("Dimension style", p => { for (int i = 0; i < p.Entities.Count; i++) if (p.Entities[i] is DimEnt d) p.Entities[i] = d with { H = dimH, Paper = dimMm, Dec = dimDec }; });
        }
    }

    // ---- properties ----
    sealed record Prop(string Label, Func<Entity, string?> Get, Func<Entity, string, Entity>? Set, string[]? Options = null, string Cat = "Settings");
    static double Val(string label, string s, bool positive = false) { if (!Ui.Num(s, out var v) || positive && v <= 0) throw new InvalidDataException($"{label}: enter a {(positive ? "positive " : "")}number."); return v; }
    static readonly string[] YesNo = { "Yes", "No" };
    /// <summary>What can be changed on every one of these objects.</summary>
    static List<Prop> PropsOf(IReadOnlyList<Entity> s)
    {
        static string R(double v) => v.ToString("0.######", Geo.Inv); static double Rad(string l, string v) => Val(l, v) * Math.PI / 180; static double? Mm(Entity e, double v) => e.Paper is { } m && v > 0 && Annotation.Height(e) is { } h ? m * v / h : null; var r = new List<Prop>(); bool All<T>() => s.All(e => e is T);
        void Num<T>(string l, Func<T, double> g, Func<T, double, Entity> f, bool pos = false) where T : Entity { if (All<T>()) r.Add(new(l, e => R(g((T)e)), (e, v) => f((T)e, Val(l, v, pos)), null, l == "Radius" ? "Geometry" : "Settings")); }
        void Ang<T>(string l, Func<T, double> g, Func<T, double, Entity> f) where T : Entity { if (All<T>()) r.Add(new(l, e => R(g((T)e) * 180 / Math.PI), (e, v) => f((T)e, Rad(l, v)))); }
        if (All<TextEnt>()) r.Add(new("Text", e => ((TextEnt)e).Text, (e, v) => ((TextEnt)e) with { Text = v }, null, "Text")); if (All<MTextEnt>()) r.Add(new("Text (\\P = new line)", e => ((MTextEnt)e).Text.Replace("\n", "\\P"), (e, v) => ((MTextEnt)e) with { Text = v.Replace("\\P", "\n") }, null, "Text"));
        Num<TextEnt>("Height", t => t.H, (t, v) => t with { H = v, Paper = Mm(t, v) }, true); Num<TextEnt>("Width factor", t => t.Wf, (t, v) => t with { Wf = v }, true); Ang<TextEnt>("Rotation", t => t.Angle, (t, v) => t with { Angle = v }); Num<MTextEnt>("Height", t => t.H, (t, v) => t with { H = v, Paper = Mm(t, v) }, true); Num<MTextEnt>("Box width (0 = no wrapping)", t => t.Width, (t, v) => t with { Width = Math.Max(0, v) }); Ang<MTextEnt>("Rotation", t => t.Angle, (t, v) => t with { Angle = v });
        Num<CircleEnt>("Radius", c => c.R, (c, v) => c with { R = v }, true); Num<ArcEnt>("Radius", c => c.R, (c, v) => c with { R = v }, true); Num<InsertEnt>("Scale", i => i.S, (i, v) => i with { S = v }, true); Ang<InsertEnt>("Rotation", i => i.Angle, (i, v) => i with { Angle = v });
        Num<DimEnt>("Text height", d => d.H, (d, v) => d with { H = v, Paper = Mm(d, v) }, true); Num<DimEnt>("Decimals", d => d.Dec, (d, v) => d with { Dec = (int)Math.Clamp(v, 0, 8) }); Num<HatchEnt>("Spacing (0 = solid)", h => h.Gap, (h, v) => h with { Gap = Math.Max(0, v) }); Ang<HatchEnt>("Angle", h => h.Angle, (h, v) => h with { Angle = v });
        Num<ImageEnt>("Fade (0 to 90 %)", i => i.Fade, (i, v) => i with { Fade = Math.Clamp(v, 0, 90) }); Num<ImageEnt>("Width", i => i.Width(), (i, v) => i with { U = i.U * (v / i.Width()), V = i.V * (v / i.Width()) }, true);
        if (All<ParcelEnt>()) { r.Add(new("Number", e => ((ParcelEnt)e).Number.ToString(Geo.Inv), (e, v) => ((ParcelEnt)e) with { Number = (int)Val("Number", v) })); r.Add(new("Name", e => ((ParcelEnt)e).Name, (e, v) => ((ParcelEnt)e) with { Name = v.Trim() })); r.Add(new("Note", e => ((ParcelEnt)e).Note, (e, v) => ((ParcelEnt)e) with { Note = v })); r.Add(new("Label height (0 = none)", e => R(((ParcelEnt)e).H), (e, v) => ((ParcelEnt)e) with { H = Math.Max(0, Val("Label height", v)), Paper = Mm(e, Val("Label height", v)) })); }
        if (All<PolyEnt>()) r.Add(new("Closed", e => ((PolyEnt)e).Closed ? "Yes" : "No", (e, v) => ((PolyEnt)e) with { Closed = v == "Yes" && ((PolyEnt)e).V.Length > 2, Role = v == "No" && ((PolyEnt)e).Role is PolyRole.Boundary or PolyRole.Hole ? PolyRole.None : ((PolyEnt)e).Role }, YesNo, "Geometry"));
        if (s.All(e => e is LineEnt or PolyEnt or CircleEnt or ArcEnt or PointEnt)) r.Add(new("Elevation of all (blank = none)", e => { var z = (e switch { LineEnt l => new[] { l.A.Z, l.B.Z }, PolyEnt p => p.V.Select(v => v.Z), CircleEnt c => new[] { c.C.Z }, ArcEnt a => new[] { a.C.Z }, _ => new[] { ((PointEnt)e).P.Z } }).Distinct().ToList(); return z.Count > 1 ? null : z[0] is { } k ? R(k) : ""; }, (e, v) => { double? z = v.Trim() == "" ? null : Val("Elevation", v); return e switch { LineEnt l => l with { A = l.A with { Z = z }, B = l.B with { Z = z } }, PolyEnt p => p with { V = p.V.Select(q => q with { Z = z }).ToArray() }, CircleEnt c => c with { C = c.C with { Z = z } }, ArcEnt a => a with { C = a.C with { Z = z } }, _ => ((PointEnt)e) with { P = ((PointEnt)e).P with { Z = z } } }; }, null, "Geometry"));
        return r;
    }
    void CommonProps()
    {
        cmd.Add("LIST", "LI LS", async () => { var s = await cmd.Pick(); foreach (var e in s.Take(20)) Say(Describe(e).TrimEnd()); if (s.Count > 20) Say($"... and {s.Count - 20} more."); side.SelectedIndex = 3; });
        cmd.Add("MATCHPROP", "MA", async () =>
        {
            if ((await One("Select source object")).E is not { } a) return;
            while (true)
            {
                var (s, _) = await cmd.Choose("Select destination objects (Enter to finish)", _ => true, false, true); if (s.Count == 0) return;
                cmd.Swap("Match properties", s, e => { e = e with { Layer = a.Layer, Color = a.Color }; return (a, e) switch { (TextEnt x, TextEnt y) => y with { H = x.H, Paper = x.Paper, Font = x.Font, Wf = x.Wf, Slant = x.Slant }, (MTextEnt x, MTextEnt y) => y with { H = x.H, Paper = x.Paper, Font = x.Font }, (TextEnt x, MTextEnt y) => y with { H = x.H, Paper = x.Paper, Font = x.Font }, (MTextEnt x, TextEnt y) => y with { H = x.H, Paper = x.Paper, Font = x.Font }, (DimEnt x, DimEnt y) => y with { H = x.H, Paper = x.Paper, Dec = x.Dec }, (HatchEnt x, HatchEnt y) => y with { Gap = x.Gap, Angle = x.Angle, Cross = x.Cross }, _ => e }; }); Say($"{s.Count} object(s) changed.");
            }
        });
        cmd.Add("LAYER", "LA", () => { side.SelectedIndex = 2; ShowSide(true); return Task.CompletedTask; });
        cmd.Add("UNITS", "UN", async () =>
        {
            var u = new (string N, double K)[] { ("Metres (no change)", 1), ("Centimetres", .01), ("Millimetres", .001), ("Feet", .3048), ("Inches", .0254) }; var b = doc.P.Entities.Aggregate(Core.Box.Empty, (x, e) => e.Bounds() is var y && y.IsEmpty() ? x : x.Add(y));
            var r = await Dlg.Form(this, "Units", "One drawing unit is always one metre in Masar; angles are in degrees, counter-clockwise from east." + (b.IsEmpty() ? "" : $"\n\nThe drawing now measures {Ui.N(b.X1 - b.X0, 3)} x {Ui.N(b.Y1 - b.Y0, 3)} m. If it was really drawn in another unit, choose it and the drawing objects are scaled about 0,0. Survey points, surfaces and roads are not changed."), new Dlg.F("The objects were drawn in", u[0].N, u.Select(x => x.N).ToArray()), new Dlg.F("Decimals of new dimensions", dimDec.ToString(Geo.Inv))); if (r == null) return;
            dimDec = (int)Math.Clamp(D(r[1]), 0, 8); Prefs.Set("DIM_DEC", dimDec.ToString(Geo.Inv)); var k = u.First(x => x.N == r[0]).K; if (k == 1) return; doc.Edit("Units", p => { for (int i = 0; i < p.Entities.Count; i++) p.Entities[i] = p.Entities[i].Apply(Xf.ScaleBy(new(0, 0), k)); }); plan.ZoomAll(); Say($"Drawing objects scaled by {k.ToString(Geo.Inv)}. UNDO restores them.");
        });
        cmd.Add("PURGE", "PU", async () =>
        {
            var used = doc.P.UsedBlocks(doc.P.Entities); var blk = doc.P.Blocks.Where(b => !used.Contains(b.Name)).Select(b => b.Name).ToList(); var on = doc.P.Entities.Concat(doc.P.Blocks.Where(b => used.Contains(b.Name)).SelectMany(b => b.Items)).Select(e => e.Layer).Concat(doc.P.Points.Select(q => q.Layer())).Append(doc.Current).Append("0").ToHashSet(); var lay = doc.P.Layers.Where(l => !on.Contains(l.Name)).Select(l => l.Name).ToList();
            if (blk.Count + lay.Count == 0) { Say("Nothing to purge."); return; } string L(string n, List<string> x) => x.Count == 0 ? "" : $"{n} ({x.Count}): {string.Join(", ", x.Take(25))}{(x.Count > 25 ? ", ..." : "")}\n\n"; if (await Dlg.Ask(this, "Purge", "These are not used by anything and will be removed:\n\n" + L("Blocks", blk) + L("Layers", lay), "Purge", "Cancel") != 0) return;
            doc.Edit("Purge", p => { p.Blocks.RemoveAll(b => blk.Contains(b.Name)); p.Layers.RemoveAll(l => lay.Contains(l.Name)); }); Say($"{blk.Count} block(s) and {lay.Count} layer(s) removed.");
        });
    }

    void CommonViews()
    {
        cmd.Add("ZOOM", "Z", async () =>
        {
            var r = await cmd.Get("Specify corner of window, or how many times bigger", keys: new[] { "All", "Extents", "Previous", "Object", "Scale" }, num: true); if (r.Key == "Scale") r = await cmd.Get("Times bigger (0.5 = half size)", num: true);
            if (r.P is { } a) { var b = await cmd.Point("Specify opposite corner", a, q => new[] { Poly(plan.ScreenRect(a.P(), q.P()).Select(x => Vtx.Of(x)), true) }); if (a.P().Dist(b.P()) > 0) plan.ZoomTo(Core.Box.Of(plan.ScreenRect(a.P(), b.P()))); return; }
            if (r.Num is { } n) { Need(n > 0, "The number must be positive."); plan.Keep(); plan.Scale = Math.Clamp(plan.Scale * n, 1e-5, 1e5); plan.Redraw(); } else if (r.Key == "Previous") { if (!plan.Back()) Say("No previous view."); } else if (r.Key == "Object") { var s = await cmd.Pick(); plan.ZoomTo(s.Aggregate(Core.Box.Empty, (x, e) => x.Add(e.Bounds())).Grow(1e-3)); doc.Select(Array.Empty<Entity>(), false); } else if (r.Key != null) plan.ZoomAll();
        });
        cmd.Add("ZOOMEXTENTS", "ZE", () => { plan.ZoomAll(); return Task.CompletedTask; });
        cmd.Add("PAN", "P", async () => { var a = await cmd.Point("Specify base point (or drag with the middle button at any time)"); var b = await cmd.Point("Specify second point", a, q => new[] { new LineEnt(a, q) }); plan.Keep(); plan.Center -= b.P() - a.P(); plan.Redraw(); });
        cmd.Add("REGEN", "RE", () => { plan.Redraw(); v3.InvalidateVisual(); prof.InvalidateVisual(); sect.InvalidateVisual(); return Task.CompletedTask; });
        cmd.Add("3DORBIT", "3DO", () => { views.SelectedIndex = 1; Say("Drag to orbit, right or middle button to move, wheel to zoom, double-click to reset. The Plan tab goes back."); return Task.CompletedTask; });
        cmd.Add("PLAN", "", async () => { views.SelectedIndex = 0; var k = (await cmd.Get("Turn the plan to <Current>", keys: new[] { "Current", "World" })).Key; var t = k == "World" ? 0 : Geo.Norm(-plan.Ucs.A); if (t != plan.Twist) { doc.KeepView("Turn view"); plan.Twist = t; } });
        cmd.Add("UCS", "", async () =>
        {
            void Set(Pt o, double a) { plan.Ucs = (o, Geo.Norm(a)); plan.Redraw(); Say(plan.UcsOn ? FormattableString.Invariant($"UCS origin E {o.X:0.000} N {o.Y:0.000}, X axis at {plan.Ucs.A * 180 / Math.PI:0.0000}°. Typed coordinates, ORTHO, rectangles and arrays follow it. The drawing keeps its real coordinates. UCS World goes back.") : "World coordinates."); }
            var r = await cmd.Get("Specify origin of UCS <World>", keys: new[] { "World", "Object", "Z" }); if (r.Empty || r.Key == "World") { Set(new(0, 0), 0); return; }
            if (r.Key == "Z") { if ((await cmd.Get("Rotation angle about Z (degrees)", num: true)).Num is { } n) Set(plan.Ucs.O, plan.Ucs.A + n * Math.PI / 180); return; }
            if (r.Key == "Object") { var (e, p, _) = await One("Select line or polyline side", x => Curves.Along(x, plan.W(plan.PointerPos)) != null, "Pick a line, polyline or arc."); if (e == null) return; Set((e is LineEnt l ? l.A.P().Dist(p) < l.B.P().Dist(p) ? l.A : l.B : e.Grips().MinBy(g => g.P().Dist(p))).P(), Curves.Along(e, p)!.Value); return; }
            var o = r.P!.Value; var x = await cmd.Get("Specify point on X axis, or Enter to keep the direction", o, q => new[] { new LineEnt(o, q) }); Set(o.P(), x.P is { } t && t.P().Dist(o.P()) > 1e-9 ? (t.P() - o.P()).Angle() : plan.Ucs.A);
        });
    }

    // ---- blocks and external references ----
    void CommonBlocks()
    {
        cmd.Add("BLOCK", "B", async () =>
        {
            var s = await cmd.Pick(); var o = await cmd.Point("Specify insertion base point"); var r = await Dlg.Form(this, "Make block", $"{s.Count} object(s). Objects on layer 0 take the layer of each placed block.", new Dlg.F("Name", "", null, false), new Dlg.F("The selected objects", "Turn into the block", new[] { "Turn into the block", "Keep", "Delete" })); if (r == null) return; var n = r[0].Trim(); Need(n != "", "The block needs a name.");
            var old = doc.P.Block(n); if (old != null) { Need(old.Source == null, $"\"{n}\" is an external reference; choose another name."); if (await Dlg.Ask(this, "Redefine block?", $"Block \"{old.Name}\" exists. Redefining it changes every place it is used.", "Redefine", "Cancel") != 0) return; n = old.Name; } var by = Xf.Move(new Pt(0, 0) - o.P()); var def = new BlockDef(n, s.Select(e => e.Apply(by) with { Paper = null }).ToArray());
            doc.Edit("Block", p => { p.Blocks.RemoveAll(b => b.Name == n); p.Blocks.Add(def); if (r[1] != "Keep") Replace(p, s, r[1] == "Delete" ? Array.Empty<Entity>() : new Entity[] { new InsertEnt(n, o) { Layer = doc.Current } }); p.Link(); }); doc.Select(Array.Empty<Entity>(), false); Say($"Block \"{n}\" made of {s.Count} object(s).");
        });
        cmd.Add("INSERT", "I", async () =>
        {
            const string file = "From a file..."; var names = doc.P.Blocks.Where(b => b.Source == null).Select(b => b.Name).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).Append(file).ToArray(); var r = await Dlg.Form(this, "Insert block", null, new Dlg.F("Block", names[0], names), new Dlg.F("Scale", "1"), new Dlg.F("Rotation (degrees)", "0")); if (r == null) return; double k = Pos(r[1], "The scale"), a = D(r[2]) * Math.PI / 180; BlockDef? add = null; List<Layer> lay = new();
            if (r[0] == file) { if (await Open("Insert drawing as block", T("Drawing", "*.dwg", "*.dxf", "*.masar")) is not { } f) return; var n = Path.GetFileNameWithoutExtension(f); Need(doc.P.Block(n) == null, $"A block named \"{n}\" already exists; choose it from the list, or rename the file."); var x = await ReadRef(f, null, null); add = new(n, x.Items); lay = x.Layers; }
            var d = add ?? doc.P.Block(r[0])!; InsertEnt At(Vtx q) => new(d.Name, q, k, a) { Items = d.Items, Layer = doc.Current };
            while (true) { var q = await cmd.Get("Specify insertion point", null, v => new[] { At(v) }); if (q.P is not { } p) return; doc.Edit("Insert", z => { if (add != null && z.Block(d.Name) == null) { z.Blocks.Add(add); AddLayers(z, lay); } z.Entities.Add(At(p)); z.Link(); }); if (add != null) return; }
        });
        cmd.Add("WBLOCK", "W", async () =>
        {
            var s = await cmd.Pick(); var o = await cmd.Get("Specify base point <0,0: keep the real coordinates>"); if (await SaveTo("Write objects to a file", "block", "dwg", "AutoCAD 2013 drawing", T("Masar project", "*.masar")) is not { } f) return; f = Path.GetFullPath(f);
            if (doc.Path != null && f.Equals(Path.GetFullPath(doc.Path), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("That is the project that is open; choose another name."); if (IsDwg(f) && File.Exists(f) && !written.Contains(f) && await Dlg.Ask(this, "Replace this drawing?", $"{Path.GetFileName(f)} was not written by Masar in this session. Everything in it will be lost.", "Cancel", "Replace it", "Close") != 1) return;
            var by = Xf.Move(new Pt(0, 0) - (o.P?.P() ?? new Pt(0, 0))); var u = doc.P.UsedBlocks(s); var q = new Project { Pictures = doc.P.Pictures.ToList(), Entities = s.Select(e => e.Apply(by)).ToList(), Blocks = doc.P.Blocks.Where(b => u.Contains(b.Name)).ToList() }; var on = s.Flat().Select(e => e.Layer).Concat(s.Select(e => e.Layer)).ToHashSet(); q.Layers = doc.P.Layers.Where(l => l.Name == "0" || on.Contains(l.Name)).ToList(); q.Link();
            if (IsDwg(f)) { var pf = PicturesFor(q, f); var b = await Task.Run(() => DwgSave.Plan(q, null, Array.Empty<(Road, Corridor?)>(), false, file: pf.Name)); var tmp = f + ".tmp"; try { await File.WriteAllBytesAsync(tmp, b); File.Move(tmp, f, true); } finally { if (File.Exists(tmp)) File.Delete(tmp); } await WritePictures(pf.Out); written.Add(f); } else q.Save(f); doc.Select(Array.Empty<Entity>(), false); Say($"{s.Count} object(s) written to {f}");
        });
        cmd.Add("XREF", "XR XATTACH", async () =>
        {
            var refs = doc.P.Blocks.Where(b => b.Source != null).ToList(); foreach (var b in refs) Say($"{b.Name}: {b.Source}" + (File.Exists(b.Source) ? "" : "  (file not found)")); var k = refs.Count == 0 ? "Attach" : (await cmd.Get("External references <Attach>", keys: new[] { "Attach", "Reload", "Detach", "Bind" })).Key ?? "Attach";
            if (k == "Attach")
            {
                if (await Open("Attach external reference", T("Drawing", "*.dwg", "*.dxf", "*.masar")) is not { } f) return; f = Path.GetFullPath(f); Need(doc.Path == null || !f.Equals(Path.GetFullPath(doc.Path), StringComparison.OrdinalIgnoreCase), "A project cannot refer to itself."); var n = Path.GetFileNameWithoutExtension(f); Need(doc.P.Block(n) == null, $"A block or reference named \"{n}\" already exists."); var x = await ReadRef(f, null, n); var d = new BlockDef(n, x.Items) { Source = f, K = x.K };
                var r = await cmd.Get("Specify insertion point <0,0: real coordinates>", null, v => new[] { new InsertEnt(n, v) { Items = d.Items } }); var at = r.P is { } p ? p : new Vtx(0, 0); doc.Edit("Attach reference", z => { z.Blocks.Add(d); AddLayers(z, x.Layers); z.Entities.Add(new InsertEnt(n, at) { Layer = doc.Current }); z.Link(); }); if (doc.P.Entities.Count == 1) plan.ZoomAll(); Say($"{n} attached, {x.Items.Length} object(s). The project keeps only the path of the file."); return;
            }
            var m = refs[0]; if (refs.Count > 1) { var r = await Dlg.Form(this, k, null, new Dlg.F("Reference", refs[0].Name, refs.Select(b => b.Name).ToArray())); if (r == null) return; m = refs.First(b => b.Name == r[0]); }
            if (k == "Reload") { Need(File.Exists(m.Source), "File not found: " + m.Source); var x = await ReadRef(m.Source!, m.K, m.Name); doc.Edit("Reload reference", z => { z.Blocks[z.Blocks.FindIndex(b => b.Name == m.Name)] = m with { Items = x.Items }; AddLayers(z, x.Layers); z.Link(); }); Say($"{m.Name} reloaded, {x.Items.Length} object(s)."); }
            else if (k == "Detach") { doc.Edit("Detach reference", z => { z.Entities.RemoveAll(e => e is InsertEnt i && i.Block == m.Name); if (z.Blocks.Any(b => b.Items.Any(e => e is InsertEnt i && i.Block == m.Name))) throw new InvalidDataException("A block uses this reference; explode or purge that block first."); z.Blocks.RemoveAll(b => b.Name == m.Name); }); Say($"{m.Name} detached. Its layers stay until PURGE."); }
            else { Need(m.Items.Length > 0, "The reference is not loaded, so it cannot be bound."); doc.Edit("Bind reference", z => z.Blocks[z.Blocks.FindIndex(b => b.Name == m.Name)] = m with { Source = null }); Say($"{m.Name} is now an ordinary block saved with the project."); }
        });
    }
    /// <summary>Pictures of the references just read, waiting for the edit that brings them in.</summary>
    readonly List<Picture> newPics = new();
    void AddLayers(Project p, IEnumerable<Layer> l) { foreach (var q in newPics) if (p.Picture(q.Name) == null) p.Pictures.Add(q); foreach (var x in l) if (p.Layers.All(y => !y.Name.Equals(x.Name, StringComparison.OrdinalIgnoreCase))) p.Layers.Add(x); }
    /// <summary>Drawing objects of a file. Under a prefix its layers become prefix|layer, as AutoCAD shows those of a reference. k: metres per unit, null = ask when the file is not in metres.</summary>
    async Task<(Entity[] Items, List<Layer> Layers, double K)> ReadRef(string f, double? k, string? prefix)
    {
        List<Entity> e; List<Layer> l; List<Picture> pics; double u = k ?? 1; Fonts.Near(Path.GetDirectoryName(Path.GetFullPath(f)));
        if (Drawing(f))
        {
            DxfReader.Result r; if (IsDwg(f)) { var (file, one) = await Task.Run(() => { var d = DwgFile.Open(File.ReadAllBytes(f)); return (d, d.Read(k ?? 1)); }); r = one; if (k == null) (r, u) = await InMetres(file, r); } else r = DxfReader.Read(Doc.ReadText(f));
            e = r.Entities; l = r.Layers; pics = r.Pictures; e.AddRange(r.Points.Select(q => (Entity)new PointEnt(new(q.P.X, q.P.Y, q.P.Z == 0 ? null : q.P.Z)) { Layer = q.Layer })); if (r.Cogo.Count > 0) Say($"{r.Cogo.Count} Civil 3D points in {Path.GetFileName(f)} are not part of the block; use IMPORTDWG for them."); if (r.Skipped.Count > 0) Say("Not supported and skipped: " + string.Join(", ", r.Skipped.OrderByDescending(q => q.Value).Take(8).Select(q => $"{q.Key} ({q.Value})")));
        }
        else { var p = await Task.Run(() => Project.Load(f)); e = p.Entities.SelectMany(x => x is InsertEnt ? x.Flat() : new[] { x }).ToList(); l = p.Layers; pics = p.Pictures; if (p.Blocks.Any(b => b.Source != null)) Say($"References inside {Path.GetFileName(f)} are not loaded."); }
        Need(e.Count > 0, $"{Path.GetFileName(f)} has no drawing objects that can be read."); if (pics.Count > 0) { var into = doc.P.Snapshot(); into.Pictures.AddRange(newPics.Where(q => into.Picture(q.Name) == null)); int had = into.Pictures.Count; var to = Pictures.Merge(into, await FindPictures(pics, Path.GetDirectoryName(Path.GetFullPath(f)))); e = e.Select(to).ToList(); newPics.AddRange(into.Pictures.Skip(had)); } if (prefix == null) return (e.ToArray(), l, u); string N(string n) => n == "0" ? "0" : prefix + "|" + n; return (e.Select(x => N(x.Layer) is var n && x is PolyEnt { Role: not PolyRole.None } q ? q with { Layer = n, Role = PolyRole.None } : x with { Layer = N(x.Layer) }).ToArray(), l.Where(x => x.Name != "0").Select(x => x with { Name = N(x.Name) }).ToList(), u);
    }
    /// <summary>Opens a project and reads the drawings it refers to; a missing one leaves an empty place and a message.</summary>
    async Task OpenProject(string path)
    {
        var p = Project.Load(path); var said = new List<string>();
        for (int i = 0; i < p.Blocks.Count; i++)
        {
            if (p.Blocks[i] is not { Source: { } src } b) continue; var f = src; if (!File.Exists(f)) f = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, src.Split('/', '\\')[^1]); // moved together with the project
            try { if (!File.Exists(f)) throw new IOException("file not found"); var x = await ReadRef(f, b.K, b.Name); p.Blocks[i] = b with { Items = x.Items, Source = f }; AddLayers(p, x.Layers); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or System.Text.Json.JsonException) { said.Add($"Warning: reference {b.Name} was not loaded from {src}: {e.Message}"); }
        }
        p.Link(); Loaded_(p, path); Say("Opened " + path); foreach (var s in said) Say(s);
    }

    Control[] CommonParts(Func<string, string, string, string, Button> B, Func<string, Button[], Control> G)
    {
        foreach (var (k, t) in new[] { ("DIMSTYLE", "Height and decimals of dimensions"), ("DIMANGULAR", "Angle between two lines"), ("DIMDIAMETER", "Diameter of a circle"), ("DIM", "Dimensions, all kinds"), ("REGEN", "Redraw everything"), ("ZOOM", "Zoom: window, previous, object, scale"), ("LAYER", "Layers panel"), ("PLAN", "Turn the plan to the UCS or to world north") }) cmd.Tips[k] = t;
        const string box = "M4,4 L20,4 L20,20 L4,20 Z";
        return new[] {
            G("Draw", new[] { B("3D polyline", "M3,19 L9,9 L15,14 L21,4 M3,22 L3,17 M21,7 L21,2", "3DPOLY", "Polyline with an elevation at each vertex"), B("Spline", "M3,18 C8,2 14,24 21,6", "SPLINE", "Smooth curve through points"), B("Point", "M12,8 L12,16 M8,12 L16,12", "POINT", "Drawing point (not a survey point)"), B("Hatch", box + " M4,12 L12,4 M4,20 L20,4 M12,20 L20,12", "HATCH", "Fill a closed area"), B("Paragraph", "M4,5 L20,5 M4,10 L20,10 M4,15 L20,15 M4,20 L13,20", "MTEXT", "Text of several lines") }),
            G("Modify", new[] { B("Fillet", "M4,21 L4,12 A8,8 0 0 1 12,4 L21,4", "FILLET", "Round a corner"), B("Chamfer", "M4,21 L4,11 L11,4 L21,4", "CHAMFER", "Cut a corner"), B("Stretch", "M3,8 L12,8 L12,16 L3,16 Z M14,12 L22,12 M18,8 L22,12 L18,16", "STRETCH", "Move the ends inside a window"), B("Array", "M3,3 L8,3 L8,8 L3,8 Z M15,3 L20,3 L20,8 L15,8 Z M3,15 L8,15 L8,20 L3,20 Z M15,15 L20,15 L20,20 L15,20 Z", "ARRAY", "Copies in rows, around a centre or along a path"), B("Join", "M2,12 L10,12 M14,12 L22,12 M10,8 L10,16 M14,8 L14,16", "JOIN", "Join touching objects into one polyline"), B("Break", "M2,12 L9,12 M15,12 L22,12 M9,6 L9,18 M15,6 L15,18", "BREAK", "Take a piece out, or split"), B("Edit polyline", "M3,19 L9,7 L15,15 L21,4 M7,5 L11,5 L11,9 L7,9 Z", "PEDIT", "Close, join, vertices, elevation"), B("Overkill", "M3,8 L21,8 M3,11 L21,11 M7,15 L17,21 M17,15 L7,21", "OVERKILL", "Delete duplicates and overlapping lines") }),
            G("Dimension", new[] { B("Linear", "M4,20 L4,6 M20,20 L20,6 M4,9 L20,9 M7,7 L4,9 L7,11 M17,7 L20,9 L17,11", "DIMLINEAR", "Horizontal or vertical distance"), B("Aligned", "M4,16 L16,4 M8,20 L4,16 M20,8 L16,4", "DIMALIGNED", "True distance between two points"), B("Angle", "M3,20 L21,20 M3,20 L15,5 M14,20 A11,11 0 0 0 10,11", "DIMANGULAR", "Angle between two lines"), B("Radius", "M4,12 A8,8 0 1 1 20,12 A8,8 0 1 1 4,12 M12,12 L18,6.5", "DIMRADIUS", "Radius of an arc or circle") }),
            G("Properties", new[] { B("Properties", "M4,4 L20,4 L20,20 L4,20 Z M4,9 L20,9 M4,14 L20,14 M11,4 L11,20", "PROPERTIES", "See and change the selected objects"), B("Match", "M5,20 L13,12 M11,10 L15,14 M13,12 L19,4 L21,6 L13,12", "MATCHPROP", "Copy layer, colour and style to other objects"), B("List", "M4,6 L20,6 M4,11 L16,11 M4,16 L18,16", "LIST", "Data of the selected objects"), B("Purge", "M5,7 L19,7 L17,21 L7,21 Z M9,7 L9,4 L15,4 L15,7", "PURGE", "Remove unused blocks and layers"), B("Units", "M3,8 L21,8 L21,16 L3,16 Z M7,8 L7,12 M11,8 L11,12 M15,8 L15,12", "UNITS", "Correct the unit of the drawing") }),
            G("Block", new[] { B("Make", "M4,8 L12,4 L20,8 L20,17 L12,21 L4,17 Z M4,8 L12,12 L20,8 M12,12 L12,21", "BLOCK", "Make a block from objects"), B("Insert", "M4,4 L14,4 L14,14 L4,14 Z M18,10 L18,20 M13,15 L23,15", "INSERT", "Place a block or a drawing file"), B("Write", "M4,4 L14,4 L14,14 L4,14 Z M17,12 L17,21 M13,17 L17,21 L21,17", "WBLOCK", "Save objects as a separate file"), B("Reference", "M9,15 L15,9 M10,6 L13,3 A5,5 0 0 1 21,11 L18,14 M14,18 L11,21 A5,5 0 0 1 3,13 L6,10", "XREF", "Attach a drawing that stays in its own file") }),
            G("Picture", new[] { B("Attach", PicIcon, "IMAGEATTACH", "Aerial photo, scanned map or logo; a world file places it"), B("Clip", "M3,4 L21,4 L21,20 L3,20 Z M7,16 L10,8 L18,10 L15,17 Z", "IMAGECLIP", "Show only a part of a picture"), B("List", "M4,6 L20,6 M4,11 L16,11 M4,16 L18,16", "IMAGES", "Read again, keep in the project, use another file") }),
            G("View", new[] { B("Pan", "M12,2 L12,22 M2,12 L22,12 M9,5 L12,2 L15,5", "PAN", "Move the view"), B("UCS", "M5,3 L5,19 L21,19 M2,6 L5,3 L8,6 M18,16 L21,19 L18,22", "UCS", "Own origin and direction for typed coordinates"), B("Orbit", "M3,12 A9,4 0 1 0 21,12 A9,4 0 1 0 3,12 M12,3 A4,9 0 1 0 12,21 A4,9 0 1 0 12,3", "3DORBIT", "3D view") }) };
    }
}
