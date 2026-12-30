using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Masar.Core;
using APoint = Avalonia.Point;
namespace Masar.App;

/// <summary>Pan/zoom chart with independent axes, shared by profile, sections and mass diagram.</summary>
public abstract class Chart : Control
{
    protected double X0, Y0, Sx = 1, Sy = 1; protected double L => 62 * Math.Max(1, (Of is { } d ? TextLooks.Of(d.P, TextLooks.Panels).Mm ?? 11 : 11) / 11); protected const double B = 78, T = 26, R = 16; APoint? pan; public APoint Mouse; protected bool Inside;
    protected static readonly IPen GridPen = new Pen(PlanView.Br("#29313B")).ToImmutable(), GroundPen = new Pen(PlanView.Br("#5BD18B"), 1.8).ToImmutable(), DesignPen = new Pen(PlanView.Br("#FF6B6B"), 2.2).ToImmutable(), DatumPen = new Pen(PlanView.Br("#4DC4E8"), 1.2).ToImmutable();
    protected virtual double Bottom => 26;
    protected Chart() { ClipToBounds = true; }
    protected APoint S(double x, double y) => new(L + (x - X0) * Sx, Bounds.Height - Bottom - (y - Y0) * Sy);
    protected (double X, double Y) W(APoint p) => ((p.X - L) / Sx + X0, (Bounds.Height - Bottom - p.Y) / Sy + Y0);
    protected void FitTo(double x0, double x1, double y0, double y1, bool equal = false)
    {
        double w = Bounds.Width - L - R, h = Bounds.Height - T - Bottom; if (w < 10 || h < 10) return; x1 = Math.Max(x1, x0 + 1e-3); y1 = Math.Max(y1, y0 + 1e-3);
        double my = (y1 - y0) * .1; y0 -= my; y1 += my; Sx = w / (x1 - x0); Sy = h / (y1 - y0); X0 = x0; Y0 = y0;
        if (equal) { var s = Math.Min(Sx, Sy); X0 -= (w / s - (x1 - x0)) / 2; Y0 -= (h / s - (y1 - y0)) / 2; Sx = Sy = s; }
    }
    public abstract void Fit();
    /// <summary>Moves and enlarges the chart by fingers.</summary>
    public void Slide(APoint from, APoint to, double by) { var a = W(from); if (Sx * by is > 1e-5 and < 1e5) { Sx *= by; Sy *= by; } var b = W(to); X0 += a.X - b.X; Y0 += a.Y - b.Y; InvalidateVisual(); }
    /// <summary>Shows the readings at a place, as the mouse does.</summary>
    public void Read(APoint? p) { Inside = p != null; if (p is { } q) Mouse = q; InvalidateVisual(); }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Fit(); InvalidateVisual(); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { var p = e.GetPosition(this); var a = W(p); var k = Math.Pow(1.2, e.Delta.Y); if (Sx * k is < 1e-5 or > 1e5) return; Sx *= k; if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift)) Sy *= k; var b = W(p); X0 += a.X - b.X; Y0 += a.Y - b.Y; InvalidateVisual(); }
    protected virtual bool Press(APoint p, int clicks) => false; protected virtual void Drag(APoint p) { } protected virtual void Drop(APoint p) { } protected virtual void RightClick(APoint p) { } bool dragging; APoint? right;
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this); var b = e.GetCurrentPoint(this).Properties; right = b.IsRightButtonPressed ? p : null; if (b.IsMiddleButtonPressed && e.ClickCount == 2) { Fit(); InvalidateVisual(); return; }
        if (b.IsLeftButtonPressed && Press(p, e.ClickCount)) dragging = true; else pan = p; e.Pointer.Capture(this);
    }
    protected override void OnPointerMoved(PointerEventArgs e) { var p = e.GetPosition(this); Mouse = p; Inside = true; if (dragging) Drag(p); else if (pan is { } q) { X0 -= (p.X - q.X) / Sx; Y0 += (p.Y - q.Y) / Sy; pan = p; } InvalidateVisual(); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { e.Pointer.Capture(null); pan = null; if (right is { } q && e.InitialPressMouseButton == MouseButton.Right) { right = null; var z = e.GetPosition(this); if (Math.Abs(z.X - q.X) + Math.Abs(z.Y - q.Y) < 5) RightClick(z); return; } if (dragging) { dragging = false; Drop(e.GetPosition(this)); } }
    protected override void OnPointerExited(PointerEventArgs e) { Inside = false; InvalidateVisual(); }
    public static double Step(double raw) { var p = Math.Pow(10, Math.Floor(Math.Log10(raw))); var m = raw / p; return p * (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10); }
    protected void Text(DrawingContext c, string s, APoint at, IBrush b, double size = 11, bool center = false, bool right = false) { var (t, up) = Say(s, size, b); t.Draw(c, new(at.X - (center ? t.Width / 2 : right ? t.Width : 0), at.Y - up)); }
    protected virtual Doc? Of => null;
    /// <summary>The text in the look chosen for these panels, and how far a larger one starts higher so that it stays on its line.</summary>
    protected (Fonts.Placed T, double Up) Say(string s, double size, IBrush b) { var l = Of is { } d ? TextLooks.Of(d.P, TextLooks.Panels) : null; double k = (l?.Mm ?? 11) / 11; return (new(s, size * k, l?.Font, b), size * (k - 1) * .6); }
    protected void Line(DrawingContext c, IPen pen, IEnumerable<(double X, double Y)> p) { var g = new StreamGeometry(); using (var x = g.Open()) { bool on = false; foreach (var q in p) if (!on) { x.BeginFigure(S(q.X, q.Y), false); on = true; } else x.LineTo(S(q.X, q.Y)); if (!on) return; x.EndFigure(false); } c.DrawGeometry(null, pen, g); }
    protected void Axes(DrawingContext c, Func<double, string> fx, double xPx = 90)
    {
        c.FillRectangle(Ui.Bg, new(Bounds.Size)); double w = Bounds.Width, h = Bounds.Height - Bottom; var (x0, y0) = W(new(L, h)); var (x1, y1) = W(new(w - R, T)); double sx = Step(xPx / Sx), sy = Step(40 / Sy);
        for (var i = Math.Ceiling(x0 / sx); i * sx <= x1; i++) { var p = S(i * sx, y0); c.DrawLine(GridPen, new(p.X, T), new(p.X, h)); Text(c, fx(i * sx), new(p.X, h + 5), Ui.Dim, 10.5, true); }
        for (var i = Math.Ceiling(y0 / sy); i * sy <= y1; i++) { var p = S(x0, i * sy); c.DrawLine(GridPen, new(L, p.Y), new(w - R, p.Y)); Text(c, (i * sy + 0.0).ToString("#,0.##", Geo.Inv), new(L - 6, p.Y - 7), Ui.Dim, 10.5, false, true); }
    }
    protected void Empty(DrawingContext c, string s) { c.FillRectangle(Ui.Bg, new(Bounds.Size)); Text(c, s, new(Bounds.Width / 2, Bounds.Height / 2 - 10), Ui.Dim, 14, true); }
    protected IDisposable Inner(DrawingContext c) => c.PushClip(new Rect(L, T, Math.Max(0, Bounds.Width - L - R), Math.Max(0, Bounds.Height - T - Bottom)));
}

