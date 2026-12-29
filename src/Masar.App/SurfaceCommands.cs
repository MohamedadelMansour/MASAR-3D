using Avalonia.Controls;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

/// <summary>Surfaces: several of them, manual changes, volumes between two, labels and analysis.</summary>
public sealed partial class MainWindow
{
    const string AllPoints = "All ground points", NoPts = "No points (lines only)";
    string CurSurf => doc.P.SurfaceName is { } n ? n + " (current)" : "Ground (current)";
    readonly TextBlock editHead = Ui.Head("Manual changes"); readonly StackPanel editList = new() { Spacing = 1 };
    static string Say(SurfaceEdit e) => e.Kind switch { EditKind.AddPoint => $"Point added, {F3(e.P.Z)}", EditKind.DeletePoint => "Point left out", EditKind.MovePoint => e.P.P().Dist(e.Q.P()) < 1e-3 ? $"Level {F3(e.P.Z)} to {F3(e.Q.Z)}" : "Point moved", EditKind.DeleteLine => "Line deleted", EditKind.SwapLine => "Line swapped", EditKind.Raise => $"Raised by {F3(e.Q.Z)}", _ => $"Pasted: {e.Name}" };
    void FillEdits()
    {
        editHead.IsVisible = editList.IsVisible = doc.P.Edits.Count > 0; editList.Children.Clear(); int n = doc.P.Edits.Count; for (int i = n - 1; i >= Math.Max(0, n - 40); i--)
        { int k = i; var e = doc.P.Edits[i]; var g = new Grid { ColumnDefinitions = new("*,24") }; g.Children.Add(Ui.Txt($"{i + 1}. {Say(e)}", null, 11)); var x = new Button { Content = "×", Background = Brushes.Transparent, Padding = new(5, 0) }; x.Click += (_, _) => doc.Edit("Take back a surface change", p => p.Edits.RemoveAt(k)); Grid.SetColumn(x, 1); g.Children.Add(x); editList.Children.Add(g); } if (n > 40) editList.Children.Add(Ui.Txt($"and {n - 40} earlier", Ui.Dim, 11));
    }
    void MakeCurrent(NamedSurface s)
    {
        try { doc.Edit("Current surface", p => p.UseSurface(s, doc.Surf)); } catch (InvalidDataException e) { Say("Error: " + e.Message); return; }
        Say(doc.Surf != null ? $"\"{s.Name}\" is now the current surface ({doc.Surf.T.Length / 3} triangles). Contours{(doc.P.Roads.Count > 0 ? ", road profiles and earthwork" : "")} follow it." : "Error: " + doc.SurfError);
    }
    Surface Cur() { Need(doc.Surf != null, doc.SurfError ?? "Build a surface first (SURFACE)."); return doc.Surf!; }
    double Reach => 12 / plan.Scale;
    async Task WithTin(Func<Task> f) { var was = plan.ShowTin; plan.ShowTin = true; plan.InvalidateVisual(); try { await f(); } finally { plan.ShowTin = was; plan.InvalidateVisual(); } }
    /// <summary>Corner of the surface near a click; null when the person pressed Enter.</summary>
    async Task<Pt3?> Corner(string prompt)
    {
        while (true) { if ((await cmd.Get(prompt)).P is not { } r) return null; var s = Cur(); var p = r.P(); var i = s.Near(new Box(p.X, p.Y, p.X, p.Y).Grow(Reach)).SelectMany(t => new[] { s.T[t], s.T[t + 1], s.T[t + 2] }).DefaultIfEmpty(-1).MinBy(k => k < 0 ? double.MaxValue : s.V[k].P().Dist(p)); if (i >= 0 && s.V[i].P().Dist(p) <= Reach) return s.V[i]; Say("No surface point there. Click close to a corner of the triangles."); }
    }
    async Task<(Pt3 A, Pt3 B)?> Side(string prompt)
    {
        while (true)
        {
            if ((await cmd.Get(prompt)).P is null) return null; var p = plan.W(plan.PointerPos); var s = Cur(); double d = Reach; (Pt3, Pt3)? best = null;
            foreach (var t in s.Near(new Box(p.X, p.Y, p.X, p.Y).Grow(Reach))) for (int j = 0; j < 3; j++) { Pt3 a = s.V[s.T[t + j]], b = s.V[s.T[t + (j + 1) % 3]]; var e = Geo.SegDist(p, a.P(), b.P()); if (e < d) { d = e; best = (a, b); } } if (best != null) return best; Say("No triangle side there.");
        }
    }
    /// <summary>Adds one manual change; it is dropped again when it fits nothing.</summary>
    bool Change(string name, SurfaceEdit e)
    {
        int lost = Cur().Lost; doc.Edit(name, p => { p.Edits.Add(e); var s = p.BuildSurface(); if (s.Lost > lost) throw new InvalidDataException(e.Kind == EditKind.SwapLine ? "That side cannot be swapped: it is on the edge, or its two triangles do not form a convex shape." : e.Kind is EditKind.DeletePoint or EditKind.MovePoint ? "That corner belongs to a breakline, a hole or a pasted surface. Edit those instead." : "The change does not fit the surface there."); }); return true;
    }
    async Task Each(string name, Func<Task<SurfaceEdit?>> next) => await WithTin(async () => { Cur(); while (await next() is { } e) try { Change(name, e); Say($"{Say(e)}. {Cur().T.Length / 3} triangles."); } catch (InvalidDataException x) { Say("Error: " + x.Message); } });
    async Task<double> H() { var r = await Ask("Text height", null, N("SURF_H", "Height (m)", "0.5")); return Pos(r[0], "Height"); }
    double LastH => double.Parse(Prefs.Get("SURF_H", "0.5"), Geo.Inv);
    static TextEnt Lbl(Pt centre, double h, double angle, string s) { var u = Pt.Polar(angle); return new(Vtx.Of(centre - u * (TextEnt.Wide(s, null) * h / 2) - new Pt(-u.Y, u.X) * (h / 2)), h, angle, s); }
    void Into(string edit, string layer, string color, IEnumerable<Entity> made) { var m = made.Select(e => e with { Layer = layer }).ToList(); doc.Edit(edit, p => { SiteTools.Layer(p, layer, color); p.Entities.AddRange(m); }); }

