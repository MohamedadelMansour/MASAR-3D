using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Masar.Core;
using APoint = Avalonia.Point;
namespace Masar.App;

/// <summary>A sheet of paper with windows on the drawing. The same code draws it on the screen and into the PDF.</summary>
public sealed class LayoutView : Control
{
    const double U = 96 / 25.4; readonly Doc doc; readonly bool print; public bool Mono;
    /// <summary>Name of the sheet shown.</summary>
    public new string? Name { get; private set; }
    public Layout? Sheet => doc.P.Layouts.FirstOrDefault(l => l.Name == Name);
    /// <summary>Chosen window (0..), note (1000..) or chart (SheetTools.Chart..); -1 = none.</summary>
    public int Pick { get => picks.Count > 0 ? picks[^1] : -1; set { picks.Clear(); if (value >= 0) picks.Add(value); } }
    readonly List<int> picks = new(); /// <summary>Everything chosen; the last one leads.</summary>
    public IReadOnlyList<int> Picks { get => picks; set { var n = value.ToList(); picks.Clear(); picks.AddRange(n); InvalidateVisual(); } }
    public bool Ortho, SnapOn = true; public event Action? Menu; public bool Inside { get; private set; }
    public event Action? Picked, Asked; public event Action<string>? Said, Asks; double zoom = 2; APoint pan; bool fit = true;
    Func<Pt, Pt, bool>? rect; Func<Pt, bool>? click; Pt? r0; Pt mouse; (int Grip, Pt From, Layout Was)? drag; APoint? slide; SheetView? live; int liveAt;
    Pt? marq; APoint slid; TaskCompletionSource<Pt?>? ask; Pt? askFrom; Func<Pt, IEnumerable<Entity>>? show; string askText = ""; (Pt P, bool On) near;
    readonly Dictionary<int, (SheetView V, int W, int Ver, RenderTargetBitmap B)> cache = new(); int version;

    public LayoutView(Doc d, bool print = false)
    {
        doc = d; this.print = print; ClipToBounds = true; Focusable = true; if (print) { zoom = U; fit = false; return; } over = new(this) { IsHitTestVisible = false }; LogicalChildren.Add(over); VisualChildren.Add(over);
        doc.Changed += () => { version++; if (Name != null && Sheet == null) Name = null; Pick = -1; live = null; Inside = false; NoBox(); InvalidateVisual(); };
    }
    /// <summary>What follows the mouse is drawn on its own, so that the sheet itself is not painted again at every move.</summary>
    sealed class Overlay : Control { readonly LayoutView v; public Overlay(LayoutView l) => v = l; public override void Render(DrawingContext c) => v.Marks(c); }
    readonly Overlay? over; void Light() => over?.InvalidateVisual(); public new void InvalidateVisual() { base.InvalidateVisual(); Light(); }
    protected override Size MeasureOverride(Size s) { over?.Measure(s); return default; } protected override Size ArrangeOverride(Size s) { over?.Arrange(new(s)); return s; }

