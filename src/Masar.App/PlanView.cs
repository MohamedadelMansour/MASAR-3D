using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Masar.Core;
using APoint = Avalonia.Point;
namespace Masar.App;

/// <summary>One box of the dynamic input: Typed = held by the user, Active = being typed.</summary>
public sealed record DynBox(string Label, string Text, bool Typed, bool Active);
public sealed record DynTip(string Prompt, List<DynBox> Boxes, bool Options);

public sealed class PlanView : Control
{
    readonly Doc doc; readonly Overlay over; readonly Chosen? marks; readonly Still? still;
    public Pt Center = new(0, 0); public double Scale = 4;
    /// <summary>View angle in radians, counter-clockwise (VIEWTWIST). Only the picture turns; coordinates never change.</summary>
    public double Twist { get => twist; set { twist = value; (cos, sin) = value == 0 ? (1, 0) : (Math.Cos(value), Math.Sin(value)); Redraw(); } }
    double twist, cos = 1, sin;
    /// <summary>Everything about how the plan is seen, for undo.</summary>
    public (Pt Center, double Scale, double Twist) Look { get => (Center, Scale, twist); set { (Center, Scale, Twist) = value; } }
    /// <summary>Dynamic input: holds the cursor to typed values, and what to show beside it.</summary>
    public Func<Vtx, Vtx?>? Hold; public Func<DynTip?>? Tip; bool held;
    public APoint? Hovering => inside ? mouse : null;
    public void Retrack() { Track(mouse); over.InvalidateVisual(); }
    /// <summary>World to view axes (x right, y up on the screen) and back.</summary>
    public Pt Turn(Pt p) => new(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
    public Pt Back(Pt p) => new(p.X * cos + p.Y * sin, p.Y * cos - p.X * sin);
    /// <summary>Corners of the rectangle that looks upright on the screen between two world points.</summary>
    public Pt[] ScreenRect(Pt a, Pt b) => twist == 0 ? Area.Rect(a, b) : Area.Rect(new(0, 0), Turn(b - a)).Select(q => Back(q) + a).ToArray();
    /// <summary>User coordinate system for typing and drawing; objects always keep world coordinates.</summary>
    public (Pt O, double A) Ucs = (new(0, 0), 0); public bool UcsOn => Ucs.A != 0 || Ucs.O != new Pt(0, 0);
    public Vtx ToUcs(Vtx v) { if (!UcsOn) return v; Pt d = v.P() - Ucs.O, u = Pt.Polar(Ucs.A); return new(d.Dot(u), u.Cross(d), v.Z); }
    public Vtx FromUcs(Vtx v) { if (!UcsOn) return v; var u = Pt.Polar(Ucs.A); return Vtx.Of(Ucs.O + u * v.X + new Pt(-u.Y, u.X) * v.Y, v.Z); }
    public Vtx[] UcsRect(Vtx a, Vtx b) { Vtx p = ToUcs(a), q = ToUcs(b); return Area.Rect(p.P(), q.P()).Select(x => FromUcs(Vtx.Of(x))).ToArray(); }
    List<(Pt, double, double)> past = new(); DateTime kept;
    /// <summary>How one file is seen: view, coordinate system, earlier views and surface colours. Null = as in a new file.</summary>
    public object? Seen
    {
        get => (Look, Ucs, past, shade); set { ((Pt, double, double), (Pt, double), List<(Pt, double, double)>, ShadeStyle?) v = value == null ? ((new(0, 0), 4, 0), (new(0, 0), 0), new(), null) : (((Pt, double, double), (Pt, double), List<(Pt, double, double)>, ShadeStyle?))value; past = v.Item3; kept = default; Ucs = v.Item2; Shade = v.Item4; Look = v.Item1; }
    }
    /// <summary>Remembers the view for ZOOM Previous; quick steps of the wheel count as one.</summary>
    public void Keep() { var now = DateTime.UtcNow; if ((now - kept).TotalSeconds > 1 && (past.Count == 0 || past[^1] != Look)) { past.Add(Look); if (past.Count > 50) past.RemoveAt(0); } kept = now; }
    public bool Back() { if (past.Count == 0) return false; Look = past[^1]; past.RemoveAt(past.Count - 1); return true; }
    ShadeStyle? shade; Surface? shadeOf; List<(Pt[] Poly, int Band)> bands = new();
    /// <summary>Colours of the current surface by elevation or slope; null = none.</summary>
    public ShadeStyle? Shade { get => shade; set { shade = value; shadeOf = null; InvalidateVisual(); } }
    public bool ShowTin, ShowContours = true, ShowPoints = true, ShowGrid = true, Snap = true, Ortho;
    public new Vtx Cursor; public Pt? OrthoBase; public Func<Vtx, IEnumerable<Entity>>? Preview; public bool Picking;
        /// <summary>Printing: dark ink on white, no grid or cursor.</summary>
    public bool Paper, Mono;
    /// <summary>What can be selected right now; commands narrow this.</summary>
    public Func<Entity, bool> PickEnts = _ => true; public bool PickPts = true, PickLocked;
    static int Size(string key, int def, int lo, int hi) => int.TryParse(Prefs.Get(key, ""), out var v) ? Math.Clamp(v, lo, hi) : def;
    /// <summary>Cursor settings: cross-hair length (% of the window), half side of the pick box, reach of object snap and half side of a grip (pixels).</summary>
    public int CrossPct = Size("CURSORSIZE", 5, 1, 100), PickBox = Size("PICKBOX", 5, 1, 30), Reach = Size("APERTURE", 11, 4, 40), GripSize = Size("GRIPSIZE", 4, 2, 15); public string CrossColor = Prefs.Get("CURSORCOLOR", "#FFFFFF");
    /// <summary>The command wants one object, not a point: pick box only, no snapping.</summary>
    public bool PickOne;
    /// <summary>One kind of snap for the next point only ("none" = no snap).</summary>
    public string? SnapOnly;
    /// <summary>Several objects under the pick box are offered as a list.</summary>
    public bool Cycling = Prefs.Get("SELECTIONCYCLING", "Off") == "On"; public event Action<IReadOnlyList<object>, bool>? Cycle; int under;
    public void Light(object? o) { hoverDue = false; hover = o; over.InvalidateVisual(); }
    public void TakeOne(object o, bool shift) { if (o is Entity e ? doc.P.Entities.Contains(e, ReferenceEqualityComparer.Instance) : o is SurveyPoint q0 && doc.P.Points.Contains(q0)) Take(o is Entity x ? new[] { x } : Array.Empty<Entity>(), o is SurveyPoint q ? new[] { q } : Array.Empty<SurveyPoint>(), shift, 1); }
    /// <summary>Objects a command could take at a click, nearest first.</summary>
    public List<Entity> HitAll(Pt p) { var t = (PickBox + 2) / Scale; var q = new Box(p.X, p.Y, p.X, p.Y).Grow(t); return Within(q).Select(x => x.E).Where(e => doc.Usable(e) && PickEnts(e)).Select(e => (e, d: e.DistTo(p))).Where(x => x.d <= t).OrderBy(x => x.e is HatchEnt or ImageEnt).ThenBy(x => x.d).Select(x => x.e).ToList(); }
    /// <summary>Leaves a selection window that was started outside a command.</summary>
    public bool DropArea() { if (area == null || PickLocked) return false; area = null; dragging = false; down = null; over.InvalidateVisual(); return true; }
    public bool CancelGrip() { if (grip == null) return false; grip = null; gripAt = null; snap = null; over.InvalidateVisual(); return true; }
    public event Action<Vtx>? Clicked; public event Action? Moved; public event Action<bool>? RightClicked;
    (string kind, APoint at)? snap; APoint? pan; APoint mouse; bool inside;
    (Entity? e, int road, int i)? grip;

    public PlanView(Doc d, bool paper = false)
    {
        doc = d; ClipToBounds = true; Paper = paper; if (paper) { over = new(this); return; } Cursor_(StandardCursorType.None); over = new(this) { IsHitTestVisible = false }; marks = new(this) { IsHitTestVisible = false }; still = new(this, c => { var t = System.Diagnostics.Stopwatch.GetTimestamp(); Draw(c); Took = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds; }); foreach (var c in new Control[] { marks, over }) { VisualChildren.Add(c); LogicalChildren.Add(c); }
        doc.Changed += () => { hover = downOn = null; boxesOf = null; Redraw(); }; doc.SelChanged += Refresh;
    }
    protected override Size MeasureOverride(Size s) { marks?.Measure(s); over.Measure(s); return default; }
    protected override Size ArrangeOverride(Size s) { marks?.Arrange(new(s)); over.Arrange(new(s)); return s; }
    void Cursor_(StandardCursorType t) => base.Cursor = new Cursor(t);
    public APoint S(Pt p) { var d = Turn(p - Center); return new(d.X * Scale + Bounds.Width / 2, Bounds.Height / 2 - d.Y * Scale); }
    public Pt W(APoint p) => Back(new((p.X - Bounds.Width / 2) / Scale, (Bounds.Height / 2 - p.Y) / Scale)) + Center;
    public static readonly (string Kind, string Name)[] SnapKinds = { ("end", "Endpoint"), ("mid", "Midpoint"), ("center", "Center"), ("quad", "Quadrant"), ("int", "Intersection"), ("node", "Node (points, text)"), ("perp", "Perpendicular"), ("tan", "Tangent"), ("near", "Nearest") };
    /// <summary>Object snaps in use. Nearest starts off, because it catches every click close to a line.</summary>
    public readonly HashSet<string> SnapModes = Prefs.Get("OSNAP", "end,mid,center,quad,int,node,perp,tan").Split(',').ToHashSet();
    /// <summary>Raw pointer position, before snapping.</summary>
    public APoint PointerPos => mouse;
    public void Redraw() { InvalidateVisual(); Refresh(); }
    public void Refresh() { marks?.InvalidateVisual(); over.InvalidateVisual(); }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Redraw(); }