    void RegisterSurfaces()
    {
        const string labels = "C-TOPO-TEXT", gold = "#E8B878";
        cmd.Add("CREATESURFACE", "NEWSURFACE CREATESURFACEFROMTIN CREATESURFACECOMPOSITE", async () =>
        {
            int k = 1; while (doc.P.Surfaces.Any(s => s.Name == $"Surface {k}") || doc.P.SurfaceName == $"Surface {k}") k++; var from = doc.P.Groups.Select(g => g.Name).Prepend(AllPoints).Append(NoPts).ToArray(); var note = "It becomes the current surface; the present one is kept under Other surfaces and can be made current again at any time." + (doc.P.Roads.Count > 0 ? " The roads use the current surface." : "");
            var r = await Dlg.Form(this, "New surface", note, new("Name", $"Surface {k}", null, false), new("Points", from[0], from), new("Lines on layers (empty = all)", "", null, false), new("Max triangle edge (0 = off)", Ui.N(doc.P.MaxEdge))); if (r == null) return; var n = r[0].Trim(); Need(n.Length > 0, "Give the surface a name."); Need(!doc.P.Surfaces.Any(s => s.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) && !(doc.P.SurfaceOn && n.Equals(doc.P.SurfaceName ?? "Ground", StringComparison.OrdinalIgnoreCase)), $"There is already a surface \"{n}\"."); var e = D(r[3]); Need(e >= 0, "The largest edge cannot be negative.");
            var d = new SurfaceDef(r[1] == NoPts ? Project.NoPoints : r[1] == AllPoints ? null : r[1], e, null, Array.Empty<SurfaceEdit>(), r[2].Trim() == "" ? null : r[2].Trim()); doc.Edit("New surface", p => { p.StoreSurface(doc.Surf); p.StartSurface(n, d); p.BuildSurface(); }); side.SelectedIndex = 1; Say($"Surface \"{n}\": {Cur().T.Length / 3} triangles.");
        });
        cmd.Add("SETSURFACE", "CURRENTSURFACE", async () => { var o = doc.P.Surfaces.Select(s => s.Name).ToArray(); Need(o.Length > 0, "There is no other surface. CREATESURFACE makes one."); if (await Dlg.Form(this, "Current surface", $"Now: {(doc.P.SurfaceOn ? doc.P.SurfaceName ?? "Ground" : "none")}", new Dlg.F("Make current", o[0], o)) is { } r) MakeCurrent(doc.P.Surfaces.First(s => s.Name == r[0])); });

        // ---- manual changes ----
        cmd.Add("ADDSURFACEPOINT", "ASP", () => Each("Add surface point", async () => { if ((await cmd.Get("Point to add to the surface (Enter to finish)")).P is not { } p) return null; var on = p.Z ?? doc.Surf?.ElevationAt(p.P()); var z = (await cmd.Get("Elevation" + (on is { } v ? $" <{(p.Z == null ? "surface " : "")}{F3(v)}>" : ""), num: true)).Num ?? on; return z is { } h ? new SurfaceEdit(EditKind.AddPoint, new(p.X, p.Y, h)) : null; }));
        cmd.Add("DELETESURFACEPOINT", "DSP DELETESURFACEGRIDPOINT", () => Each("Delete surface point", async () => await Corner("Surface point to leave out (Enter to finish)") is { } p ? new(EditKind.DeletePoint, p) : null));
        cmd.Add("EDITSURFACEPOINT", "ESP", () => Each("Edit surface point", async () => await Corner("Surface point to change (Enter to finish)") is not { } p ? null : (await cmd.Get($"New elevation <{F3(p.Z)}>", num: true)).Num is { } z ? new(EditKind.MovePoint, p, p with { Z = z }) : null));
        cmd.Add("MOVESURFACEPOINT", "MSP", () => Each("Move surface point", async () => { if (await Corner("Surface point to move (Enter to finish)") is not { } p) return null; var b = new Vtx(p.X, p.Y, p.Z); return (await cmd.Get("New place", b, q => new[] { new LineEnt(b, q) })).P is { } q ? new(EditKind.MovePoint, p, new(q.X, q.Y, p.Z)) : null; }));
        cmd.Add("DELETESURFACELINE", "DSL", () => Each("Delete surface line", async () => await Side("Triangle side to delete (Enter to finish)") is { } s ? new(EditKind.DeleteLine, s.A, s.B) : null));
        cmd.Add("SWAPEDGE", "SWE", () => Each("Swap surface line", async () => await Side("Triangle side to swap (Enter to finish)") is { } s ? new(EditKind.SwapLine, s.A, s.B) : null));
        cmd.Add("RAISESURFACE", "LOWERSURFACE", async () => { Cur(); var r = await Dlg.Form(this, "Raise or lower the surface", "Negative lowers it. The survey points do not change.", new Dlg.F("Amount (m)", "0")); if (r == null || D(r[0]) == 0) return; Change("Raise surface", new(EditKind.Raise, default, new(0, 0, D(r[0])))); Say($"Surface raised by {F3(D(r[0]))} m."); });
        cmd.Add("PASTESURFACE", "EDITSURFACEPASTE", async () =>
        {
            Cur(); var s = Surfs().Where(x => x.Name != CurSurf).ToList(); Need(s.Count > 0, "There is no other surface or road design to paste."); var o = s.Select(x => x.Name).ToArray(); if (await Dlg.Form(this, "Paste surface", $"Inside its limits the pasted surface replaces \"{doc.P.SurfaceName ?? "Ground"}\". A copy is pasted: later changes of the other surface do not come through.", new Dlg.F("Surface to paste", o[0], o)) is not { } r) return;
            var f = s.First(x => x.Name == r[0]).Get()!; doc.Edit("Paste surface", p => { p.Edits.Add(new(EditKind.Paste, default) { Mesh = new(f.V, f.T), Name = r[0] }); p.BuildSurface(); }); Say($"\"{r[0]}\" pasted. {Cur().T.Length / 3} triangles.");
        });
        cmd.Add("CLEARSURFACEEDITS", "", () => { Need(doc.P.Edits.Count > 0, "The surface has no manual changes."); int n = doc.P.Edits.Count; doc.Edit("Clear surface changes", p => p.Edits.Clear()); Say($"{n} manual change(s) removed (UNDO restores them)."); return Task.CompletedTask; });

        // ---- comparison ----
        async Task<List<Pt>> Outline(string prompt) { var (e, _, _) = await One(prompt, x => SiteTools.IsClosed(x), "Pick a closed polyline or a circle."); if (e == null) throw new OperationCanceledException(); var p = e.Path(.01).ToList(); return p; }
        cmd.Add("SURFVOL", "VOLUMES VOLUMESDASHBOARD REPORTSURFACEVOLUME", async () =>
        {
            var s = Surfs(); Need(s.Count > 1, "Two surfaces are needed. Save, import or create another one first."); var o = s.Select(x => x.Name).ToArray(); const string whole = "Everything they share", poly = "Inside a closed polyline";
            var r = await Dlg.Form(this, "Volume between two surfaces", "Cut: the design is below the existing surface. Fill: above it.", new("Existing", o[0], o), new("Design", o[1], o), new("Area", whole, new[] { whole, poly }), new("Cut factor", Prefs.Get("SV_CUT", "1")), new("Fill factor", Prefs.Get("SV_FILL", "1")), new("Keep the difference as a surface", "No", new[] { "No", "Yes" })); if (r == null) return; Need(r[0] != r[1], "Choose two different surfaces."); double kc = Pos(r[3], "Cut factor"), kf = Pos(r[4], "Fill factor"); Prefs.Set("SV_CUT", r[3]); Prefs.Set("SV_FILL", r[4]);
            Surface a = s.First(x => x.Name == r[0]).Get()!, b = s.First(x => x.Name == r[1]).Get()!; var lim = r[2] == poly ? await Outline("Closed polyline or circle around the area") : null; Say("Calculating..."); var v = await Task.Run(() => Terrain.Between(a, b, lim)); string Q(double x) => x.ToString("#,0.0", Geo.Inv);
            var bal = v.Cut * kc - v.Fill * kf; var t = $"Existing: {r[0]}\nDesign: {r[1]}\n\nShared plan area: {Q(v.Area)} m²\nCut: {Q(v.Cut)} m³\nFill: {Q(v.Fill)} m³" + (kc != 1 || kf != 1 ? $"\nCut × {F3(kc)}: {Q(v.Cut * kc)} m³\nFill × {F3(kf)}: {Q(v.Fill * kf)} m³" : "") + $"\nBalance: {Q(Math.Abs(bal))} m³ {(Math.Abs(bal) < .05 ? "" : bal > 0 ? "surplus (cut)" : "short (fill)")}";
            if (r[5] == "Yes") { var n = Free($"{r[1].Replace(" (current)", "")} - {r[0].Replace(" (current)", "")}"); doc.Edit("Volume surface", p => p.Surfaces.Add(new(n, v.Diff))); t += $"\n\nKept as \"{n}\": its elevations are the fill height (+) or cut depth (-)."; }
            Say(t.Replace("\n\n", "\n").Replace("\n", "   ")); if (await Dlg.Ask(this, "Volume between two surfaces", t, "Close", "Write table") != 1) return; var at = await cmd.Point("Top left corner of the table"); var rows = new List<string[]> { new[] { "Area (m2)", Q(v.Area) }, new[] { "Cut (m3)", Q(v.Cut) }, new[] { "Fill (m3)", Q(v.Fill) }, new[] { "Cut factor / fill factor", $"{F3(kc)} / {F3(kf)}" }, new[] { "Balance (m3)", Q(bal) } }; Into("Volume table", labels, gold, Survey.Table(at.P(), await H(), $"{r[0]} to {r[1]}", new[] { "Item", "Quantity" }, rows, labels));
        });
        cmd.Add("CROPSURFACE", "CREATECROPSURFACE", async () => { var s = Cur(); var o = await Outline("Closed polyline or circle to cut out"); var m = Terrain.Crop(s, o, true); var r = await Dlg.Form(this, "Cropped surface", "The part inside becomes a separate surface with fixed triangles. The current surface does not change.", new Dlg.F("Name", Free((doc.P.SurfaceName ?? "Ground") + " crop"), null, false)); if (r == null || r[0].Trim() == "") return; var n = Free(r[0].Trim()); doc.Edit("Crop surface", p => p.Surfaces.Add(new(n, m))); Say($"Surface \"{n}\" with {m.T.Length / 3} triangles is under Other surfaces."); });
        cmd.Add("DEM", "IMPORTDEM CREATESURFACEGRIDFROMDEM", async () => { if (await Open("Import an elevation grid", T("ESRI ASCII grid", "*.asc", "*.grd", "*.txt")) is not { } f) return; var txt = Doc.ReadText(f); var (m, k) = await Task.Run(() => Terrain.Dem(txt)); var n = Free(Path.GetFileNameWithoutExtension(f)); doc.Edit("Import DEM", p => p.Surfaces.Add(new(n, m))); Say($"Surface \"{n}\" with {m.T.Length / 3} triangles is under Other surfaces." + (k > 1 ? $" The grid is large, so only one of every {k} rows and columns was used." : "")); });

        // ---- labels ----
        cmd.Add("SPOTLEVEL", "SPOT ADDSURFACESPOTELEVLABEL", async () => { var s = Cur(); var h = await H(); while ((await cmd.Get("Point to label (Enter to finish)")).P is { } p) { if (Cur().ElevationAt(p.P()) is not { } z) { Say("Outside the surface."); continue; } var q = p.P(); Into("Spot level", labels, gold, new Entity[] { new LineEnt(Vtx.Of(q - new Pt(h / 3, h / 3)), Vtx.Of(q + new Pt(h / 3, h / 3))), new LineEnt(Vtx.Of(q - new Pt(h / 3, -h / 3)), Vtx.Of(q + new Pt(h / 3, -h / 3))), new TextEnt(new(q.X + h * .7, q.Y - h / 2), h, 0, z.ToString("0.00", Geo.Inv)) }); } });
        cmd.Add("SPOTGRID", "ADDSPOTELEVLABELSONGRID", async () =>
        {
            var s = Cur(); var r = await Ask("Spot levels on a grid", null, N("SG_STEP", "Grid step (m)", "20"), N("SURF_H", "Text height (m)", "0.5")); double st = Pos(r[0], "Step"), h = Pos(r[1], "Text height"); var a = await cmd.Point("First corner"); var b = await cmd.Point("Opposite corner", a, q => new[] { Poly(Box.Of(new[] { a.P(), q.P() }) is var bx ? new Vtx[] { new(bx.X0, bx.Y0), new(bx.X1, bx.Y0), new(bx.X1, bx.Y1), new(bx.X0, bx.Y1) } : null!, true) }); var x = GridIn(a, b, st).Select(p => (p, z: s.ElevationAt(p))).Where(p => p.z != null).ToList(); Need(x.Count > 0, "No grid point falls on the surface.");
            Into("Spot levels", labels, gold, x.SelectMany(p => new Entity[] { new LineEnt(Vtx.Of(p.p - new Pt(h / 3, 0)), Vtx.Of(p.p + new Pt(h / 3, 0))), new LineEnt(Vtx.Of(p.p - new Pt(0, h / 3)), Vtx.Of(p.p + new Pt(0, h / 3))), new TextEnt(new(p.p.X + h * .5, p.p.Y + h * .3), h, 0, p.z!.Value.ToString("0.00", Geo.Inv)) })); Say($"{x.Count} spot levels on layer {labels}. They are plain texts: they do not follow later changes of the surface.");
        });
        cmd.Add("SLOPELABEL", "ADDSURFACESLOPELABEL", async () => { Cur(); var h = await H(); while ((await cmd.Get("Point to label with the slope (Enter to finish)")).P is { } p) { var s = Cur(); var i = s.Find(p.P()); if (i < 0) { Say("Outside the surface."); continue; } var d = s.Gradient(i) * -1; if (d.Len() < 1e-6) { Into("Slope label", labels, gold, new Entity[] { Lbl(p.P(), h, 0, "0.00%") }); continue; } var u = d * (1 / d.Len()); Pt a = p.P() - u * (3 * h), b = p.P() + u * (3 * h), n = new(-u.Y, u.X); var ang = Labels.Upright(u.Angle()); var up = Pt.Polar(ang + Math.PI / 2); Into("Slope label", labels, gold, new Entity[] { new LineEnt(Vtx.Of(a), Vtx.Of(b)), Poly(new[] { Vtx.Of(b - u * h + n * (h / 3)), Vtx.Of(b), Vtx.Of(b - u * h - n * (h / 3)) }), Lbl(p.P() + up * h, h, ang, (d.Len() * 100).ToString("0.00", Geo.Inv) + "%") }); } });
        cmd.Add("CONTOURLABEL", "ADDCONTOURLABELINGSINGLE", async () =>
        {
            Cur(); var h = await H(); while ((await cmd.Get("Click a contour (Enter to finish)")).P is not null)
            { var p = plan.W(plan.PointerPos); double best = Reach; Contour? c = null; Pt at = default; double ang = 0; foreach (var k in doc.Contours) for (int i = 1; i < k.Path.Count; i++) { var d = Geo.SegDist(p, k.Path[i - 1], k.Path[i]); if (d < best) { best = d; c = k; var v = k.Path[i] - k.Path[i - 1]; ang = v.Angle(); at = k.Path[i - 1] + v * Math.Clamp((p - k.Path[i - 1]).Dot(v) / v.Dot(v), 0, 1); } } if (c == null) Say("No contour there."); else Into("Contour label", labels, gold, new Entity[] { Lbl(at, h, Labels.Upright(ang), Ui.N(c.Z)) }); }
        });
        cmd.Add("CONTOURLABELLINE", "ADDCONTOURLABELING ADDCONTOURLABELINGGROUP CREATESURFCNTRLABELLINE", async () =>
        {
            Cur(); var r = await Ask("Contour labels along a line", "One label where the line crosses each contour.", O("CL_WHICH", "Contours", "Major", "All"), N("SURF_H", "Text height (m)", "0.5")); var h = Pos(r[1], "Text height"); while ((await cmd.Get("Start of the line (Enter to finish)")).P is { } a)
            { var b = await cmd.Point("End of the line", a, q => new[] { new LineEnt(a, q) }); var m = new List<Entity>(); foreach (var k in doc.Contours.Where(k => r[0] == "All" || Export.IsMajor(k.Z, doc.P.Major))) for (int i = 1; i < k.Path.Count; i++) if (Geo.Intersect(a.P(), b.P(), k.Path[i - 1], k.Path[i]) is { } x) m.Add(Lbl(x, h, Labels.Upright((k.Path[i] - k.Path[i - 1]).Angle()), Ui.N(k.Z))); if (m.Count == 0) Say("The line crosses no contours."); else { Into("Contour labels", labels, gold, m); Say($"{m.Count} label(s)."); } }
        });
        cmd.Add("EXTRACTCONTOURS", "", () => { Cur(); Need(doc.Contours.Count > 0, "There are no contours."); Into("Extract contours", "C-TOPO-CONT", "#8C7355", doc.Contours.Select(k => Poly((k.Closed && k.Path[0].Dist(k.Path[^1]) < 1e-9 ? k.Path.SkipLast(1) : k.Path).Select(p => Vtx.Of(p, k.Z)), k.Closed))); Say($"{doc.Contours.Count} contours copied to layer C-TOPO-CONT as polylines with elevations."); return Task.CompletedTask; });

        // ---- analysis ----
        cmd.Add("SURFACESTYLE", "CHANGESURFACESTYLE CREATESURFACESTYLE EDITSURFACESTYLE", async () => { var r = await Ask("Surface colours", "Slope with 5 bands uses the limits 2, 5, 10 and 25 %; other counts divide the range evenly. SURFACELEGEND writes the table of areas.", O("SS_BY", "Colour by", "None", "Elevation", "Slope"), N("SS_N", "Bands", "5")); int n = (int)D(r[1]); Need(n is >= 2 and <= 20, "Use 2 to 20 bands."); plan.Shade = r[0] == "None" ? null : new(r[0] == "Slope", n); });
        cmd.Add("SURFACELEGEND", "ADDSURFACELEGENDTABLE", async () =>
        {
            var s = Cur(); Need(plan.Shade != null, "Colour the surface first (SURFACESTYLE)."); var y = plan.Shade!; var l = y.Limits(s); var area = new double[y.Count]; foreach (var (p, b) in y.Of(s)) area[b] += Geo.Area(p); var all = area.Sum(); var f = y.Slope ? "0.0" : "0.00"; string Z(double v) => v.ToString(f, Geo.Inv); var at = await cmd.Point("Top left corner of the table"); Into("Surface legend", labels, gold, Survey.Table(at.P(), await H(), y.Slope ? "SLOPE (%)" : "ELEVATION", new[] { "No", "From", "To", "Area (m2)", "%" }, area.Select((a, i) => new[] { (i + 1).ToString(), Z(l[i]), Z(l[i + 1]), a.ToString("#,0.0", Geo.Inv), (100 * a / all).ToString("0.0", Geo.Inv) }).ToList(), labels, 0, y.Colors));
        });
        cmd.Add("WATERDROP", "CREATESURFACEWATERDROP", async () => { Cur(); while ((await cmd.Get("Where the drop falls (Enter to finish)")).P is { } p) { if (Cur().Find(p.P()) < 0) { Say("Outside the surface."); continue; } var (w, end) = Terrain.WaterDrop(Cur(), p.P()); if (w.Count < 2) { Say($"The water stays there: {end}."); continue; } Into("Water drop", "C-TOPO-WDRP", "#4DDCF0", new Entity[] { Poly(w.Select(q => new Vtx(q.X, q.Y, q.Z))) }); Say(FormattableString.Invariant($"Flows {w.Zip(w.Skip(1)).Sum(x => x.First.P().Dist(x.Second.P())):0.0} m, from {w[0].Z:0.00} down to {w[^1].Z:0.00}, ends at: {end}.")); } });
        cmd.Add("BREAKCHECK", "CHECKFORCONTOURPROBLEMS", () =>
        {
            var l = doc.P.SurfaceParts().Where(p => p.Role == PolyRole.Breakline).ToList(); Need(l.Count > 0, "The current surface has no breaklines or contour lines."); var x = Terrain.Crossings(l); if (x.Count == 0) { Say($"{l.Count} line(s) checked: none cross at different levels."); return Task.CompletedTask; }
            double r = 15 / plan.Scale; Into("Mark crossings", "C-TOPO-ERR", "#FF5555", x.Select(q => (Entity)new CircleEnt(Vtx.Of(q.P), r))); foreach (var q in x.Take(10)) Say(FormattableString.Invariant($"E {q.P.X:0.000}  N {q.P.Y:0.000}: levels {q.Z1:0.000} and {q.Z2:0.000}")); Say($"{x.Count} crossing(s) at different levels, circled on layer C-TOPO-ERR."); return Task.CompletedTask;
        });
    }
    static IEnumerable<Pt> GridIn(Vtx a, Vtx b, double st)
    {
        double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y); if ((x1 - x0) / st * ((y1 - y0) / st) > 20000) throw new InvalidDataException("That makes more than 20,000 points. Use a larger step.");
        for (var i = (long)Math.Ceiling(x0 / st - 1e-9); i * st <= x1 + 1e-9; i++) for (var j = (long)Math.Ceiling(y0 / st - 1e-9); j * st <= y1 + 1e-9; j++) yield return new(i * st, j * st);
    }
    Control[] SurfaceRibbonParts(Func<string, string, string, string, Button> B, Func<string, Button[], Control> G)
    {
        const string tri = "M3,20 L12,4 L21,20 Z", plus = " M12,11 L12,17 M9,14 L15,14", minus = " M9,14 L15,14", tab = "M3,4 L21,4 L21,20 L3,20 Z M3,9 L21,9 M10,4 L10,20";
        foreach (var (k, t) in new[] { ("MOVESURFACEPOINT", "Move a corner of the surface"), ("RAISESURFACE", "Raise or lower the whole surface"), ("CLEARSURFACEEDITS", "Remove all manual changes of the surface"), ("CONTOURLABEL", "Label one contour"), ("EXTRACTCONTOURS", "Contours as polylines with elevations"), ("SPOTGRID", "Surface levels on a grid"), ("SURFACELEGEND", "Table of areas for the surface colours"), ("DEM", "Surface from an ESRI ASCII grid (.asc)"), ("CROPSURFACE", "Part of the surface as a separate one") }) cmd.Tips[k] = t;
        return new[] {
            G("Surfaces", new[] { B("New", "M2,20 L8,7 L15,18 L22,9 M2,20 L15,18 M18,2 L18,8 M15,5 L21,5", "CREATESURFACE", "Another surface; the present one is kept"), B("Make current", "M2,20 L8,7 L15,18 L22,9 M4,5 L7,8 L13,2", "SETSURFACE", "Choose which surface the contours and roads use"), B("Paste", "M3,8 L15,8 L15,20 L3,20 Z M9,8 L9,3 L21,3 L21,15 L15,15", "PASTESURFACE", "Put another surface into this one"), B("Volume", "M2,8 L9,5 L15,9 L22,6 M2,17 L9,19 L15,14 L22,18 M6,9 L6,16 M12,9 L12,15 M18,9 L18,14", "SURFVOL", "Cut and fill between two surfaces") }),
            G("Edit triangles", new[] { B("Add point", tri + plus, "ADDSURFACEPOINT", "Add a point to the surface only"), B("Delete point", tri + minus, "DELETESURFACEPOINT", "Leave a point out of the surface"), B("Level", tri + " M12,16 L12,9 M10,11 L12,9 L14,11", "EDITSURFACEPOINT", "Change the level of a surface point"), B("Swap", "M3,12 L12,3 L21,12 L12,21 Z M12,3 L12,21", "SWAPEDGE", "Turn a triangle side to the other diagonal"), B("Delete line", "M3,12 L12,3 L21,12 L12,21 Z M9,9 L15,15 M15,9 L9,15", "DELETESURFACELINE", "Delete a triangle side") }),
            G("Labels & analysis", new[] { B("Contour labels", "M2,16 C7,4 14,22 22,8 M9,2 L15,22", "CONTOURLABELLINE", "Label contours along a line"), B("Spot level", "M6,6 L12,12 M12,6 L6,12 M14,9 L22,9", "SPOTLEVEL", "Write the level at a point"), B("Slope", "M3,18 L20,6 M14,6 L20,6 L18,11", "SLOPELABEL", "Slope arrow and percentage"), B("Water drop", "M12,3 C16,9 18,12 18,15 A6,6 0 0 1 6,15 C6,12 8,9 12,3", "WATERDROP", "Path of water from a point"), B("Colours", tab, "SURFACESTYLE", "Colour by elevation or slope"), B("Check lines", "M3,6 L21,18 M3,18 L21,6 M12,8 A4,4 0 1 1 11.9,8", "BREAKCHECK", "Breaklines that cross at different levels") }) };
    }
}