    // ---- selection, as in the model ----
    /// <summary>A press shorter than this (ms) is a click, however far the hand moved meanwhile; only holding the button is a drag.</summary>
    const ulong Tap = 250; ulong pressed; APoint pressAt; bool open, shifted, again, hovering; int hover = -1;
    /// <summary>Where a click in the middle of a window was: it took the window, and it is also the first corner of a box. late = the same while the button is down for the second corner.</summary>
    Pt? soft, late;
    void NoBox() { marq = soft = late = null; open = false; }
    bool Far(Pt a, Pt b) => a.Dist(b) * zoom > 4;
    /// <summary>Second corner of a box. One that holds nothing takes what was clicked.</summary>
    void Box2(Pt a, Pt b, bool add, bool click)
    {
        NoBox(); if (Sheet is not { } l) return; var n = SheetTools.InBox(l, a, b).ToList(); if (n.Count == 0 && click && Hit(l, b) is >= 0 and var h) n.Add(h);
        if (add) n = picks.Concat(n).Distinct().ToList(); picks.Clear(); picks.AddRange(n); Picked?.Invoke(); Light();
    }
    /// <summary>The middle of a window, where a drag draws a box instead of moving the window.</summary>
    bool Middle(Layout l, int h, Pt m) => h is >= 0 and < 1000 && !Edge(l.Views[h], m);
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); hovering = false; hover = -1; soft = null; Light(); }
    public void Open(string? n) { Drop(); NoBox(); Commit(); Name = n; Pick = -1; Inside = false; fit = true; rect = null; click = null; foreach (var x in cache.Values) x.B.Dispose(); cache.Clear(); InvalidateVisual(); }
    /// <summary>Next two clicks give a rectangle on the paper, or one click a point.</summary>
    public void AskRect(Func<Pt, Pt, bool> f) { NoBox(); rect = f; r0 = null; InvalidateVisual(); } public void AskPoint(Func<Pt, bool> f) { NoBox(); click = f; InvalidateVisual(); }
    APoint S(Pt mm) => new(pan.X + mm.X * zoom, pan.Y - mm.Y * zoom); Pt M(APoint p) => new((p.X - pan.X) / zoom, (pan.Y - p.Y) / zoom);
    readonly Dictionary<SheetChart, List<Entity>> drawn = new(); int drawnAt = -1;
    List<Entity> Chart(SheetChart c) { if (drawnAt != version) { drawn.Clear(); drawnAt = version; } return drawn.TryGetValue(c, out var e) ? e : drawn[c] = doc.Chart(c).Flat().ToList(); }
    static readonly Dictionary<string, IBrush> Inks = new[] { ("P-GRID", "#B4B4B4"), ("X-GRID", "#B4B4B4"), ("P-GROUND", "#2E7D32"), ("X-GROUND", "#2E7D32"), ("P-DESIGN", "#C62828"), ("X-DESIGN", "#C62828"), ("X-DATUM", "#00838F"), ("X-PAVE", "#D9730D"), ("X-PIPE", "#1565C0") }.ToDictionary(x => x.Item1, x => (IBrush)PlanView.Br(x.Item2));
    IBrush Ink(Entity e) => e.Layer.EndsWith("-GRID") ? Inks[e.Layer] : Mono ? Brushes.Black : e.Color is { } h && Color.TryParse(h, out var k) ? Dark(k) : Inks.TryGetValue(e.Layer, out var own) ? own : e.Layer != "0" && doc.P.Layers.FirstOrDefault(y => y.Name == e.Layer) is { } ly && Color.TryParse(ly.Color, out k) ? Dark(k) : Brushes.Black;
    /// <summary>Colours made for a dark screen, on white paper; white and light grey become black.</summary>
    static IBrush Dark(Color k) { int hi = Math.Max(k.R, Math.Max(k.G, k.B)), lo = Math.Min(k.R, Math.Min(k.G, k.B)); return hi - lo < 40 && hi > 150 ? Brushes.Black : new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb((byte)(k.R * .7), (byte)(k.G * .7), (byte)(k.B * .7))); }
    SheetView At(Layout l, int i) => live != null && i == liveAt ? live : Shift(i) is var by && (by.X != 0 || by.Y != 0) ? l.Views[i] with { X = l.Views[i].X + by.X, Y = l.Views[i].Y + by.Y } : l.Views[i];
    Pt Shift(int id) => drag is { Grip: -1 } && picks.Contains(id) && (id >= 1000 || picks.Count > 1) ? noteBy : default;

    // ---- questions of the drawing tools ----
    public bool Asking => ask != null;
    /// <summary>One point on the sheet by click or typed; null = Enter.</summary>
    public Task<Pt?> Get(string prompt, Pt? from = null, Func<Pt, IEnumerable<Entity>>? preview = null) { Drop(); NoBox(); rect = null; click = null; r0 = null; ask = new(TaskCreationOptions.RunContinuationsAsynchronously); askFrom = from; show = preview; askText = prompt; Asks?.Invoke(prompt + ":"); Focus(); InvalidateVisual(); return ask.Task; }
    void Done(Pt? p) { var a = ask; ask = null; show = null; near = default; InvalidateVisual(); a?.TrySetResult(p); }
    /// <summary>Gives up the question, as Esc does.</summary>
    public bool Drop() { if (ask is not { } a) return false; ask = null; show = null; near = default; InvalidateVisual(); a.TrySetCanceled(); return true; }
    /// <summary>A typed answer: x,y  @dx,dy  length&lt;angle, or a length towards the cursor. In millimetres.</summary>
    public void Answer(string s)
    {
        if (ask == null) return; s = s.Trim(); if (s == "") { Done(null); return; } var f = askFrom; double a, b;
        if (s.Split('<') is { Length: 2 } g && f is { } o && Ui.Num(g[0].TrimStart('@'), out a) && Ui.Num(g[1], out b)) { Done(o + Pt.Polar(b * Math.PI / 180, a)); return; }
        if (s.TrimStart('@').Split(',') is { Length: 2 } q && Ui.Num(q[0], out a) && Ui.Num(q[1], out b)) { Done(s[0] == '@' && f is { } k ? k + new Pt(a, b) : new(a, b)); return; }
        if (f is { } z && Ui.Num(s, out a) && Aim(mouse) is var t && t.Dist(z) > 1e-9) { Done(z + (t - z) * (a / t.Dist(z))); return; } Said?.Invoke($"\"{s}\" is not valid here: x,y in mm, @dx,dy, length<angle or a length towards the cursor.");
    }
    /// <summary>Cursor with object snap, ortho and the half millimetre grid. Inside a window nothing is rounded.</summary>
    Core.Box[] worlds = Array.Empty<Core.Box>(); int worldsAt = -1;
    Pt Aim(Pt m)
    {
        near = default; if (Sheet is not { } l) return m; if (SnapOn)
        {
            double t = 10 / zoom; Pt? best = null; void Try(Pt p) { var d = p.Dist(m); if (d < t) { t = d; best = p; } } void Line(IReadOnlyList<Pt> p) { if (p.Count > 60) return; for (int i = 0; i < p.Count; i++) { Try(p[i]); if (i > 0) Try((p[i - 1] + p[i]) * .5); } }
            foreach (var e in l.Notes.Flat().Where(e => e is not (TextEnt or HatchEnt) && e.Bounds().Grow(t).Has(m))) { Line(e.Path(.05)); if (e is CircleEnt c) Try(c.C.P()); } foreach (var v in l.Views) Line(v.Outline()); foreach (var c in l.Charts) Line(Area.Rect(new(c.X, c.Y), new(c.X + c.W, c.Y + c.H)));
            foreach (var v in l.Views.Where(v => v.Has(m)))
            {
                var w = v.ToWorld(m); var r = t * v.Scale / 1000; var q = new Core.Box(w.X, w.Y, w.X, w.Y).Grow(r); var off = v.Frozen.Concat(doc.P.Layers.Where(x => !x.Visible).Select(x => x.Name)).ToHashSet(); void In(Pt p) => Try(v.ToPaper(p));
                if (worldsAt != version || worlds.Length != doc.P.Entities.Count) { worlds = doc.P.Entities.Select(e => e.Bounds()).ToArray(); worldsAt = version; }
                for (int n = 0; n < worlds.Length; n++) { if (!worlds[n].Hits(q)) continue; var e = doc.P.Entities[n]; if (off.Contains(e.Layer)) continue; foreach (var x in e.Flat()) { if (x is TextEnt or HatchEnt) continue; if (x is CircleEnt { C: var c }) In(c.P()); else if (x is PolyEnt { V: var pv }) for (int i = 0; i < pv.Length; i++) { In(pv[i].P()); if (i > 0) In((pv[i - 1].P() + pv[i].P()) * .5); } else if (x is LineEnt z) { In(z.A.P()); In(z.B.P()); In((z.A.P() + z.B.P()) * .5); } else foreach (var g in x.Grips()) In(g.P()); } }
                if (v.Points) foreach (var p in doc.P.Points) if (Math.Abs(p.P().X - w.X) < r && Math.Abs(p.P().Y - w.Y) < r) In(p.P());
            }
            if (best is { } b) { near = (b, true); return b; }
        }
        var free = l.Views.Any(v => v.Has(m)); var o = free ? m : new(Snap(m.X), Snap(m.Y)); return Ortho && askFrom is { } f ? Math.Abs(o.X - f.X) > Math.Abs(o.Y - f.Y) ? new(o.X, f.Y) : new(f.X, o.Y) : o;
    }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (ask != null && e.Key is Key.Enter or Key.Space && ask != null) { e.Handled = true; Done(null); } }

    /// <summary>The plan as one window shows it, at true paper size: 96 units per inch.</summary>
    PlanView Plan(SheetView v)
    {
        var p = new PlanView(doc, true) { Mono = Mono, Twist = v.Twist, Scale = 1000 / v.Scale * U, At = v.Scale, ShowGrid = false, ShowTin = v.Tin, ShowContours = v.Contours, ShowPoints = v.Points, ShowRoads = !v.Frozen.Contains(Roads), Frozen = v.Frozen.Length > 0 ? v.Frozen.ToHashSet() : null, Center = v.Center, Width = v.W * U, Height = v.H * U }; p.Measure(new(p.Width, p.Height)); p.Arrange(new(0, 0, p.Width, p.Height)); return p;
    }
    public const string Roads = "(roads)";
    public override void Render(DrawingContext c)
    {
        if (!print) c.FillRectangle(PlanView.Br("#3A4048"), new(Bounds.Size)); if (Sheet is not { } l) return; Fit(l);
        var page = new Rect(S(new(0, l.H)), S(new(l.W, 0))); if (!print) c.FillRectangle(PlanView.Br("#60000000"), page.Translate(new(5, 5))); c.FillRectangle(Brushes.White, page);
        bool photo = !print && l.Views.Length > 0 && doc.P.Pictures.Count > 0 && doc.P.Entities.Any(e => e is ImageEnt);
        for (int i = 0; i < l.Views.Length; i++)
        {
            var v = At(l, i); var box = new Rect(S(new(v.X, v.Y + v.H)), S(new(v.X + v.W, v.Y))); if (print) { using (Hole(c, v, box)) using (c.PushTransform(Matrix.CreateTranslation(box.X, box.Y))) Plan(v).Render(c); continue; } if (!box.Intersects(new(Bounds.Size))) continue;
            // on the screen each window is a picture, drawn again only when it, the zoom or the drawing changed
            var dpi = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1; var k = Math.Min(dpi, 4096 / Math.Max(box.Width, box.Height)); int w = Math.Max(1, (int)(box.Width * k)), h = Math.Max(1, (int)(box.Height * k)); if (!cache.TryGetValue(i, out var m) || Still(m.V, v) || m.W != w || m.Ver != version) { m.B?.Dispose(); var b = new RenderTargetBitmap(new(w, h), new(96, 96)); using (var g = b.CreateDrawingContext()) using (g.PushTransform(Matrix.CreateScale(w / (v.W * U), h / (v.H * U)))) Plan(v).Render(g); cache[i] = m = (v, w, version, b); } using var hole = Hole(c, v, box); c.DrawImage(m.B, new(m.B.Size), box); /* thin lines fade when the sheet is small: darken them, but not a picture */ if (!photo) for (var q = zoom * dpi / U; q < .8; q *= 2) using (c.PushRenderOptions(new() { BitmapBlendingMode = BitmapBlendingMode.Multiply })) c.DrawImage(m.B, new(m.B.Size), box);
        }
        var shown = live == null ? l : l with { Views = l.Views.Select((v, i) => At(l, i)).ToArray() }; int at = doc.P.Layouts.FindIndex(x => x.Name == Name); foreach (var e in Sheets.Frame(shown, at + 1, doc.P.Layouts.Count, TextLooks.Of(doc.P, TextLooks.Title)).Flat()) One(c, e, Brushes.Black); { int i = 1000; foreach (var e in SheetTools.Written(l, at + 1, doc.P.Layouts.Count)) { var by = Shift(i++); using (c.PushTransform(Matrix.CreateTranslation(by.X * zoom, -by.Y * zoom))) foreach (var x in e.Flat()) One(c, x, Ink(x)); } }
        for (int i = 0; i < l.Charts.Length; i++) { var q = l.Charts[i]; var by = Shift(SheetTools.Chart + i); var box = new Rect(S(new Pt(q.X, q.Y + q.H) + by), S(new Pt(q.X + q.W, q.Y) + by)); if (!print && !box.Intersects(new(Bounds.Size))) continue; using (c.PushTransform(Matrix.CreateTranslation(by.X * zoom, -by.Y * zoom))) using (c.PushClip(new Rect(S(new(q.X, q.Y + q.H)), S(new(q.X + q.W, q.Y))))) foreach (var e in Chart(q)) One(c, e, Ink(e)); }
    }
    void Fit(Layout l) { if (print) pan = new(0, l.H * zoom); else if (fit && Bounds.Width > 20) { zoom = Math.Min((Bounds.Width - 40) / l.W, (Bounds.Height - 50) / l.H); pan = new((Bounds.Width - l.W * zoom) / 2, (Bounds.Height + 20 + l.H * zoom) / 2); fit = false; } }
    void Marks(DrawingContext c)
    {
        if (Sheet is not { } l) return; Fit(l); if (hovering) { hovering = false; hover = Inside || ask != null || rect != null || click != null || marq != null || late != null || drag != null || slide != null ? -1 : Hit(l, mouse); if (soft != null && Middle(l, hover, mouse)) hover = -1; }
        if (hover >= 0 && !picks.Contains(hover) && SheetTools.Has(l, hover)) { var b = SheetTools.BoxOf(l, hover); c.DrawRectangle(null, new Pen(PlanView.Br("#A02F6FD0"), 1, DashStyle.Dash), new Rect(S(new(b.X0, b.Y1)), S(new(b.X1, b.Y0))).Inflate(2)); }
        var sel = new Pen(PlanView.Br("#2F6FD0"), 1.5); if (picks.Count > 1) foreach (var i in picks.Where(i => SheetTools.Has(l, i))) { var b = SheetTools.BoxOf(l, i); var by = Shift(i); c.DrawRectangle(null, i == Pick ? new Pen(sel.Brush, 2.5) : sel, new Rect(S(new Pt(b.X0, b.Y1) + by), S(new Pt(b.X1, b.Y0) + by)).Inflate(2)); }
        else if (Pick >= 0 && Pick < l.Views.Length) { var v = At(l, Pick); var b = new Rect(S(new(v.X, v.Y + v.H)), S(new(v.X + v.W, v.Y))); c.DrawRectangle(null, Inside ? new Pen(PlanView.Br("#2F6FD0"), 3) : sel, b); if (!Inside) foreach (var g in Corners(v)) { var s = S(g); c.DrawRectangle(PlanView.Br("#3D8BFF"), new Pen(Brushes.White), new Rect(s.X - 5, s.Y - 5, 10, 10)); } }
        else if (Pick >= 1000 && SheetTools.Has(l, Pick)) { var b = SheetTools.BoxOf(l, Pick); var by = Shift(Pick); c.DrawRectangle(null, sel, new Rect(S(new Pt(b.X0, b.Y1) + by), S(new Pt(b.X1, b.Y0) + by)).Inflate(3)); }
        if ((marq ?? late ?? soft) is { } q0 && (marq != null || Far(q0, mouse))) c.DrawRectangle(PlanView.Br(mouse.X < q0.X ? "#3052C468" : "#304D9FFF"), sel, new Rect(S(new(Math.Min(q0.X, mouse.X), Math.Max(q0.Y, mouse.Y))), S(new(Math.Max(q0.X, mouse.X), Math.Min(q0.Y, mouse.Y)))));
        if (ask != null) { var p = Aim(mouse); if (show != null) foreach (var e in show(p).Flat()) One(c, e, PlanView.Br("#2F6FD0")); var s = S(p); if (near.On) c.DrawRectangle(null, new Pen(PlanView.Br("#1E9E3E"), 2), new Rect(s.X - 6, s.Y - 6, 12, 12)); var x = new Pen(PlanView.Br("#2F6FD0"), 1); c.DrawLine(x, new(s.X - 14, s.Y), new(s.X + 14, s.Y)); c.DrawLine(x, new(s.X, s.Y - 14), new(s.X, s.Y + 14)); }
        if (rect != null && r0 is { } a) c.DrawRectangle(PlanView.Br("#304D9FFF"), sel, new Rect(S(new(Math.Min(a.X, mouse.X), Math.Max(a.Y, mouse.Y))), S(new(Math.Max(a.X, mouse.X), Math.Min(a.Y, mouse.Y)))));
        if (Hints) c.DrawText(Ui.Ft(ask != null ? askText + "   Enter or right click: finish    Esc: cancel" : rect != null ? "Two corners on the sheet: click or drag. Esc: cancel" : click != null ? "Click the place on the sheet. Esc: cancel" : Inside ? "Inside the window: drag moves the drawing, the wheel changes the scale. Double-click outside or Esc: back to the sheet" : "Click: choose, Shift adds    Two clicks or a drag: selection box    Drag a chosen thing: move, corners resize    Double-click a window: work inside it    Wheel: zoom    Middle drag: pan    Right click: menu", 11, Brushes.White), new(12, 8));
    }
    void One(DrawingContext c, Entity e, IBrush br)
    {
        var pen = new Pen(br, Math.Max(print ? .5 : .8, .18 * zoom)); if (e.Layer != "0" && doc.P.Layers.Any(y => !y.Visible && y.Name == e.Layer)) return; switch (e) { case ImageEnt i: Images.Draw(c, doc.P, i, S, print ? 3 : 2, null); break; case TextEnt t: Fonts.Draw(c, t, S(t.P.P()), zoom, br); break; case HatchEnt h: { var g = new StreamGeometry(); using (var x = g.Open()) foreach (var q in h.Loops) { x.BeginFigure(S(q[0]), true); foreach (var p in q.Skip(1)) x.LineTo(S(p)); x.EndFigure(true); } c.DrawGeometry(br, null, g); break; } default: { var p = e.Path(.02); for (int i = 0; i + 1 < p.Count; i++) c.DrawLine(pen, S(p[i]), S(p[i + 1])); break; } }
    }
    /// <summary>True when the picture of a window must be drawn again; moving the window on the paper does not change it.</summary>
    static bool Still(SheetView a, SheetView b) => a != b with { X = a.X, Y = a.Y };
    IDisposable Hole(DrawingContext c, SheetView v, Rect box)
    {
        if (v.Clip.Length < 3) return c.PushClip(box); var g = new StreamGeometry(); using (var x = g.Open()) { var o = v.Outline(); x.BeginFigure(S(o[0]), true); foreach (var p in o.Skip(1)) x.LineTo(S(p)); x.EndFigure(true); } return c.PushGeometryClip(g);
    }
    bool Edge(SheetView v, Pt m) { var o = v.Outline(); var d = double.MaxValue; for (int i = 0; i < o.Length; i++) d = Math.Min(d, Geo.SegDist(m, o[i], o[(i + 1) % o.Length])); return d * zoom < 6; }
    static Pt[] Corners(SheetView v) => new Pt[] { new(v.X, v.Y), new(v.X + v.W, v.Y), new(v.X + v.W, v.Y + v.H), new(v.X, v.Y + v.H) };

    // ---- changes ----
    /// <summary>Takes over a pan or scale made inside a window, as one undo step.</summary>
    public void Commit() { if (live is not { } v || Sheet is not { } l || liveAt >= l.Views.Length) { live = null; return; } int i = liveAt; var p = picks.ToList(); bool ins = Inside; live = null; if (l.Views[i] != v) { Change("Window on the drawing", x => x with { Views = x.Views.Select((q, k) => k == i ? v : q).ToArray() }); Picks = p; Inside = ins; } }
    public void Change(string name, Func<Layout, Layout> f) { var n = Name; doc.Edit(name, p => { int i = p.Layouts.FindIndex(l => l.Name == n); if (i >= 0) p.Layouts[i] = f(p.Layouts[i]); }); }
    public bool Escape() { if (Drop()) return true; soft = null; if (marq != null) NoBox(); else if (rect != null || click != null) { rect = null; click = null; r0 = null; } else if (Inside) { Commit(); Inside = false; } else if (Pick >= 0) Pick = -1; else return false; InvalidateVisual(); return true; }
    public void Delete() { if (Pick < 0 || Sheet == null) return; var p = picks.ToHashSet(); live = null; Inside = false; Change("Delete from sheet", x => SheetTools.Remove(x, p)); }
    int Hit(Layout l, Pt m) { double t = 6 / zoom; for (int i = l.Notes.Length - 1; i >= 0; i--) if (l.Notes[i] is var e && e.Bounds().Grow(t).Has(m) && (e is not (LineEnt or PolyEnt or CircleEnt or ArcEnt) || e.DistTo(m) <= t)) return 1000 + i; for (int i = l.Charts.Length - 1; i >= 0; i--) if (l.Charts[i].Has(m)) return SheetTools.Chart + i; for (int i = l.Views.Length - 1; i >= 0; i--) if (l.Views[i].Has(m)) return i; return -1; }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); if (Sheet is not { } l) return; var p = e.GetPosition(this); var m = M(p); var k = e.GetCurrentPoint(this).Properties; e.Pointer.Capture(this); Focus(); if (k.IsMiddleButtonPressed || k.IsRightButtonPressed) { slide = slid = p; return; } if (!k.IsLeftButtonPressed) return;
        mouse = m; hover = -1; pressed = e.Timestamp; pressAt = p; if (ask != null) { Done(Aim(m)); return; } if (click is { } f) { click = null; f(m); InvalidateVisual(); return; } if (rect != null) { again = r0 != null; r0 ??= m; return; }
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.ClickCount == 2) { NoBox(); Commit(); l = Sheet!; int h = Hit(l, m); if (h is >= 0 and < 1000) { Inside = !(Inside && Pick == h); Pick = h; drag = null; } else { Inside = false; Pick = h; if (h >= 1000) Asked?.Invoke(); } Picked?.Invoke(); InvalidateVisual(); return; }
        if (open && marq is { } first) { if (Far(first, m)) Box2(first, m, shift || shifted, true); else NoBox(); Light(); return; } // the second click closes the box
        if (Inside) { if (Pick < l.Views.Length && At(l, Pick).Has(m)) { if (At(l, Pick).Locked) Said?.Invoke("This window is locked (VPPROP)."); else drag = (-2, m, l); return; } Commit(); Inside = false; l = Sheet!; }
        late = soft; soft = null; if (picks.Count == 1 && Pick < l.Views.Length) { var g = Corners(l.Views[Pick]); for (int i = 0; i < 4; i++) if (g[i].Dist(m) * zoom < 9) { late = null; drag = (i, m, l); return; } }
        int hit = Hit(l, m); if (hit < 0 || Middle(l, hit, m) && (shift || !picks.Contains(hit))) { if (!shift && late == null) Pick = -1; marq = m; shifted = shift; } // a drag from inside a window draws a selection box; a click takes the window
        else if (shift) { if (late == null && !picks.Remove(hit)) picks.Add(hit); } else { if (picks.Contains(hit)) { picks.Remove(hit); picks.Add(hit); } else Pick = hit; drag = (-1, m, l); }
        if (late == null) Picked?.Invoke(); Light();
    }
    static SheetView Resize(SheetView v, int g, Pt to) { double x0 = v.X, y0 = v.Y, x1 = v.X + v.W, y1 = v.Y + v.H; if (g is 0 or 3) x0 = Math.Min(to.X, x1 - 5); else x1 = Math.Max(to.X, x0 + 5); if (g is 0 or 1) y0 = Math.Min(to.Y, y1 - 5); else y1 = Math.Max(to.Y, y0 + 5); var n = v with { X = x0, Y = y0, W = x1 - x0, H = y1 - y0 }; return n with { Center = v.ToWorld(new((x0 + x1) / 2, (y0 + y1) / 2)) }; }
    static double Snap(double v) => Math.Round(v * 2) / 2; Pt noteBy;
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); var p = e.GetPosition(this); mouse = M(p); if (slide is { } s) { pan += p - s; slide = p; InvalidateVisual(); return; }
        if (drag is { } d && (d.Grip == -2 || e.Timestamp - pressed >= Tap)) Drag(d); else { hovering = true; Light(); }
    }
    void Drag((int Grip, Pt From, Layout Was) d)
    {
        if (Sheet is not { } l) return; var by = mouse - d.From; if (d.Grip != -2 && !Far(mouse, d.From) && live == null && noteBy == default) return; late = null;
        if (Pick is >= 0 and < 1000 && (picks.Count == 1 || d.Grip != -1)) { var v = d.Was.Views[Pick]; liveAt = Pick; if (d.Grip == -2) { var c = At(l, Pick); live = c with { Center = c.Center + (c.ToWorld(d.From) - c.ToWorld(mouse)) }; drag = d with { From = mouse }; } else live = d.Grip >= 0 ? Resize(v, d.Grip, new(Snap(mouse.X), Snap(mouse.Y))) : v with { X = Snap(v.X + by.X), Y = Snap(v.Y + by.Y) }; } else noteBy = picks.Any(i => i is < 1000 or >= SheetTools.Chart) ? new(Snap(by.X), Snap(by.Y)) : by; InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); e.Pointer.Capture(null); var at = e.GetPosition(this); if (slide != null) { slide = null; if (e.InitialPressMouseButton == MouseButton.Right && Math.Abs(at.X - slid.X) + Math.Abs(at.Y - slid.Y) < 5) { if (ask != null) Done(null); else if (Sheet is { } s) { NoBox(); int h = Hit(s, M(at)); if (!Inside && !picks.Contains(h)) Pick = h; Picked?.Invoke(); InvalidateVisual(); Menu?.Invoke(); } } return; }
        if (e.InitialPressMouseButton != MouseButton.Left || Sheet is not { } l) return; mouse = M(at); var down = M(pressAt); bool tap = e.Timestamp - pressed < Tap, still = !Far(mouse, down); // a click by a moving hand: what counts is where the button went down
        if (rect is { } f && r0 is { } a) { if (!Far(mouse, a) || tap && !again) { Light(); return; } rect = null; r0 = null; var b = again && tap ? down : mouse; if (!f(new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y))) && rect == null) rect = f; InvalidateVisual(); return; }
        if (late is { } corner && (tap || still)) { drag = null; live = null; noteBy = default; if (Far(corner, down)) Box2(corner, down, e.KeyModifiers.HasFlag(KeyModifiers.Shift), true); else NoBox(); Light(); return; }
        late = null; if (marq is { } q0 && !open)
        {
            if (!tap && !still) { Box2(q0, mouse, shifted, false); return; } int h = Hit(l, q0); if (h < 0) { open = true; Light(); return; } // first corner; the second click closes the box
            marq = null; if (!shifted) Pick = h; else if (!picks.Remove(h)) picks.Add(h); soft = q0; Picked?.Invoke(); Light(); return;
        }
        if (drag is { } d)
        {
            if (d.Grip != -2 && !tap) Drag(d); drag = null; if (d.Grip == -2) return; if (live == null && noteBy == default) { if (d.Grip == -1 && Middle(l, Hit(l, down), down)) soft = down; Light(); return; }
            if (d.Grip == -1 && (Pick >= 1000 || picks.Count > 1)) { var ids = picks.ToList(); var by = noteBy; noteBy = default; Change("Move on the sheet", x => SheetTools.Move(x, ids.ToDictionary(i => i, _ => by))); Picks = ids; } else Commit(); noteBy = default; InvalidateVisual();
        }
    }
    /// <summary>Moves and enlarges the sheet by fingers.</summary>
    public void Slide(APoint from, APoint to, double by) { var m = M(from); zoom = Math.Clamp(zoom * by, .2, 60); pan = new(to.X - m.X * zoom, to.Y + m.Y * zoom); InvalidateVisual(); }
    /// <summary>Says what the mouse does.</summary>
    public bool Hints = true;
    public void Whole() { fit = true; InvalidateVisual(); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); if (Sheet is not { } l || e.Delta.Y == 0) return; var p = e.GetPosition(this); var f = Math.Pow(1.2, e.Delta.Y); if (Inside && Pick >= 0 && Pick < l.Views.Length && At(l, Pick) is var v && v.Has(M(p))) { if (v.Locked) { Said?.Invoke("The scale of this window is locked (VPPROP)."); return; } var w = v.ToWorld(M(p)); liveAt = Pick; var n = v with { Scale = Math.Clamp(Math.Round(v.Scale / f, v.Scale > 100 ? 0 : 2), .1, 1e7) }; live = n with { Center = n.Center + (w - n.ToWorld(M(p))) }; InvalidateVisual(); return; }
        var m = M(p); zoom = Math.Clamp(zoom * f, .2, 60); pan = new(p.X - m.X * zoom, p.Y + m.Y * zoom); InvalidateVisual();
    }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); if (!print) fit = true; InvalidateVisual(); }
    public void Fit() { fit = true; InvalidateVisual(); }
    public Pt PaperAt(APoint p) => M(p); public APoint ScreenAt(Pt mm) => S(mm);
    /// <summary>Sheet for the PDF, laid out at its true size.</summary>
    public static LayoutView Page(Doc d, Layout l, bool mono) { var v = new LayoutView(d, true) { Mono = mono, Name = l.Name, Width = l.W * U, Height = l.H * U }; v.Measure(new(v.Width, v.Height)); v.Arrange(new(0, 0, v.Width, v.Height)); return v; }
}