public sealed class ProfileView : Chart
{
    protected override Doc? Of => doc; readonly Doc doc; int drag = -1; Pvi moved; string? fitted; public event Action<APoint, int, double, double>? Menu; public event Action<int>? EditPvi;
    protected override double Bottom => B;
    /// <summary>Says how to edit with the mouse.</summary>
    public bool Hints = true;
    public ProfileView(Doc d) { doc = d; doc.Changed += () => { var key = $"{doc.Road?.Name}|{doc.Path}|{doc.Calc?.Al.Start:0.0}|{doc.Calc?.Al.End:0.0}|{doc.Road?.Pvis.Length > 1}|{doc.Surf != null}|{doc.Road?.Grounds.Length}|{doc.Road?.Shown.Length}|{(doc.Road is { } r ? doc.Extra(r).Cross.Count : 0)}"; if (key != fitted) { fitted = key; Fit(); } InvalidateVisual(); }; }
    public override void Fit() { if (doc.Calc is not { } k) return; var z = k.GroundLine.Where(g => !double.IsNaN(g.Z)).Select(g => g.Z).Concat(k.Road.Pvis.Select(p => p.Z)).Concat(doc.Extra(k.Road).Lines.SelectMany(l => l.At).Select(q => q.Z).Where(q => !double.IsNaN(q))).Concat(k.Road.Marks.Concat(doc.Extra(k.Road).Cross).Select(m => m.Z)).ToList(); if (z.Count > 0) FitTo(k.Al.Start, k.Al.End, z.Min(), z.Max()); }
    int Near(APoint p) { if (doc.Road is { } r) for (int i = 0; i < r.Pvis.Length; i++) { var s = S(r.Pvis[i].S, r.Pvis[i].Z); if (Math.Abs(s.X - p.X) < 8 && Math.Abs(s.Y - p.Y) < 8) return i; } return -1; }
    protected override void RightClick(APoint p) { if (doc.Calc is { Al.Elems.Count: > 0 }) { var (s, z) = W(p); Menu?.Invoke(p, Near(p), s, z); } }
    protected override bool Press(APoint p, int clicks)
    {
        if (doc.Road is not { } r) return false; if (Near(p) is >= 0 and var i) { if (clicks == 2) { drag = -1; EditPvi?.Invoke(i); return false; } drag = i; moved = r.Pvis[i]; return true; }
        if (clicks == 2) { var (x, y) = W(p); if (x < doc.Calc!.Al.Start || x > doc.Calc.Al.End) return false; doc.SetRoad("Add PVI", q => q with { Pvis = q.Pvis.Append(new(Math.Round(x, 2), Math.Round(y, 2))).OrderBy(v => v.S).ToArray() }); }
        return false;
    }
    protected override void Drag(APoint p)
    {
        if (doc.Road is not { } r || drag >= r.Pvis.Length) return; var (x, y) = W(p); double lo = drag > 0 ? r.Pvis[drag - 1].S + 1 : doc.Calc!.Al.Start, hi = drag < r.Pvis.Length - 1 ? r.Pvis[drag + 1].S - 1 : doc.Calc!.Al.End; if (lo > hi) return;
        moved = moved with { S = Math.Round(Math.Clamp(x, lo, hi), 2), Z = Math.Round(y, 2) };
    }
    protected override void Drop(APoint p) { int i = drag; drag = -1; if (doc.Road is { } r && i < r.Pvis.Length && r.Pvis[i] != moved) { var m = moved; doc.SetRoad("Move PVI", q => { var v = (Pvi[])q.Pvis.Clone(); v[i] = m; return q with { Pvis = v }; }); } InvalidateVisual(); }
    public override void Render(DrawingContext c)
    {
        if (doc.Calc is not { } k || k.Al.Elems.Count == 0) { Empty(c, "Create an alignment to see its profile."); return; }
        Axes(c, k.Al.Sta); var pv = k.Road.Pvis; var pr = k.Pr; if (drag >= 0) { pv = (Pvi[])pv.Clone(); pv[drag] = moved; pr = new(pv); }
        var ex = doc.Extra(k.Road); double h = Bounds.Height - Bottom, sx = Step(90 / Sx); Text(c, "Ground", new(6, h + 24), Ui.Good, 10.5); Text(c, "Design", new(6, h + 40), PlanView.Br("#FF8A8A"), 10.5); Text(c, "Diff", new(6, h + 56), Ui.Dim, 10.5);
        for (var i = Math.Ceiling(Math.Max(k.Al.Start, X0) / sx); i * sx <= k.Al.End; i++)
        {
            double s = i * sx, px = S(s, 0).X; if (px > Bounds.Width - 20) break; var g = doc.Surf?.ElevationAt(k.Al.At(s).P); var d = pr.ZAt(s);
            if (g is { } gz) Text(c, gz.ToString("0.00", Geo.Inv), new(px, h + 24), Ui.Good, 10.5, true); if (d is { } dz) Text(c, dz.ToString("0.00", Geo.Inv), new(px, h + 40), PlanView.Br("#FF8A8A"), 10.5, true); if (g != null && d != null) Text(c, (d - g).Value.ToString("+0.00;-0.00", Geo.Inv), new(px, h + 56), Ui.Dim, 10.5, true);
        }
        using (Inner(c))
        {
            foreach (var l in ex.Lines) foreach (var run in Export.Runs(l.At)) Line(c, new Pen(PlanView.Br(l.Color!), 1.3), run); foreach (var run in Export.Runs(k.GroundLine)) Line(c, GroundPen, run);
            foreach (var (m, own) in k.Road.Marks.Select(m => (m, true)).Concat(ex.Cross.Select(m => (m, false)))) { var q = S(m.S, m.Z); var b = PlanView.Br(own ? "#FFE14D" : "#C58BFF"); c.DrawEllipse(null, new Pen(b, 1.4), q, 4, 4); c.DrawLine(new Pen(b, .8, DashStyle.Dash), new(q.X, q.Y - 5), new(q.X, T + 14)); Text(c, m.Name, new(q.X + 3, T + 2), b, 10.5); } Line(c, new Pen(PlanView.Br("#7A4A4A"), 1, DashStyle.Dash), pv.Select(p => (p.S, p.Z))); if (pr.V.Length > 1) Line(c, DesignPen, Export.DesignLine(pr));
            for (int i = 0; i < pv.Length; i++)
            {
                var s = S(pv[i].S, pv[i].Z); c.DrawRectangle(PlanView.Br("#FF7A7A"), new Pen(Brushes.White, .8), new Rect(s.X - 4, s.Y - 4, 8, 8));
                if (i + 1 < pv.Length && pv[i + 1].S > pv[i].S) { var m = S((pv[i].S + pv[i + 1].S) / 2, (pv[i].Z + pv[i + 1].Z) / 2); if (S(pv[i + 1].S, 0).X - s.X > 60) Text(c, ((pv[i + 1].Z - pv[i].Z) / (pv[i + 1].S - pv[i].S) * 100).ToString("+0.00;-0.00", Geo.Inv) + "%", new(m.X, m.Y + 8), Brushes.White, 11, true); }
            }
            foreach (var v in pr.Curves) { var p = pr.V[v.Index]; var s = S(p.S, p.Z); bool bad = v.K < DesignCheck.MinK(k.Road.Speed, v.Crest); Text(c, $"K={v.K:0.0}  L={v.Evc - v.Bvc:0}", new(s.X, s.Y - 24), bad ? Ui.Warn : Ui.Dim, 11, true); }
            if (Inside && Mouse.X > L && Mouse.Y < h) c.DrawLine(new Pen(PlanView.Br("#5C6878")), new(Mouse.X, T), new(Mouse.X, h));
        }
        if (Inside && Mouse.X > L) { var x = Math.Clamp(W(Mouse).X, k.Al.Start, k.Al.End); Text(c, $"{k.Al.Sta(x)}   ground {F(doc.Surf?.ElevationAt(k.Al.At(x).P))}   design {F(pr.ZAt(x))}   grade {F(pr.GradeAt(x) * 100)}%", new(L, 6), Brushes.White); }
        else if (Hints) Text(c, pv.Length < 2 ? "No design profile yet: double-click to add PVIs, or use Suggest profile." : "Drag a PVI, double-click it to type values. Double-click elsewhere adds one; right-click for more.", new(L, 6), Ui.Dim);
        double lx = Bounds.Width - R; foreach (var l in Enumerable.Reverse(ex.Lines)) { var (t, up) = Say(l.Name, 10.5, PlanView.Br(l.Color!)); lx -= t.Width + 14; t.Draw(c, new(lx, 7 - up)); }
        static string F(double? v) => v?.ToString("0.00", Geo.Inv) ?? "-";
    }
}