    public void ZoomTo(Box b)
    {
        if (b.IsEmpty() || Bounds.Width < 10) return; Keep(); Center = new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); if (twist != 0) b = Box.Of(Area.Rect(new(b.X0, b.Y0), new(b.X1, b.Y1)).Select(q => Turn(q - Center)));
        Scale = Fit(b); Redraw();
    }
    /// <summary>Everything, fitted along the screen: a turned view is measured on the objects, not on the corners of their boxes.</summary>
    public void ZoomAll()
    {
        var x = Extents(); if (twist == 0 || x.IsEmpty()) { ZoomTo(x); return; } var p = new List<Pt>(); void Corners(Box q) { if (!q.IsEmpty()) p.AddRange(Area.Rect(new(q.X0, q.Y0), new(q.X1, q.Y1))); }
        p.AddRange(doc.P.Points.Select(q => q.P())); foreach (var e in doc.P.Entities) { if (e is not (TextEnt or HatchEnt or PointEnt) && e.Path(0.3 / Scale) is { Count: > 1 } l) p.AddRange(l); else Corners(e.Bounds()); } if (doc.Surf is { } s) p.AddRange(s.V.Select(q => q.P())); foreach (var r in doc.P.Roads) p.AddRange(r.Pis.Select(q => q.P()));
        var o = new Pt(x.X0, x.Y0); var b = Box.Of(p.Select(q => Turn(q - o))); ZoomTo(x); if (Bounds.Width < 10) return; Center = Back(new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2)) + o; Scale = Fit(b); Redraw();
    }
    double Fit(Box b) => Math.Clamp(Math.Min(Bounds.Width / Math.Max(b.X1 - b.X0, 1e-3), Bounds.Height / Math.Max(b.Y1 - b.Y0, 1e-3)) * 0.9, 1e-5, 1e5);
    public Box Extents()
    {
        var b = Box.Of(doc.P.Points.Select(p => p.P())); foreach (var e in doc.P.Entities) b = b.Add(e.Bounds()); if (doc.Surf is { } s) b = b.Add(s.Bounds); foreach (var r in doc.P.Roads) b = b.Add(Box.Of(r.Pis.Select(p => p.P()))); return b;
    }

    // ---- touch: the phone program holds the fingers itself and tells the view where the picture went ----
    public void Slide(APoint from, APoint to, double by) { var w = W(from); Keep(); Scale = Math.Clamp(Scale * by, 1e-5, 1e5); Center += w - W(to); Redraw(); }
    /// <summary>The nearest object snap within reach of a place, for a finger.</summary>
    public Vtx? SnapNear(Pt w) => FindSnap(w)?.v;
    /// <summary>How long the last full drawing took (ms).</summary>
    public double Took { get; private set; }

    // ---- input ----
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this); var w = W(p); Keep(); Scale = Math.Clamp(Scale * Math.Pow(1.2, e.Delta.Y), 1e-5, 1e5); var q = W(p); Center += w - q; Track(p); Redraw(); e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); var p = e.GetPosition(this); var b = e.GetCurrentPoint(this).Properties; Track(p);
        if (b.IsMiddleButtonPressed) { if (e.ClickCount == 2) ZoomAll(); else { Keep(); pan = p; Cursor_(StandardCursorType.SizeAll); e.Pointer.Capture(this); } }
        else if (b.IsRightButtonPressed) { }
        else if (b.IsLeftButtonPressed)
        {
            if (Picking) { Clicked?.Invoke(Cursor); return; }
            if (grip != null) { DropGrip(); return; } // second click of a click-click grip move
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (area != null) { AreaPoint(W(p), shift); return; }
            pressed = e.Timestamp; pressAt = p; if (OverGrip(p) is { } g) { grip = g; gripAt = p; e.Pointer.Capture(this); return; }
            downOn = Under(p);
            down = p; e.Pointer.Capture(this);
        }
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this); inside = true;
        if (pan is { } q) { Center -= Back(new Pt((p.X - q.X) / Scale, -(p.Y - q.Y) / Scale)); pan = p; mouse = p; Redraw(); return; }
        if (down is { } d && Math.Abs(p.X - d.X) + Math.Abs(p.Y - d.Y) > 6) { down = null; dragging = true; area = LassoDrag ? new(p.X < d.X ? Kind.CPolygon : Kind.WPolygon, new() { W(d) }) : new(Kind.Auto, new() { W(d) }); }
        if (dragging && LassoDrag && area is { } a && a.P[^1].Dist(W(p)) * Scale > 3) a.P.Add(W(p));
        Track(p); hoverDue = true; over.InvalidateVisual(); Moved?.Invoke(); // a mouse can report 1000 moves a second: what lies under it is looked up once per picture
    }
    protected override void OnPointerExited(PointerEventArgs e) { inside = hoverDue = false; hover = null; over.InvalidateVisual(); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var p = e.GetPosition(this); if (pan != null) Cursor_(StandardCursorType.None); pan = null; e.Pointer.Capture(null); if (e.InitialPressMouseButton == MouseButton.Right) { RightClicked?.Invoke(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); return; } bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool tap = e.Timestamp - pressed < Tap; if (tap && dragging) { dragging = false; area = null; down = pressAt; } // a click by a moving hand: what counts is where the button went down
        if (grip != null && gripAt is { } g0) { gripAt = null; if (!tap && Math.Abs(p.X - g0.X) + Math.Abs(p.Y - g0.Y) > 4) DropGrip(); } // a plain click leaves the grip hot
        if (down != null && downOn is { } hit) { down = null; if (Cycling && cycle == 0 && Cycle != null && Candidates(pressAt) is { Count: > 1 } many) Cycle(many, shift); else Take(hit is Entity x ? new[] { x } : Array.Empty<Entity>(), hit is SurveyPoint q ? new[] { q } : Array.Empty<SurveyPoint>(), shift, 1); } // a click takes the object, a drag draws an area even when it starts on one
        else if (down is { } r0) { down = null; if (Civil?.Invoke(W(r0)) != true) area = new(Kind.Auto, new() { W(r0) }); } // first corner; the second click closes the window
        else if (dragging) { dragging = false; if (area?.K == Kind.Auto) AreaPoint(W(p), shift); else FinishArea(shift); }
        over.InvalidateVisual();
    }
    void DropGrip()
    {
        if (grip is not { } g) return; grip = null; gripAt = null; var to = Cursor;
        if (g.e is { } ent) { var n = ent.MoveGrip(g.i, to); int at = doc.P.Entities.FindIndex(x => ReferenceEquals(x, ent)); if (at >= 0) { doc.Edit("Grip edit", d => d.Entities[at] = n); doc.Select(new[] { n }, true); } }
        else if (g.road < doc.P.Roads.Count && g.i < doc.P.Roads[g.road].Pis.Length) doc.Edit("Move PI", d => { var r = d.Roads[g.road]; var pi = (Pi[])r.Pis.Clone(); pi[g.i] = pi[g.i] with { X = to.X, Y = to.Y }; d.Roads[g.road] = r with { Pis = pi }; });
    }

    // ---- selection, as in AutoCAD ----
    public enum Kind { Auto, Window, Crossing, WPolygon, CPolygon, Fence }
    sealed record AreaPick(Kind K, List<Pt> P);
    AreaPick? area; APoint? down, gripAt; APoint pressAt; ulong pressed;
    /// <summary>A press shorter than this (ms) is a click, however far the hand moved meanwhile; only holding the button is a drag.</summary>
    const ulong Tap = 250;
    bool dragging, hoverDue; object? hover, downOn; int cycle; APoint cycleAt;
    /// <summary>Press and drag draws a lasso (as AutoCAD does) instead of a rectangle.</summary>
    public bool LassoDrag = Prefs.Get("PICKDRAG", "Lasso") == "Lasso";
    /// <summary>Clicks take objects out of the selection (the Remove option).</summary>
    public bool Removing;
    /// <summary>After each step: objects found, objects that changed state.</summary>
    public event Action<int, int>? Picked;
    public bool AreaOn => area != null;
    /// <summary>Click where no drawing object lies; true when it took a design object.</summary>
    public Func<Pt, bool>? Civil; public List<IReadOnlyList<Pt>>? Glow;
    public Pt? AreaLast => area?.P.LastOrDefault();
    public void StartArea(Kind k) { area = new(k, new()); over.InvalidateVisual(); }
    /// <summary>Drops an unfinished window or a hot grip; false when there was none.</summary>
    public bool CancelArea() { bool had = area != null || grip != null; area = null; grip = null; gripAt = down = null; dragging = false; over.InvalidateVisual(); return had; }
    public void AreaPoint(Pt w, bool remove = false)
    {
        if (area is not { } a) return; a.P.Add(w); if (a.K is Kind.Auto or Kind.Window or Kind.Crossing && a.P.Count == 2) FinishArea(remove); over.InvalidateVisual();
    }
    public bool AreaUndo() { if (area is not { P.Count: > 0 } a) return false; a.P.RemoveAt(a.P.Count - 1); over.InvalidateVisual(); return true; }
    /// <summary>Space during a lasso: window, crossing, fence.</summary>
    public bool CycleLasso() { if (!dragging || area is not { } a || a.K == Kind.Auto) return false; area = a with { K = a.K == Kind.WPolygon ? Kind.CPolygon : a.K == Kind.CPolygon ? Kind.Fence : Kind.WPolygon }; over.InvalidateVisual(); return true; }
    /// <summary>The area as drawn: rectangles get their four corners. Null while it is too small to use.</summary>
    (Kind K, Pt[] P)? Shape(AreaPick a, Pt? next)
    {
        var p = next is { } n ? a.P.Append(n).ToArray() : a.P.ToArray(); if (p.Length < 2) return null; if (a.K is Kind.WPolygon or Kind.CPolygon or Kind.Fence) return (a.K, p);
        var d = Turn(p[1] - p[0]); if (d.X == 0 || d.Y == 0) return null; return (a.K != Kind.Auto ? a.K : d.X < 0 ? Kind.Crossing : Kind.Window, ScreenRect(p[0], p[1]));
    }
    public void FinishArea(bool remove = false)
    {
        if (area is not { } a) return; area = null; over.InvalidateVisual(); if (Shape(a, null) is not { } s) { Picked?.Invoke(0, 0); return; } var (e, q) = In(s.K, s.P); Take(e, q, remove, e.Count + q.Count);
    }
    (List<Entity>, List<SurveyPoint>) In(Kind k, Pt[] a)
    {
        var b = Box.Of(a); var bad = Hidden(true); Func<Entity, bool> f = k switch { Kind.Fence => x => Area.Fence(x, a), Kind.Window or Kind.WPolygon => x => Area.Inside(x, a), _ => x => Area.Touches(x, a) };
        bool rect = k != Kind.Fence && twist == 0 && a.Length == 4 && k is not (Kind.WPolygon or Kind.CPolygon); // in an upright window, what has its extents inside needs no closer look
        var e = Within(b).Where(x => !bad.Contains(x.E.Layer) && PickEnts(x.E) && (rect && x.E is not Compound && b.Has(x.B) || f(x.E))).Select(x => x.E).ToList();
        return (e, k == Kind.Fence || !PickPts || !ShowPoints ? new() : doc.P.Points.Where(q => b.Has(q.P()) && Geo.Inside(q.P(), a) && !bad.Contains(q.Layer()) && doc.Shown(q)).ToList());
    }
    void Take(IReadOnlyCollection<Entity> e, IReadOnlyCollection<SurveyPoint> p, bool remove, int found) => Picked?.Invoke(found, doc.Pick(e, p, remove || Removing));

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Entity, object> bounds = new();
    /// <summary>Extents, kept because every mouse move asks for them.</summary>
    static Box Bound(Entity e) => (Box)bounds.GetValue(e, x => x.Bounds());
    Box[] boxes = Array.Empty<Box>(); List<Entity>? boxesOf;
    /// <summary>Objects whose extents meet the box. The extents lie in one array, because looking each of them up is what takes the time in a large drawing.</summary>
    IEnumerable<(Entity E, Box B)> Within(Box q)
    {
        var l = doc.P.Entities; if (!ReferenceEquals(boxesOf, l) || boxes.Length != l.Count) { boxes = new Box[l.Count]; for (int i = 0; i < boxes.Length; i++) boxes[i] = Bound(l[i]); boxesOf = l; }
        for (int i = 0; i < boxes.Length; i++) if (boxes[i].Hits(q)) yield return (l[i], boxes[i]);
    }
    /// <summary>Everything under the pick box: nearest first, points before the lines they lie on, filled areas last.</summary>
    List<object> Candidates(APoint m)
    {
        var p = W(m); var t = (PickBox + 2) / Scale; var q = new Box(p.X, p.Y, p.X, p.Y).Grow(t); var bad = Hidden(true);
        var r = Within(q).Select(x => x.E).Where(e => !bad.Contains(e.Layer) && PickEnts(e)).Select(e => (O: (object)e, D: e.DistTo(p), Last: e is HatchEnt or ImageEnt)).Where(x => x.D <= t).ToList();
        if (PickPts && ShowPoints) r.AddRange(doc.P.Points.Where(x => q.Has(x.P()) && !bad.Contains(x.Layer()) && doc.Shown(x)).Select(x => (O: (object)x, D: x.P().Dist(p) - 3 / Scale, Last: false)));
        return r.OrderBy(x => x.Last).ThenBy(x => x.D).Select(x => x.O).ToList();
    }
    object? Under(APoint m) { if (Math.Abs(m.X - cycleAt.X) + Math.Abs(m.Y - cycleAt.Y) > 3) cycle = 0; var c = Candidates(m); return c.Count == 0 ? null : c[cycle % c.Count]; }
    void Hover(APoint m)
    {
        hoverDue = false; under = 0; if (PickOne) { var h = HitAll(W(m)); hover = h.Count == 0 ? null : h[0]; under = h.Count; return; } if (Picking || area != null || grip != null || pan != null) { hover = null; return; }
        if (Math.Abs(m.X - cycleAt.X) + Math.Abs(m.Y - cycleAt.Y) > 3) cycle = 0; var c = Candidates(m); under = c.Count; hover = c.Count == 0 ? null : c[cycle % c.Count];
    }
    /// <summary>Shift+Space: the next object under the pick box when several overlap.</summary>
    public bool CycleHover() { if (Picking || area != null || !inside) return false; var c = Candidates(mouse); if (c.Count < 2) return false; if (Math.Abs(mouse.X - cycleAt.X) + Math.Abs(mouse.Y - cycleAt.Y) > 3) cycle = 0; cycleAt = mouse; cycle++; Hover(mouse); over.InvalidateVisual(); return true; }

    public Entity? Hit(Pt p) { var t = (PickBox + 2) / Scale; var q = new Box(p.X, p.Y, p.X, p.Y).Grow(t); return Within(q).Select(x => x.E).Where(e => doc.Usable(e) && PickEnts(e)).Select(e => (e, d: e.DistTo(p))).Where(x => x.d <= t).OrderBy(x => x.e is HatchEnt or ImageEnt).ThenBy(x => x.d).FirstOrDefault().e; }
    HashSet<string> Hidden(bool locked) => doc.P.Layers.Where(l => !l.Visible || locked && l.Locked || Frozen?.Contains(l.Name) == true).Select(l => l.Name).ToHashSet();

    IEnumerable<(Entity? e, int road, int i, Pt p)> Grips()
    {
        if (doc.Sel.Count <= 100 && !PickLocked) foreach (var e in doc.Sel) { var g = e.Grips(); for (int i = 0; i < g.Count; i++) yield return (e, -1, i, g[i].P()); }
        if (!PickLocked && doc.Road is { } r) for (int i = 0; i < r.Pis.Length; i++) yield return (null, doc.Active, i, r.Pis[i].P());
    }
    (Entity?, int, int)? OverGrip(APoint m) { foreach (var g in Grips()) { var s = S(g.p); if (Math.Abs(s.X - m.X) < GripSize + 3 && Math.Abs(s.Y - m.Y) < GripSize + 3) return (g.e, g.road, g.i); } return null; }

    void Track(APoint p) { Follow(p); held = false; if (Picking && Hold?.Invoke(Cursor) is { } h) { Cursor = h; held = true; } }
    void Follow(APoint p)
    {
        mouse = p; var w = W(p); snap = null; Cursor = Vtx.Of(w); if (!Picking && grip == null || PickOne) return;
        if ((Snap || SnapOnly != null) && FindSnap(w) is { } s) { snap = (s.kind, S(s.v.P())); Cursor = s.v; return; }
        if (Ortho && OrthoBase is { } b) { var u = Pt.Polar(Ucs.A); var n = new Pt(-u.Y, u.X); var d = w - b; double x = d.Dot(u), y = d.Dot(n); Cursor = Vtx.Of(Math.Abs(x) > Math.Abs(y) ? b + u * x : b + n * y); }
    }
    (string kind, Vtx v)? FindSnap(Pt w)
    {
        double t = Reach / Scale, best = t; (string, Vtx)? r = null; var q = new Box(w.X, w.Y, w.X, w.Y).Grow(t);
        void Try(string k, Vtx v) { if (SnapOnly != null ? k != SnapOnly : !SnapModes.Contains(k)) return; var d = v.P().Dist(w); if (d < best) { best = d; r = (k, v); } }
        if (ShowPoints) { var off = Hidden(false); foreach (var p in doc.P.Points) if (Math.Abs(p.E - w.X) < t && Math.Abs(p.N - w.Y) < t && !off.Contains(p.Layer()) && doc.Shown(p)) Try("node", new(p.E, p.N, p.Level())); }
        var near = Within(q).Select(x => x.E).Where(e => !ReferenceEquals(e, grip?.e) && (doc.P.Layers.FirstOrDefault(l => l.Name == e.Layer)?.Visible ?? true)).ToList();
        if (near.Any(e => e is Compound)) { foreach (var i in near) if (i is InsertEnt { P: var at }) Try("node", at); else if (i is DimEnt dm) { Try("node", dm.A); Try("node", dm.B); } near = near.Flat().Where(e => e is not HatchEnt && e.Bounds().Hits(q)).ToList(); }
        foreach (var e in near) switch (e)
            {
                case LineEnt l: Try("end", l.A); Try("end", l.B); Try("mid", Vtx.Of((l.A.P() + l.B.P()) * .5, (l.A.Z + l.B.Z) / 2)); break;
                case PolyEnt p: foreach (var v in p.V) Try("end", v); for (int i = 0; i < p.V.Length - (p.Closed ? 0 : 1); i++) { var a = p.V[i]; var b = p.V[(i + 1) % p.V.Length]; Try("mid", Vtx.Of((a.P() + b.P()) * .5, (a.Z + b.Z) / 2)); } break;
                case CircleEnt c: Try("center", c.C); for (int i = 0; i < 4; i++) Try("quad", Vtx.Of(c.C.P() + Pt.Polar(i * Math.PI / 2, c.R))); break;
                case ArcEnt a: Try("end", Vtx.Of(a.P0())); Try("end", Vtx.Of(a.P1())); Try("mid", Vtx.Of(a.Mid())); Try("center", a.C); break;
                case SplineEnt x: foreach (var v in x.V) Try("node", v); if (!x.Closed) { Try("end", x.V[0]); Try("end", x.V[^1]); } break;
                case TextEnt x: Try("node", x.P); break;
                case PointEnt x: Try("node", x.P); break;
            }
        foreach (var rd in doc.P.Roads) foreach (var e in doc.Of(rd).Al.Elems) { Try("end", Vtx.Of(e.At(0))); Try("end", Vtx.Of(e.At(e.L))); }
        var seg = new List<(Curves.Piece P, int Id)>(); for (int k = 0; k < near.Count && seg.Count < 200; k++) foreach (var p in Curves.Of(near[k])) if (Curves.Nearest(p, w).P().Dist(w) < t) seg.Add((p, k));
        if (SnapOnly == null ? SnapModes.Contains("int") : SnapOnly == "int") for (int i = 0; i < seg.Count; i++) for (int j = i + 1; j < seg.Count; j++) if (seg[i].Id != seg[j].Id) foreach (var x in Curves.Cross(seg[i].P, seg[j].P)) Try("int", x);
        if (r == null && OrthoBase is { } o) foreach (var (p, _) in seg) { foreach (var x in Curves.Perp(p, o)) Try("perp", x); foreach (var x in Curves.Tangent(p, o)) Try("tan", x); }
        if (r == null) foreach (var (p, _) in seg) Try("near", Curves.Nearest(p, w)); // only when nothing more exact is close
        return r;
    }

    // ---- drawing ----
    static readonly Dictionary<string, IBrush> brushes = new();
    public static IBrush Br(string hex) { if (!brushes.TryGetValue(hex, out var b)) brushes[hex] = b = Color.TryParse(hex, out var c) ? new SolidColorBrush(c).ToImmutable() : Brushes.White; return b; }
    static readonly IPen GridPen = new Pen(Br("#222932")).ToImmutable(), TinPen = new Pen(Br("#3C4A5C"), .8).ToImmutable(), MinPen = new Pen(Br("#7A5C3A"), .9).ToImmutable(), MajPen = new Pen(Br("#D49A55"), 1.5).ToImmutable(), RoadPen = new Pen(Br("#FF5A5A"), 2).ToImmutable(), EdgePen = new Pen(Br("#D7DEE8"), 1.2).ToImmutable(), SlopePen = new Pen(Br("#3FB6A8"), 1).ToImmutable(), PiPen = new Pen(Br("#8A5560"), 1, new DashStyle(new double[] { 6, 4 }, 0)).ToImmutable(), SelPen = new Pen(Br("#66B2FF"), 3).ToImmutable(), PrevPen = new Pen(Br("#FFFFFF"), 1, new DashStyle(new double[] { 5, 4 }, 0)).ToImmutable();

    readonly Dictionary<object, IPen> inkPens = new(ReferenceEqualityComparer.Instance);
    Color Ink(Color c)
    {
        if (!Paper) return c; if (Mono) return Colors.Black; double hi = Math.Max(c.R, Math.Max(c.G, c.B)), lo = Math.Min(c.R, Math.Min(c.G, c.B)), lum = (.3 * c.R + .59 * c.G + .11 * c.B) / 255;
        if (hi - lo < 40) return hi > 150 ? Colors.Black : c; var k = lum > .45 ? .45 / lum : 1; return Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
    }
    IBrush Bi(string hex) => Paper ? new SolidColorBrush(Ink(Color.TryParse(hex, out var c) ? c : Colors.White)) : Br(hex);
    IPen Pn(IPen p) { if (!Paper) return p; if (!inkPens.TryGetValue(p, out var q)) inkPens[p] = q = new Pen(new SolidColorBrush(p.Brush is ISolidColorBrush b ? Ink(b.Color) : Colors.Black), p.Thickness * .8, p.DashStyle); return q; }
    Box View() => Box.Of(new[] { W(new(0, 0)), W(new(Bounds.Width, 0)), W(new(Bounds.Width, Bounds.Height)), W(new(0, Bounds.Height)) });
    void AddPath(StreamGeometryContext g, IReadOnlyList<Pt> p)
    {
        if (p.Count < 2) return; var last = S(p[0]); g.BeginFigure(last, false);
        for (int i = 1; i < p.Count; i++) { var q = S(p[i]); if (i < p.Count - 1 && Math.Abs(q.X - last.X) + Math.Abs(q.Y - last.Y) < 0.8) continue; g.LineTo(q); last = q; }
        g.EndFigure(false);
    }
    void Paths(DrawingContext c, IPen pen, IEnumerable<IReadOnlyList<Pt>> ps) { foreach (var some in ps.Chunk(256)) { var g = new StreamGeometry(); using (var x = g.Open()) foreach (var p in some) AddPath(x, p); c.DrawGeometry(null, Pn(pen), g); } }

    public override void Render(DrawingContext c) { if (still == null) Draw(c); else still.Render(c, true); }
    void Draw(DrawingContext c)
    {
        c.FillRectangle(Paper ? Brushes.White : Ui.Bg, new(Bounds.Size)); var v = View();
        if (ShowGrid && !Paper)
        {
            var step = Math.Pow(10, Math.Ceiling(Math.Log10(25 / Scale))); if (step * Scale > 125) step /= 5; else if (step * Scale > 60) step /= 2;
            for (var x = Math.Ceiling(v.X0 / step); x * step <= v.X1; x++) c.DrawLine(GridPen, S(new(x * step, v.Y0)), S(new(x * step, v.Y1)));
            for (var y = Math.Ceiling(v.Y0 / step); y * step <= v.Y1; y++) c.DrawLine(GridPen, S(new(v.X0, y * step)), S(new(v.X1, y * step)));
        }
        if (doc.P.Pictures.Count > 0 || doc.P.Entities.Any(e => e is ImageEnt)) { var hid = Hidden(false); foreach (var i in doc.P.Entities.Where(e => e is ImageEnt or InsertEnt or GroupEnt && !hid.Contains(e.Layer) && Bound(e).Hits(v)).Flat().OfType<ImageEnt>()) if (!hid.Contains(i.Layer)) Images.Draw(c, doc.P, i, S, Paper ? 3 : 2, Paper ? null : new Pen(Bi(i.Color ?? LayerColor(i.Layer)), .8)); }
        if (Shade != null && doc.Surf is { } sh)
        {
            if (!ReferenceEquals(shadeOf, sh)) { shadeOf = sh; bands = Shade.Of(sh); } foreach (var gr in bands.GroupBy(b => b.Band)) { var g = new StreamGeometry(); using (var x = g.Open()) { x.SetFillRule(FillRule.NonZero); foreach (var (p, _) in gr) if (v.Hits(Box.Of(p))) { x.BeginFigure(S(p[0]), true); for (int i = 1; i < p.Length; i++) x.LineTo(S(p[i])); x.EndFigure(true); } } var br0 = Bi(Shade.Colors[gr.Key]); c.DrawGeometry(br0, new Pen(br0, .7), g); }
        }
        if (ShowTin && doc.Surf is { } sf)
        {
            var g = new StreamGeometry(); using (var x = g.Open()) for (int i = 0; i < sf.T.Length; i += 3)
                { Pt a = sf.V[sf.T[i]].P(), b = sf.V[sf.T[i + 1]].P(), d = sf.V[sf.T[i + 2]].P(); if (!v.Hits(Box.Of(new[] { a, b, d }))) continue; x.BeginFigure(S(a), false); x.LineTo(S(b)); x.LineTo(S(d)); x.EndFigure(true); }
            c.DrawGeometry(null, Pn(TinPen), g);
        }
        if (ShowContours && doc.Contours.Count > 0)
        {
            if (!ReferenceEquals(contOf, doc.Contours) || contMajor != doc.P.Major) { contOf = doc.Contours; contMajor = doc.P.Major; minor = new(contOf.Where(k => !Export.IsMajor(k.Z, contMajor)).Select(k => k.Path)); major = new(contOf.Where(k => Export.IsMajor(k.Z, contMajor)).Select(k => k.Path)); }
            minor!.Draw(this, c, MinPen, v); major!.Draw(this, c, MajPen, v); var mj = doc.Contours.Where(k => Export.IsMajor(k.Z, doc.P.Major)).ToList();
            var cs = doc.P.ContourMm > 0 ? LabelKinds.Of(doc.P, LabelKinds.Contour) : null; if (cs != null && Readable(cs)) foreach (var k in mj)
            {
                int m = k.Path.Count / 2; if (m < 1 || !v.Has(k.Path[m])) continue; double len = 0; for (int i = 1; i < k.Path.Count; i++) len += k.Path[i].Dist(k.Path[i - 1]); if (len < 11 * cs.Lines.Max(l => l.Height) * K) continue;
                DrawLabel(c, cs, k.Path[m], Labels.Upright((k.Path[m] - k.Path[m - 1]).Angle() + twist) - twist, LabelKinds.OfSpot(k.Path[m], k.Z), "#E8B878");
            }
            double tall = cs != null ? 0 : doc.P.ContourMm * K * Scale * 1.38; var cf = LookOf(TextLooks.Contours).Font; if (tall >= 4) foreach (var k in mj)
            {
                double len = 0; int m = k.Path.Count / 2; for (int i = 1; i < k.Path.Count; i++) len += k.Path[i].Dist(k.Path[i - 1]); if (len * Scale < 15 * tall) continue; var s = S(k.Path[m]);
                if (s.X < 0 || s.Y < 0 || s.X > Bounds.Width || s.Y > Bounds.Height) continue; var a = S(k.Path[m - 1]); var t = new Fonts.Placed(Ui.N(k.Z, 2), tall, cf, Bi("#E8B878")); var ang = Math.Atan2(s.Y - a.Y, s.X - a.X); if (ang > Math.PI / 2) ang -= Math.PI; else if (ang < -Math.PI / 2) ang += Math.PI;
                using (c.PushTransform(Matrix.CreateRotation(ang) * Matrix.CreateTranslation(s.X, s.Y))) { c.FillRectangle(Paper ? Brushes.White : Ui.Bg, new(-t.Width / 2 - 2, -t.Height / 2, t.Width + 4, t.Height)); t.Draw(c, new(-t.Width / 2, -t.Height / 2)); }
            }
        }
        foreach (var g in doc.P.Gradings) if (doc.Graded(g).R is { } gr) { Paths(c, CutPen, gr.Rays.Where(r => r.Cut).Select(r => (IReadOnlyList<Pt>)new[] { r.A.P(), r.B.P() })); Paths(c, FillPen, gr.Rays.Where(r => !r.Cut).Select(r => (IReadOnlyList<Pt>)new[] { r.A.P(), r.B.P() })); Paths(c, EndPen, gr.Ends.Select(e => (IReadOnlyList<Pt>)(e.Closed ? e.Line.Append(e.Line[0]) : e.Line).Select(p => p.P()).ToList())); }
        if (ShowRoads) foreach (var r in doc.P.Roads) DrawRoad(c, r, v);
        if (ShowRoads) foreach (var j in doc.P.Junctions) if (doc.Joined(j).R is { } jr)
        {
            if (!v.Hits(Box.Of(jr.Pave.V.Select(p => p.P())).Grow(60))) continue; Paths(c, CutPen, jr.Rays.Where(r => r.Cut).Select(r => (IReadOnlyList<Pt>)new[] { r.A.P(), r.B.P() })); Paths(c, FillPen, jr.Rays.Where(r => !r.Cut).Select(r => (IReadOnlyList<Pt>)new[] { r.A.P(), r.B.P() })); Paths(c, JoinPen, jr.Lines.Select(l => (IReadOnlyList<Pt>)l.Select(p => p.P()).ToList()));
        }
        if (ShowPipes) foreach (var n in doc.P.Networks) if (Box.Of(n.S.Select(s => s.P()).Concat(n.S.SelectMany(s => s.Basin?.Ring ?? Array.Empty<Pt>()))).Grow(20 + 200 / Scale).Hits(v)) DrawPipes(c, n);
        if (ShowFrames && !Paper) foreach (var l in doc.P.Layouts) if (l.Set != null && l.Views.FirstOrDefault() is { } w)
        {
            var q = new Pt[] { new(w.X, w.Y), new(w.X + w.W, w.Y), new(w.X + w.W, w.Y + w.H), new(w.X, w.Y + w.H) }.Select(w.ToWorld).ToArray(); if (!Box.Of(q).Hits(v)) continue; Paths(c, FramePen, new[] { (IReadOnlyList<Pt>)q.Append(q[0]).ToList() }); Fonts.Draw(c, new TextEnt(Vtx.Of(q[3]), 1, 0, l.Name), S(q[3]) + new APoint(6, 16), 12, FramePen.Brush!);
        }
        if (ShowPoints) DrawPoints(c, v);
        var gone = Hidden(false); int run = 0; bool filled = false; foreach (var l in doc.P.Entities.Where(e => e is not Compound || !gone.Contains(e.Layer) && Bound(e).Hits(v)).Select(ForPaper).Flat().GroupBy(e => (e.Layer, e.Color, Run: !Painted ? 0 : e is HatchEnt == filled ? run : (filled = !filled) ? ++run : ++run)))
        {
            var ly = doc.P.Layers.FirstOrDefault(q => q.Name == l.Key.Layer); if (gone.Contains(l.Key.Layer)) continue; var br = Bi(l.Key.Color ?? ly?.Color ?? "#FFFFFF"); var es = l.Where(e => (At == null ? Bound(e) : e.Bounds()).Hits(v)).ToList();
            foreach (var ht in es.OfType<HatchEnt>()) DrawHatch(c, ht, br);
            foreach (var pe in es.OfType<PointEnt>()) { var s = S(pe.P.P()); var pp = new Pen(br, 1.4); c.DrawLine(pp, new(s.X - 4, s.Y - 4), new(s.X + 4, s.Y + 4)); c.DrawLine(pp, new(s.X - 4, s.Y + 4), new(s.X + 4, s.Y - 4)); c.DrawEllipse(null, pp, s, 3, 3); }
            Paths(c, new Pen(br, 1.2), es.Where(e => e is not (TextEnt or HatchEnt or PointEnt or ImageEnt) && e is not PolyEnt { Role: not PolyRole.None }).Select(e => e.Path(0.3 / Scale)));
            Paths(c, new Pen(br, 2.2), es.Where(e => e is PolyEnt { Role: PolyRole.Breakline }).Select(e => e.Path(0))); Paths(c, new Pen(br, 2.2, new DashStyle(new double[] { 5, 2, 1, 2 }, 0)), es.Where(e => e is PolyEnt { Role: PolyRole.Boundary or PolyRole.Hole }).Select(e => e.Path(0)));
            foreach (var t in es.OfType<TextEnt>()) DrawText(c, t, br);
        }
    }
    string LayerColor(string n) => doc.P.Layers.FirstOrDefault(l => l.Name == n)?.Color ?? "#FFFFFF";
    /// <summary>Label width measured with the real font.</summary>
    public static double TextWidth(string s) => Ui.Own(s, 100, Brushes.White).Width / 100 * 1.38;
    /// <summary>Scale 1 : n that sizes in mm on paper are for; null = that of the drawing. A window of a sheet has its own.</summary>
    public double? At; double K => (At ?? doc.P.Scale) / 1000;
    Entity ForPaper(Entity e) => At is { } n && e.Paper != null ? Annotation.Fit(e, n) : e;
    void DrawPoints(DrawingContext c, Box v)
    {
        var off = Hidden(false); var seen = doc.P.Points.Where(p => v.Has(p.P()) && !off.Contains(p.Layer()) && doc.Shown(p)).ToList(); if (seen.Count == 0) return; double k = K, mm = k * Scale, turn = k * 1000 / doc.P.Scale;
        foreach (var gl in seen.Select(p => (P: p, G: doc.GroupOf(p))).GroupBy(x => (N: x.G?.Name, x.P.On)))
        {
            var g = gl.First().G; var st = PointLook.Point(doc.P, g); var ls = PointLook.Label(doc.P, g); var by = g?.Color ?? (gl.Key.On == null ? null : LayerColor(gl.Key.On)); var ink = Bi(st.Color ?? by ?? "#4FBF75"); double size = st.By switch { SizeBy.Paper => st.Size * mm, SizeBy.Model => st.Size * Scale, _ => st.Size }; if (!Paper) size = Math.Max(size, 3);
            // a block too small to be made out, or too many of them, is drawn as a plain sign
            bool block = st.Block != null && doc.P.Block(st.Block) != null && size >= 5 && (Paper || seen.Count < 3000); var sign = st.Block != null && !block ? st with { Block = null, Marker = "Plus" } : st; var shape = PointLook.Shape(sign); StreamGeometry open = new(), full = new();
            using (var x = open.Open()) using (var y = full.Open()) foreach (var (p, _) in gl) { var s = S(p.P()); foreach (var (w, shut, fill) in shape) { var to = fill ? y : x; APoint T(Pt q) => new(s.X + q.X * size / 2, s.Y - q.Y * size / 2); to.BeginFigure(T(w[0]), fill); for (int i = 1; i < w.Length; i++) to.LineTo(T(w[i])); to.EndFigure(shut); } }
            var pen = new Pen(ink); c.DrawGeometry(null, pen, open); c.DrawGeometry(ink, null, full);
            if (block) foreach (var (p, _) in gl) if (PointLook.Symbol(doc.P, st, p.P(), size / Scale) is { } b) { var e = new Entity[] { b }.Flat().ToList(); Paths(c, new Pen(ink), e.Where(x => x is not (TextEnt or HatchEnt or ImageEnt or PointEnt)).Select(x => x.Path(.3 / Scale))); foreach (var h in e.OfType<HatchEnt>()) DrawHatch(c, h, ink); foreach (var t in e.OfType<TextEnt>()) DrawText(c, t, ink); }
            if (ls.Lines.Length == 0 || !Paper && (seen.Count * ls.Lines.Length > 8000 || ls.Lines.Max(l => l.Height) * mm < 2.2)) continue; var own = ls.Color ?? by ?? "#7FA98C";
            foreach (var (p, _) in gl)
            {
                var q = p.Label is { } m && turn != 1 ? p with { Label = new(m.Dx * turn, m.Dy * turn, m.Angle) } : p; if (PointLook.Label(ls, q, k, PointLook.Size(st, k)) is not { } lb) continue; var at = PointLook.Box(q, lb);
                if (ls.Mask || ls.Frame) { var f = Export.Framed(at, lb.Base); var r = new StreamGeometry(); using (var x = r.Open()) { x.BeginFigure(S(f[0]), true); for (int i = 1; i < 4; i++) x.LineTo(S(f[i])); x.EndFigure(true); } c.DrawGeometry(ls.Mask ? Paper ? Brushes.White : Ui.Bg : null, ls.Frame ? new Pen(Bi(own), .8) : null, r); }
                foreach (var (t, cl) in PointLook.Texts(lb, at, ls.Font)) DrawText(c, t, Bi(cl ?? own)); foreach (var (a, b, cl) in PointLook.Rules(lb, at)) c.DrawLine(new Pen(Bi(cl ?? own), Math.Max(.8, .06 * lb.Base * Scale)), S(a), S(b)); if (ls.Leader && p.Label != null && Labels.Leader(q.P(), at, lb.Base) is { } to) c.DrawLine(new Pen(Bi(own), .7), S(q.P()), S(to));
            }
        }
    }
    /// <summary>Solid fills cover what was drawn before them, as paint does. Only in the edition for children.</summary>
    public static bool Painted;
    void DrawHatch(DrawingContext c, HatchEnt h, IBrush br)
    {
        bool fill = h.Gap <= 0 || h.Gap * Scale < 2.5; var g = new StreamGeometry(); // lines closer than the eye can separate are drawn as a tint
        using (var x = g.Open()) if (fill) { x.SetFillRule(FillRule.EvenOdd); foreach (var l in h.Loops) { x.BeginFigure(S(l[0]), true); foreach (var p in l.Skip(1)) x.LineTo(S(p)); x.EndFigure(true); } } else foreach (var (a, b) in h.Lines()) { x.BeginFigure(S(a), false); x.LineTo(S(b)); x.EndFigure(false); }
        if (fill) using (c.PushOpacity(h.Full || Painted && h.Gap <= 0 ? 1 : h.Gap <= 0 ? .45 : .25)) c.DrawGeometry(br, null, g); else c.DrawGeometry(null, new Pen(br, .8), g);
    }
    void DrawText(DrawingContext c, TextEnt t, IBrush b)
    {
        Fonts.Draw(c, twist == 0 ? t : t with { Angle = t.Angle + twist }, S(t.P.P()), Scale, b);
    }
    static readonly IPen GlowPen = new Pen(Br("#3D8BFF"), 3.2, new DashStyle(new double[] { 3, 1.6 }, 0)).ToImmutable();
    static readonly IPen CutPen = new Pen(Br("#FF8A6B"), .9).ToImmutable(), FillPen = new Pen(Br("#7FD88F"), .9).ToImmutable(), EndPen = new Pen(Br("#FFD84D"), 1.4, new DashStyle(new double[] { 6, 3 }, 0)).ToImmutable();
    static readonly IPen FramePen = new Pen(Br("#FF9F43"), 1.2).ToImmutable(); public bool ShowFrames = true;
    static readonly IPen JoinPen = new Pen(Br("#5CE1E6"), 1.4).ToImmutable(); public bool ShowPipes = true;
    static readonly Dictionary<string, IPen> NetPens = Drainage.Layers.ToDictionary(l => l.Name, l => (IPen)new Pen(Br(l.Color), l.Name == Drainage.PipeLayer ? 1.6 : 1).ToImmutable());
    void DrawPipes(DrawingContext c, PipeNetwork n)
    {
        double h = Math.Max(.2, Math.Min(2.5, 11 / Scale)); var nl = LookOf(TextLooks.Networks); if (nl.Mm is { } nm) h = nm * K; bool text = h * Scale > (nl.Mm == null ? 6 : 3); PointLabelStyle? Own(string id) => LabelKinds.Of(doc.P, id) is { } s ? Readable(s) ? s : s with { Lines = Array.Empty<LabelLine>() } : null; if (!text && LabelKinds.All.Any(x => x.Look == TextLooks.Networks && LabelKinds.Of(doc.P, x.Id) is { } s && Readable(s))) text = true;
        foreach (var e in TextLooks.Wear(nl.Font, () => Drainage.Draw(n, h, text, Own, K, twist))) { var pen = NetPens[e.Layer]; if (e is TextEnt t) DrawText(c, t, Bi(e.Color ?? Drainage.Layers.First(l => l.Name == e.Layer).Color)); else if (e.Layer != Drainage.AxisLayer || Scale < 4) Paths(c, pen, new[] { e.Path(.05) }); }
        foreach (var s in n.S) if (s.Kind != StructKind.Junction && s.D * Scale < 7) c.DrawEllipse(null, Pn(NetPens[Drainage.StructLayer]), S(s.P()), 3.5, 3.5);
    }
    sealed record CorLines(Strokes Edges, Strokes Slopes, Strokes? Samples); readonly System.Runtime.CompilerServices.ConditionalWeakTable<Corridor, CorLines> corLines = new(); List<Contour>? contOf; double contMajor; Strokes? minor, major;
    /// <summary>Many lines in pieces with their bounds, so that only what can be seen is drawn, and no finer than it can be seen.</summary>
    sealed class Strokes
    {
        const int Size = 64; readonly List<(Box B, Pt[] P)> pieces = new(); readonly List<(Box B, (Pt A, Pt B)[] L)> ticks = new();
        public Strokes(IEnumerable<IReadOnlyList<Pt>> lines)
        {
            var t = new List<(Pt, Pt)>(); void Flush() { if (t.Count == 0) return; ticks.Add((Box.Of(t.SelectMany(q => new[] { q.Item1, q.Item2 })), t.ToArray())); t.Clear(); }
            foreach (var l in lines) if (l.Count == 2) { t.Add((l[0], l[1])); if (t.Count == Size) Flush(); } else for (int i = 0; i < l.Count - 1; i += Size) { var p = new Pt[Math.Min(Size + 1, l.Count - i)]; for (int k = 0; k < p.Length; k++) p[k] = l[i + k]; pieces.Add((Box.Of(p), p)); }
            Flush();
        }
        public void Draw(PlanView w, DrawingContext c, IPen pen, Box v)
        {
            var g = new StreamGeometry(); double k = w.Scale; using (var x = g.Open())
            {
                Pt? end = null; foreach (var (b, p) in pieces)
                {
                    if (!b.Hits(v)) { if (end != null) x.EndFigure(false); end = null; continue; } if (end != p[0]) { if (end != null) x.EndFigure(false); x.BeginFigure(w.S(p[0]), false); } end = p[^1]; if (Math.Max(b.X1 - b.X0, b.Y1 - b.Y0) * k < 1.5) { x.LineTo(w.S(p[^1])); continue; }
                    var last = w.S(p[0]); for (int i = 1; i < p.Length; i++) { var q = w.S(p[i]); if (i < p.Length - 1 && Math.Abs(q.X - last.X) + Math.Abs(q.Y - last.Y) < .8) continue; x.LineTo(q); last = q; }
                }
                if (end != null) x.EndFigure(false);
                // cross lines closer than two pixels would only fill the area
                foreach (var (b, l) in ticks) if (b.Hits(v)) { double far = l.Length < 2 ? 1e9 : (l[0].A.Dist(l[^1].A) + l[0].B.Dist(l[^1].B)) / 2 / l.Length * k; int step = Math.Clamp((int)Math.Ceiling(2 / Math.Max(far, .02)), 1, Size); if (step > 1) step += 1 - step % 2; for (int i = 0; i < l.Length; i += step) { x.BeginFigure(w.S(l[i].A), false); x.LineTo(w.S(l[i].B)); x.EndFigure(false); } }
            }
            c.DrawGeometry(null, w.Pn(pen), g);
        }
    }
    public bool ShowRoads = true; /// <summary>Layers hidden in this view only.</summary>
    public HashSet<string>? Frozen;
    static readonly IPen SamplePen = new Pen(Br("#C58BFF"), 1).ToImmutable(); static readonly IPen OffPen = new Pen(Br("#FFB454"), 1.1).ToImmutable(); public bool GeoLabels, PiLabels; readonly System.Runtime.CompilerServices.ConditionalWeakTable<Road, List<IReadOnlyList<Pt>>> offs = new();
    TextLook LookOf(string kind) => TextLooks.Of(doc.P, kind);
    /// <summary>False when the texts of a style are too small to read at this zoom.</summary>
    bool Readable(PointLabelStyle s) => s.Lines.Length > 0 && s.Lines.Max(l => l.Height) * K * Scale * 1.38 >= 4;
    void DrawLabel(DrawingContext c, PointLabelStyle s, Pt at, double dir, Func<string, object?> get, string colour)
    {
        if (LabelKinds.Put(s, at, dir, K, get, twist) is not { } l) return; var own = s.Color ?? colour; if (s.Mask || s.Frame) { var f = Export.Framed(l.At, l.L.Base); var r = new StreamGeometry(); using (var x = r.Open()) { x.BeginFigure(S(f[0]), true); for (int i = 1; i < 4; i++) x.LineTo(S(f[i])); x.EndFigure(true); } c.DrawGeometry(s.Mask ? Paper ? Brushes.White : Ui.Bg : null, s.Frame ? new Pen(Bi(own), .8) : null, r); }
        foreach (var (t, cl) in PointLook.Texts(l.L, l.At, s.Font)) DrawText(c, t, Bi(cl ?? own)); foreach (var (a, b, cl) in PointLook.Rules(l.L, l.At)) c.DrawLine(new Pen(Bi(cl ?? own), Math.Max(.8, .06 * l.L.Base * Scale)), S(a), S(b));
    }
    void DrawRoad(DrawingContext c, Road r, Box v)
    {
        var k = doc.Of(r); bool act = ReferenceEquals(r, doc.Road);
        if (k.Cor is { } cor)
        {
            var (edges, slopes, samples) = corLines.GetValue(cor, q => new CorLines(new(Export.FeatureLines(q).Select(l => (IReadOnlyList<Pt>)l.Select(p => p.P()).ToList())), new(q.Sections.Where(x => x.Ok && x.Top.Length > 4).SelectMany(x => new IReadOnlyList<Pt>[] { new[] { x.TopWorld[0].P(), x.TopWorld[1].P() }, new[] { x.TopWorld[^1].P(), x.TopWorld[^2].P() } })), r.Samples is { } sl ? new(q.Sections.Where(x => x.Sample).Select(x => (IReadOnlyList<Pt>)new[] { k.Al.At(x.S, -sl.Left), k.Al.At(x.S, sl.Right) })) : null));
            slopes.Draw(this, c, SlopePen, v); edges.Draw(this, c, EdgePen, v); samples?.Draw(this, c, SamplePen, v);
        }
        Paths(c, RoadPen, new[] { k.Path }); if (act) Paths(c, PiPen, new[] { r.Pis.Select(p => p.P()).ToList() }); if (k.Al.Elems.Count == 0) return;
        if (r.Offsets.Length > 0) Paths(c, OffPen, offs.GetValue(r, x => x.Offsets.Select(o => (IReadOnlyList<Pt>)Route.OffsetPath(k.Al, o)).Where(p => p.Count > 1).ToList()));
        // stations and curves are sized in mm on paper, so they follow the drawing scale; texts too small to read are left out
        double mm = K * Scale, tall = TextLooks.Mm(doc.P, TextLooks.Stations) * mm * 1.38, small = TextLooks.Mm(doc.P, TextLooks.Curves) * mm * 1.38, dot = Paper ? .6 * mm : Math.Clamp(.6 * mm, 2, 5); bool read = small >= 4, readSta = tall * Export.CurveMm / Export.StationMm >= 4; string? curveF = LookOf(TextLooks.Curves).Font, staF = LookOf(TextLooks.Stations).Font; PointLabelStyle? sSta = LabelKinds.Of(doc.P, LabelKinds.Station), sCur = LabelKinds.Of(doc.P, LabelKinds.Curve), sPi = LabelKinds.Of(doc.P, LabelKinds.Pi), sSam = LabelKinds.Of(doc.P, LabelKinds.Sample), sRoad = LabelKinds.Of(doc.P, LabelKinds.Road);
        if (sSam != null && Readable(sSam) && k.Cor is { } sc && r.Samples is { } sw) foreach (var x in sc.Sections) if (x.Sample && k.Al.At(x.S, sw.Right + 2 * K) is var q && v.Has(q)) DrawLabel(c, sSam, q, k.Al.At(x.S).H - Math.PI / 2, f => f == "name" ? x.Label : LabelKinds.OfStation(r, k.Al, x.S)(f), "#C58BFF");
        if (act && GeoLabels)
        {
            var last = new APoint(-1e9, 0); foreach (var (gs, code) in Route.Points(k.Al))
            {
                var (p, h, _) = k.Al.At(gs); var s = S(p); if (!v.Has(p) || Math.Abs(s.X - last.X) + Math.Abs(s.Y - last.Y) < Math.Max(3.2 * small, 3 * dot)) continue; last = s; c.DrawEllipse(Br("#FFB454"), null, s, dot, dot); if (sCur != null) { if (!Readable(sCur)) continue; c.DrawLine(new Pen(Br("#FFB454"), .8), s, S(k.Al.At(gs, -Export.LeaderMm * K))); DrawLabel(c, sCur, k.Al.At(gs, -(Export.LeaderMm + 1) * K), h + Math.PI / 2, LabelKinds.OfStation(r, k.Al, gs, code), "#FFB454"); continue; } if (!read) continue;
                double nx = -Math.Sin(h + twist), ny = -Math.Cos(h + twist), far = Export.LeaderMm * mm; var t = new Fonts.Placed($"{code} {k.Al.Sta(gs)}", small, curveF, Bi("#FFB454")); var q = new APoint(s.X + nx * far, s.Y + ny * far); c.DrawLine(new Pen(Br("#FFB454"), .8), s, q); t.Draw(c, new(q.X + nx * mm - (nx < 0 ? t.Width : 0), q.Y + ny * mm - t.Height / 2));
            }
        }
        if (act && PiLabels && sPi != null) { if (Readable(sPi)) foreach (var b in k.Al.Bends) if (v.Has(b.At)) { var (q, d) = LabelKinds.AtBend(k.Al, b, K); DrawLabel(c, sPi, q, d, LabelKinds.OfBend(r, b), "#FF8A8A"); } }
        else if (act && PiLabels && read) foreach (var b in k.Al.Bends) { if (!v.Has(b.At) || (b.T1 + b.T2) * Scale < 15 * mm) continue; var s = S(b.At); var t = new Fonts.Placed(FormattableString.Invariant($"PI {b.Pi + 1}   R {b.R:0.##}") + (b.L1 + b.L2 > 0 ? FormattableString.Invariant($"   Ls {b.L1:0.##}{(b.L1 == b.L2 ? "" : FormattableString.Invariant($" / {b.L2:0.##}"))}") : "") + $"   Δ {Geo.Azimuth(Math.PI / 2 - Math.Abs(b.Defl))}", small, curveF, Bi("#FF8A8A")); var d = S(k.Al.At((b.S0 + b.S1) / 2).P); double dx = s.X - d.X, dy = s.Y - d.Y, dl = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), far = Math.Max(3 * mm, Paper ? 0 : 8); t.Draw(c, new(s.X + dx / dl * far - (dx < 0 ? t.Width : 0), s.Y + dy / dl * far - t.Height / 2)); } // outside the curve
        double st = Export.StationStep(At ?? doc.P.Scale), tick = Paper ? Export.TickMm * mm : Math.Max(Export.TickMm * mm, 4); while (st * Scale < 12) st = Export.Wider(st);
        foreach (var at in k.Al.Ticks(st, k.Al.Start - .001, k.Al.End + .001))
        {
            var (p, h, _) = k.Al.At(at); if (!v.Has(p)) continue; var s = S(p); double nx = Math.Sin(h + twist), ny = Math.Cos(h + twist); c.DrawLine(Pn(EdgePen), new(s.X - nx * tick, s.Y - ny * tick), new(s.X + nx * tick, s.Y + ny * tick)); if (sSta != null) { if (Readable(sSta)) DrawLabel(c, sSta, p + Pt.Polar(h - Math.PI / 2, tick / Scale + 1.5 * K), h - Math.PI / 2, LabelKinds.OfStation(r, k.Al, at, "", doc.Surf is { } g ? g.ElevationAt : null, k.Pr.ZAt), "#FFFFFF"); continue; } if (!readSta) continue;
            double far = tick + 1.5 * mm; var t = new Fonts.Placed(k.Al.Sta(at), tall, staF, Bi("#FFFFFF")); t.Draw(c, new(s.X + nx * far - (nx < 0 ? t.Width : 0), s.Y + ny * far - t.Height / 2));
        }
        if (sRoad != null) { if (Readable(sRoad)) DrawLabel(c, sRoad, k.Al.At(k.Al.Start).P, 0, LabelKinds.OfRoad(r, k.Al), "#FF8A8A"); return; }
        var nl = LookOf(TextLooks.RoadName); double nameH = nl.Mm is { } nm ? nm * mm * 1.38 : Paper ? 3.5 * mm * 1.38 : 13; if (nameH < 4) return; var s0 = S(k.Al.At(k.Al.Start).P); new Fonts.Placed(r.Name, nameH, nl.Font, Bi("#FF8A8A"), true).Draw(c, new(s0.X + nameH * .6, s0.Y - nameH * 1.85));
    }

    static readonly IPen LitPen = new Pen(Br("#A8D1FF"), 2.4, new DashStyle(new double[] { 3, 1.5 }, 0)).ToImmutable();
    /// <summary>Cross-hairs along east and north, so they turn with the view, around a square that shows what a click takes.</summary>
    public static void DrawCross(DrawingContext c, APoint m, double cos, double sin, double half, double box, IBrush line, IBrush square)
    {
        double near = box / Math.Max(Math.Abs(cos), Math.Abs(sin)); if (half > near) { var p = new Pen(line); foreach (var d in new Vector[] { new(cos, -sin), new(-cos, sin), new(sin, cos), new(-sin, -cos) }) c.DrawLine(p, m + d * near, m + d * Math.Max(half, near + 4)); }
        if (box > 0) c.DrawRectangle(null, new Pen(square), new Rect(m.X - box, m.Y - box, 2 * box, 2 * box));
    }
    /// <summary>What is selected. A layer of its own, so that a move of the mouse does not draw it again.</summary>
    sealed class Chosen : Control
    {
        readonly PlanView v; readonly Still still; public Chosen(PlanView p) { v = p; still = new(this, Draw); }
        public override void Render(DrawingContext c) => still.Render(c, v.doc.Sel.Count + v.doc.SelPts.Count > 20 || v.Glow != null);
        void Draw(DrawingContext c)
        {
            if (v.Glow is { } gl) v.Paths(c, GlowPen, gl);
            foreach (var q in v.doc.SelPts) { var s0 = v.S(q.P()); if (s0.X > -9 && s0.Y > -9 && s0.X < v.Bounds.Width + 9 && s0.Y < v.Bounds.Height + 9) c.DrawEllipse(null, SelPen, s0, 6, 6); }
            var sel = v.doc.Sel; var w = v.View(); if (sel.Count > 0) v.Paths(c, SelPen, sel.Where(e => Bound(e).Hits(w)).Flat().Select(e => e.Path(0.3 / v.Scale)));
            foreach (var g in v.Grips()) { var sp = v.S(g.p); c.DrawRectangle(g.e == null ? Br("#FF7A7A") : Br("#3D8BFF"), new Pen(Brushes.White, .8), new Rect(sp.X - v.GripSize, sp.Y - v.GripSize, 2 * v.GripSize, 2 * v.GripSize)); }
        }
    }
    /// <summary>
    /// Every move of the cursor makes the window draw all layers below it again. Once a layer has not changed for a moment it is
    /// kept as a picture, so a move costs one copy however much there is in the drawing. While it changes (pan, zoom) it is drawn directly.
    /// </summary>
    sealed class Still
    {
        readonly Control on; readonly Action<DrawingContext> draw; readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(80) }; bool keep;
        public Still(Control c, Action<DrawingContext> d) { on = c; draw = d; RenderOptions.SetTextRenderingMode(c, TextRenderingMode.Antialias); wait.Tick += (_, _) => { wait.Stop(); if (!on.IsEffectivelyVisible) return; keep = true; on.InvalidateVisual(); }; }
        /// <summary>The picture is made here and not in the timer, so that it always shows the present state.</summary>
        public void Render(DrawingContext c, bool worth)
        {
            wait.Stop(); bool now = keep; keep = false; if (!worth) { draw(c); return; }
            if (now)
            {
                double k = TopLevel.GetTopLevel(on)?.RenderScaling ?? 1; var px = new PixelSize((int)Math.Round(on.Bounds.Width * k), (int)Math.Round(on.Bounds.Height * k));
                if (px.Width > 0 && px.Height > 0) { using var b = new RenderTargetBitmap(px); using (var q = b.CreateDrawingContext()) using (q.PushTransform(Matrix.CreateScale(k, k))) draw(q); c.DrawImage(b, new Rect(b.Size), new Rect(0, 0, px.Width / k, px.Height / k)); return; } // one pixel of the picture on one of the screen, whatever Windows enlarges by
            }
            draw(c); wait.Start();
        }
    }
    sealed class Overlay : Control
    {
        /// <summary>Objects that a click would take.</summary>
        void Lit(DrawingContext c, IReadOnlyCollection<Entity> e, IReadOnlyCollection<SurveyPoint> p) { if (e.Count > 0) v.Paths(c, LitPen, e.Select(x => x.Path(0.3 / v.Scale))); foreach (var q in p) if (v.S(q.P()) is var s && s.X > -9 && s.Y > -9 && s.X < v.Bounds.Width + 9 && s.Y < v.Bounds.Height + 9) c.DrawEllipse(null, LitPen, s, 6, 6); }
        readonly PlanView v; public Overlay(PlanView p) => v = p;
        static readonly IBrush TipBg = Br("#E6232B36"), BoxBg = Br("#0F1318"), Hot = Br("#2F6FD0"), Set = Br("#FFE14D");
        /// <summary>Prompt and value boxes beside the cursor.</summary>
        void Dyn(DrawingContext c, DynTip t)
        {
            const double h = 22, gap = 5; var head = Ui.Ft(t.Prompt + (t.Options ? "   ↓" : ""), 12, Brushes.White); var bx = t.Boxes.Select(b => (b, l: Ui.Ft(b.Label, 11, Ui.Dim), x: Ui.Ft(b.Text, 12.5, b.Typed ? Set : Brushes.White))).ToList();
            double W((DynBox b, FormattedText l, FormattedText x) q) => (q.b.Label == "" ? 0 : q.l.Width + 4) + Math.Max(56, q.x.Width + 12); double row = bx.Sum(W) + Math.Max(0, bx.Count - 1) * gap, w = Math.Max(head.Width + 14, row), all = h + (bx.Count > 0 ? h + 4 : 0);
            double x = v.mouse.X + 20, y = v.mouse.Y + 20; if (x + w > v.Bounds.Width - 4) x = Math.Max(4, v.mouse.X - w - 16); if (y + all > v.Bounds.Height - 4) y = v.mouse.Y - all - 16;
            c.DrawRectangle(TipBg, new Pen(Ui.Line), new Rect(x, y, head.Width + 14, h)); c.DrawText(head, new(x + 7, y + (h - head.Height) / 2)); y += h + 4;
            foreach (var q in bx)
            {
                if (q.b.Label != "") { c.DrawText(q.l, new(x, y + (h - q.l.Height) / 2)); x += q.l.Width + 4; } var bw = Math.Max(56, q.x.Width + 12); c.DrawRectangle(BoxBg, new Pen(q.b.Active ? Hot : Ui.Line, q.b.Active ? 2 : 1), new Rect(x, y, bw, h)); c.DrawText(q.x, new(x + 6, y + (h - q.x.Height) / 2)); x += bw + gap;
            }
        }
        public override void Render(DrawingContext c)
        {
            if (v.hoverDue) v.Hover(v.mouse);
            if (v.Preview is { } f && v.Picking) { var es = f(v.Cursor).ToList(); v.Paths(c, PrevPen, es.Flat().Select(e => e.Path(0.3 / v.Scale))); }
            if (v.grip is { } gr)
            {
                if (gr.e is { } e) v.Paths(c, PrevPen, e.MoveGrip(gr.i, v.Cursor).Flat().Select(x => x.Path(0.3 / v.Scale)));
                else { var r = v.doc.P.Roads[gr.road]; var pi = (Pi[])r.Pis.Clone(); pi[gr.i] = pi[gr.i] with { X = v.Cursor.X, Y = v.Cursor.Y }; v.Paths(c, PrevPen, new[] { new Alignment(pi, r.Start).Path(), pi.Select(p => p.P()).ToList() }); }
            }
            if (v.area is { } ar && v.Shape(ar, v.dragging && ar.K != Kind.Auto ? null : v.W(v.mouse)) is { } sh)
            {
                bool cross = sh.K is Kind.Crossing or Kind.CPolygon, fence = sh.K == Kind.Fence; var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(v.S(sh.P[0]), !fence); foreach (var q in sh.P.Skip(1)) o.LineTo(v.S(q)); o.EndFigure(!fence); }
                if (v.doc.P.Entities.Count + v.doc.P.Points.Count < 30000) { var (ie, ip) = v.In(sh.K, sh.P); Lit(c, ie, ip); }
                c.DrawGeometry(fence ? null : Br(cross ? "#3046C878" : "#304D9FFF"), cross || fence ? new Pen(Br("#46C878"), 1, new DashStyle(new double[] { 5, 4 }, 0)) : new Pen(Br("#4D9FFF")), g);
            }
            else if (v.hover is Entity he && !v.doc.Sel.Contains(he)) Lit(c, new[] { he }, Array.Empty<SurveyPoint>()); else if (v.hover is SurveyPoint hp && !v.doc.SelPts.Contains(hp)) Lit(c, Array.Empty<Entity>(), new[] { hp });
            if (v.inside)
            {
                // a point: cross-hairs; choosing objects: pick box; idle: both. The system arrow is hidden here
                bool one = v.PickLocked || v.PickOne; var m = v.Picking && !v.held && !v.PickOne ? v.S(v.Cursor.P()) : v.mouse; if (v.pan == null) DrawCross(c, m, v.cos, v.sin, one ? 0 : v.CrossPct >= 100 ? v.Bounds.Width + v.Bounds.Height : Math.Max(v.Bounds.Width, v.Bounds.Height) * v.CrossPct / 200, v.area != null || v.Picking && !v.PickOne ? 0 : v.PickBox, Br(v.CrossColor), Br(v.Removing ? "#FF7A7A" : v.CrossColor));
                if (v.Cycling && v.under > 1 && v.pan == null && v.area == null) { var p = new Pen(Br("#4DA3FF"), 1.4); double x = m.X + v.PickBox + 5, y = m.Y - v.PickBox - 15; c.DrawRectangle(null, p, new Rect(x, y + 3, 7, 7)); c.DrawRectangle(Br("#15191F"), p, new Rect(x + 3, y, 7, 7)); }
            }
            if (v.inside && v.pan == null && v.Tip?.Invoke() is { } dt) Dyn(c, dt);
            if (v.twist != 0)
            {
                var o = new APoint(v.Bounds.Width - 36, 40); var n = new Vector(-v.sin, -v.cos); var e = new Vector(v.cos, -v.sin); var p = new Pen(Br("#FFE14D"), 1.6); APoint tip = o + n * 18; c.DrawLine(p, o - n * 18, tip); c.DrawLine(p, tip, tip - n * 9 + e * 5); c.DrawLine(p, tip, tip - n * 9 - e * 5);
                var t = Ui.Ft("N", 11, Br("#FFE14D")); var at = o + n * 27; c.DrawText(t, new(at.X - t.Width / 2, at.Y - t.Height / 2));
            }
            if (v.snap is { } s && (v.Picking || v.grip != null))
            {
                var p = new Pen(Br("#FFE14D"), 2); var q = s.at; const double h = 6;
                switch (s.kind) { case "end": c.DrawRectangle(null, p, new Rect(q.X - h, q.Y - h, 2 * h, 2 * h)); break; case "mid": var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(q.X, q.Y - h), false); o.LineTo(new(q.X + h, q.Y + h)); o.LineTo(new(q.X - h, q.Y + h)); o.EndFigure(true); } c.DrawGeometry(null, p, g); break; case "int": c.DrawLine(p, new(q.X - h, q.Y - h), new(q.X + h, q.Y + h)); c.DrawLine(p, new(q.X - h, q.Y + h), new(q.X + h, q.Y - h)); break; default: c.DrawEllipse(null, p, q, h, h); break; }
                c.DrawText(Ui.Ft(s.kind, 11, Br("#FFE14D")), new(q.X + 10, q.Y + 8));
            }
        }
    }
}