public sealed class SectionView : Chart
{
    static readonly IPen PipePen = new Pen(PlanView.Br("#4DA3FF"), 1.5).ToImmutable(), LayerPen = new Pen(PlanView.Br("#FFB454"), 1).ToImmutable(); protected override Doc? Of => doc; readonly Doc doc; public int Index; public SectionView(Doc d) { doc = d; }
    public XSection? Cur => doc.Calc?.Cor is { Sections.Count: > 0 } c ? c.Sections[Index = Math.Clamp(Index, 0, c.Sections.Count - 1)] : null;
    public override void Fit() { if (Cur is not { } x) return; double w = Math.Max(-x.Top[0].X, x.Top[^1].X) * 1.25 + 2; var z = x.Top.Select(p => p.Z).Concat(x.Ground.Where(g => g.X1 > -w && g.X0 < w).SelectMany(g => new[] { g.Z0, g.Z1 })).ToList(); FitTo(-w, w, z.Min(), z.Max(), true); }
    public override void Render(DrawingContext c)
    {
        if (Cur is not { } x) { Empty(c, doc.Calc?.CorridorError ?? "Create an alignment first."); return; }
        Axes(c, v => Ui.N(v, 1));
        using (Inner(c))
        {
            foreach (var g in x.Ground) Line(c, GroundPen, new[] { (g.X0, g.Z0), (g.X1, g.Z1) }); foreach (var p in x.Layers) { Line(c, LayerPen, new[] { (p.X0, p.Z0), (p.X0, p.Z0 - p.T), (p.X1, p.Z1 - p.T), (p.X1, p.Z1) }); } foreach (var d in x.Datum) Line(c, DatumPen, new[] { (d.X0, d.Z0), (d.X1, d.Z1) }); Line(c, DesignPen, x.Top); foreach (var p in doc.WithPipes(doc.Road!, x).Pipes) { c.DrawEllipse(null, PipePen, S(p.X, p.Z), p.Rx * Sx, p.Rz * Sy); Text(c, p.Name, new(S(p.X + p.Rx, p.Z).X + 4, S(p.X, p.Z).Y - 7), PipePen.Brush!, 10.5); }
            c.DrawLine(new Pen(PlanView.Br("#56616F"), 1, DashStyle.Dash), new(S(0, 0).X, T), new(S(0, 0).X, Bounds.Height - Bottom));
            foreach (var (o, z) in new[] { x.Top[0], x.Top[^1] }) { var s = S(o, z); c.DrawEllipse(Brushes.White, null, s, 3, 3); Text(c, $"{o:0.00}, {z:0.00}", new(s.X, s.Y - 20), Brushes.White, 11, true); }
        }
        Text(c, $"{doc.Calc!.Al.Sta(x.S)}{(x.Name == "" ? "" : $"  ({x.Name})")}    design {x.Cl:0.00}    ground {x.GroundCl?.ToString("0.00", Geo.Inv) ?? "-"}    " + (x.Ok ? $"cut {x.Cut:0.00} m²    fill {x.Fill:0.00} m²" : "INCOMPLETE: slopes do not reach the ground surface"), new(L, 6), x.Ok ? Brushes.White : Ui.Warn, 12);
    }
}

public sealed class MassView : Chart
{
    protected override Doc? Of => doc; readonly Doc doc; public MassView(Doc d) { doc = d; }
    public override void Fit() { if (doc.Calc?.Cor is { Volumes.Count: > 1 } c) FitTo(c.Volumes[0].S, c.Volumes[^1].S, Math.Min(0, c.Volumes.Min(v => v.Mass)), Math.Max(0, c.Volumes.Max(v => v.Mass))); }
    public override void Render(DrawingContext c)
    {
        if (doc.Calc?.Cor is not { } k) { Empty(c, doc.Calc?.CorridorError ?? "Create an alignment first."); return; }
        Axes(c, doc.Calc!.Al.Sta); using (Inner(c)) { c.DrawLine(new Pen(Brushes.Gray), S(k.Volumes[0].S, 0), S(k.Volumes[^1].S, 0)); Line(c, new Pen(Ui.Accent, 2), k.Volumes.Select(v => (v.S, v.Mass))); }
        Text(c, "Mass diagram (m³): rising = cut, falling = fill", new(L, 6), Ui.Dim);
    }
}
