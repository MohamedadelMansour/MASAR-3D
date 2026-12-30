using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
namespace Masar.Core;

/// <summary>An object made of simpler ones that is picked, moved and erased as a whole: block, dimension, paragraph.</summary>
public abstract record Compound : Entity
{
    static readonly ConditionalWeakTable<Compound, IReadOnlyList<Entity>> made = new();
    protected abstract IReadOnlyList<Entity> Make();
    /// <summary>The pieces in drawing coordinates, with their final layer and colour.</summary>
    public IReadOnlyList<Entity> Parts() => made.GetValue(this, x => x.Make());
    public override IReadOnlyList<Pt> Path(double tol) { var b = Bounds(); if (b.IsEmpty()) return Array.Empty<Pt>(); var r = Area.Rect(new(b.X0, b.Y0), new(b.X1, b.Y1)); return r.Append(r[0]).ToArray(); }
    public override Box Bounds() => Parts().Aggregate(Box.Empty, (b, e) => e.Bounds() is var x && x.IsEmpty() ? b : b.Add(x));
    public override double DistTo(Pt p) => Parts().Select(e => e.DistTo(p)).DefaultIfEmpty(double.MaxValue).Min();
}

public static class Flatten
{
    /// <summary>The object itself, or everything a compound object is drawn with.</summary>
    public static IEnumerable<Entity> Flat(this Entity e) => e is Compound c ? c.Parts().SelectMany(Flat) : new[] { e };
    public static IEnumerable<Entity> Flat(this IEnumerable<Entity> s) => s.SelectMany(Flat);
}

/// <summary>Named drawing piece; its base point is 0,0. With Source it is an external reference: the pieces come from that file and K is metres per unit of it.</summary>
public sealed record BlockDef(string Name, Entity[] Items)
{
    public string? Source { get; init; }
    public double K { get; init; } = 1;
}

/// <summary>A block placed in the drawing.</summary>
public record InsertEnt(string Block, Vtx P, double S = 1, double Angle = 0, bool Flip = false) : Compound
{
    /// <summary>Pieces of the definition; filled in by Project.Link, not saved with each placement.</summary>
    [JsonIgnore] public Entity[] Items { get; init; } = Array.Empty<Entity>();
    public Xf At() { double c = S * Math.Cos(Angle), s = S * Math.Sin(Angle), f = Flip ? -1 : 1; return new(c, s, -s * f, c * f, P.X, P.Y); }
    protected override IReadOnlyList<Entity> Make() { var m = At(); return Items.Select(e => Own(e.Apply(m))).ToList(); }
    /// <summary>Pieces on layer 0 follow the layer and colour of the block, as in AutoCAD.</summary>
    Entity Own(Entity e) => e.Layer == "0" ? e with { Layer = Layer, Color = e.Color ?? Color } : e;
    public override Entity Apply(Xf m) => this with { P = m.Do(P), S = S * m.Scale(), Angle = Geo.Norm(m.Angle(Angle)), Flip = Flip != m.Mirrored() };
    public override IReadOnlyList<Vtx> Grips() => new[] { P };
    public override Entity MoveGrip(int i, Vtx to) => this with { P = to };
    public override Box Bounds() => base.Bounds() is var b && b.IsEmpty() ? new(P.X, P.Y, P.X, P.Y) : b;
}

/// <summary>Paragraph hanging from its top left corner; Width 0 = no wrapping.</summary>
public record MTextEnt(Vtx P, double H, double Angle, string Text, double Width = 0) : Compound
{
    public string? Font { get; init; }
    public List<string> Lines()
    {
        var r = new List<string>();
        foreach (var l in Text.Replace("\r", "").Split('\n'))
        {
            if (Width <= 0) { r.Add(l); continue; } var cur = "";
            foreach (var w in l.Split(' ')) { var n = cur == "" ? w : cur + " " + w; if (cur != "" && TextEnt.Wide(n, Font) * H > Width) { r.Add(cur); cur = w; } else cur = n; } r.Add(cur);
        }
        return r;
    }
    protected override IReadOnlyList<Entity> Make()
    {
        var down = Pt.Polar(Angle - Math.PI / 2); return Lines().Select((t, i) => (t, i)).Where(x => x.t.Trim() != "").Select(x => (Entity)new TextEnt(Vtx.Of(P.P() + down * (H + x.i * H * 5 / 3), P.Z), H, Angle, x.t) { Font = Font, Layer = Layer, Color = Color }).ToList();
    }
    public override Entity Apply(Xf m) => this with { P = m.Do(P), H = H * m.Scale(), Paper = Paper * m.Scale(), Width = Width * m.Scale(), Angle = m.Mirrored() ? Angle : m.Angle(Angle) };
    public override IReadOnlyList<Vtx> Grips() => new[] { P };
    public override Entity MoveGrip(int i, Vtx to) => this with { P = to };
}

public enum DimKind { Linear, Aligned, Radius, Diameter, Angular }
/// <summary>Dimension; the value is measured from its points each time it is drawn. Linear: A, B measured along Dir. Radius and diameter: A centre, B on the curve. Angular: C corner, from A to B on the side of At.</summary>
public record DimEnt(DimKind Kind, Vtx A, Vtx B, Vtx At, double H) : Compound
{
    public double Dir { get; init; }
    public string? Font { get; init; }
    public Vtx? C { get; init; }
    public int Dec { get; init; } = 3;
    /// <summary>Metres for one unit measured: scale / 1000 for a dimension on paper over a window.</summary>
    public double K { get; init; } = 1;
    /// <summary>What it measures through a window of its sheet, so that it follows the window.</summary>
    public Anchor? On { get; init; }
    double Along() => Kind == DimKind.Aligned ? (B.P() - A.P()).Angle() : Dir;
    (double From, double Sweep) Arc()
    {
        var c = C!.Value.P(); double a = (A.P() - c).Angle(), b = (B.P() - c).Angle(), w = Geo.Norm(b - a), t = Geo.Norm((At.P() - c).Angle() - a); return t <= w ? (a, w) : (b, 2 * Math.PI - w);
    }
    /// <summary>Metres, or radians for an angle.</summary>
    public double Value() => Kind switch { DimKind.Angular => Arc().Sweep, DimKind.Radius => A.P().Dist(B.P()), DimKind.Diameter => 2 * A.P().Dist(B.P()), _ => Math.Abs((B.P() - A.P()).Dot(Pt.Polar(Along()))) };
    public string Label() { var f = "0." + new string('0', Math.Clamp(Dec, 0, 8)); f = f.TrimEnd('.'); string N(double v) => v.ToString(f, Geo.Inv); return Kind switch { DimKind.Angular => N(Value() * 180 / Math.PI) + "°", DimKind.Radius => "R" + N(K * Value()), DimKind.Diameter => "Ø" + N(K * Value()), _ => N(K * Value()) }; }
    protected override IReadOnlyList<Entity> Make()
    {
        var r = new List<Entity>(); void L(Pt a, Pt b) { if (a.Dist(b) > 1e-9) r.Add(new LineEnt(Vtx.Of(a), Vtx.Of(b))); }
        void Arrow(Pt tip, Pt dir) { var n = new Pt(-dir.Y, dir.X); r.Add(new HatchEnt(new[] { new[] { tip, tip - dir * H + n * (H / 6), tip - dir * H - n * (H / 6) } }, 0) { Full = true }); }
        var text = Label(); var w = TextEnt.Wide(text, Font) * H;
        void T(Pt mid, double ang) { ang = Geo.Wrap(ang); if (ang > Math.PI / 2 + 1e-9) ang -= Math.PI; else if (ang <= -Math.PI / 2 + 1e-9) ang += Math.PI; Pt u = Pt.Polar(ang), n = new(-u.Y, u.X); r.Add(new TextEnt(Vtx.Of(mid - u * (w / 2) + n * (H * .4)), H, ang, text) { Font = Font }); }
        Pt a = A.P(), b = B.P(), at = At.P();
        if (Kind is DimKind.Linear or DimKind.Aligned)
        {
            Pt u = Pt.Polar(Along()), n = new(-u.Y, u.X), p = a + n * (at - a).Dot(n), q = b + n * (at - b).Dot(n); if ((q - p).Dot(u) < 0) (p, q, a, b) = (q, p, b, a);
            foreach (var (s, e) in new[] { (a, p), (b, q) }) if (s.Dist(e) > H / 2) { var d = (e - s) * (1 / s.Dist(e)); L(s + d * (H * .35), e + d * (H * .5)); }
            bool room = p.Dist(q) > 2.5 * H; if (room) L(p, q); else { L(p - u * (2 * H), q + u * (2 * H)); } Arrow(p, room ? u * -1 : u); Arrow(q, room ? u : u * -1); T((p + q) * .5, u.Angle());
        }
        else if (Kind == DimKind.Angular)
        {
            if (C is not { } cv) return r; var c = cv.P(); var (s, sw) = Arc(); var R = Math.Max(at.Dist(c), 1e-9); r.Add(new ArcEnt(Vtx.Of(c), R, Geo.Norm(s), sw)); Pt p = c + Pt.Polar(s, R), q = c + Pt.Polar(s + sw, R); double turn = Math.Min(H / R / 2, sw / 4);
            foreach (var k in new[] { a, b }) if (k.Dist(c) < R - H / 2 && k.Dist(c) > 1e-9) { var d = (k - c) * (1 / k.Dist(c)); L(k + d * (H * .35), c + d * (R + H * .5)); }
            Arrow(p, Pt.Polar(s - Math.PI / 2 + turn)); Arrow(q, Pt.Polar(s + sw + Math.PI / 2 - turn)); T(c + Pt.Polar(s + sw / 2, R), s + sw / 2 - Math.PI / 2);
        }
        else
        {
            double R = a.Dist(b), far = at.Dist(a); var d = far > 1e-9 ? (at - a) * (1 / far) : R > 1e-9 ? (b - a) * (1 / R) : new Pt(1, 0); var p = a + d * R; bool outside = far > R;
            if (Kind == DimKind.Diameter) { L(a - d * R, p); Arrow(p, d); Arrow(a - d * R, d * -1); } else if (!outside) { L(a, p); Arrow(p, d); }
            if (outside) { L(p, a + d * (far + w / 2)); if (Kind == DimKind.Radius) Arrow(p, d * -1); } T(outside ? at : a + d * (Kind == DimKind.Diameter ? far : R / 2), d.Angle());
        }
        for (int i = 0; i < r.Count; i++) r[i] = r[i] with { Layer = Layer, Color = Color }; return r;
    }
    public override Entity Apply(Xf m) => this with { A = m.Do(A), B = m.Do(B), At = m.Do(At), C = C is { } c ? m.Do(c) : null, H = H * m.Scale(), Paper = Paper * m.Scale(), Dir = m.Angle(Dir) };
    public override IReadOnlyList<Vtx> Grips() => C is { } c ? new[] { A, B, At, c } : new[] { A, B, At };
    public override Entity MoveGrip(int i, Vtx to) => i switch { 0 => this with { A = to }, 1 => this with { B = to }, 2 => this with { At = to }, _ => this with { C = to } };
}

/// <summary>Smooth curve through points (cubic, continuous curvature).</summary>
public record SplineEnt(Vtx[] V, bool Closed = false) : Entity
{
    static readonly ConditionalWeakTable<SplineEnt, List<Pt[]>> kept = new();
    /// <summary>The curve as Bezier pieces, one between each two points.</summary>
    public IReadOnlyList<Pt[]> Beziers() => kept.GetValue(this, x => x.Make());
    List<Pt[]> Make()
    {
        var o = V[0].P(); var p = new List<Pt>(); foreach (var v in V) if (p.Count == 0 || p[^1].Dist(v.P() - o) > 1e-9) p.Add(v.P() - o); if (Closed && p.Count > 2 && p[0].Dist(p[^1]) > 1e-9) p.Add(p[0]); int n = p.Count - 1; var r = new List<Pt[]>(); if (n < 1) return r;
        bool loop = Closed && n > 2; var h = Enumerable.Range(0, n).Select(i => p[i].Dist(p[i + 1])).ToArray(); var s = Enumerable.Range(0, n).Select(i => (p[i + 1] - p[i]) * (1 / h[i])).ToArray(); var m = new Pt[n + 1]; for (int i = 0; i <= n; i++) m[i] = s[Math.Min(i, n - 1)];
        // the system is diagonally dominant, so each sweep at least halves the error
        for (int k = 0; k < 60; k++) for (int i = 0; i <= n; i++)
        {
            if (!loop && i == 0) m[0] = (s[0] * 3 - m[1]) * .5; else if (!loop && i == n) m[n] = (s[n - 1] * 3 - m[n - 1]) * .5;
            else if (i == n) m[n] = m[0]; else { int a = i == 0 ? n - 1 : i - 1; m[i] = ((s[a] * h[i] + s[i] * h[a]) * 3 - m[a] * h[i] - m[i + 1] * h[a]) * (1 / (2 * (h[a] + h[i]))); }
        }
        for (int i = 0; i < n; i++) r.Add(new[] { p[i] + o, p[i] + m[i] * (h[i] / 3) + o, p[i + 1] - m[i + 1] * (h[i] / 3) + o, p[i + 1] + o }); return r;
    }
    public override IReadOnlyList<Pt> Path(double tol)
    {
        var b = Beziers(); if (b.Count == 0) return new[] { V[0].P(), V[0].P() }; var r = new List<Pt> { b[0][0] };
        foreach (var q in b)
        {
            var d = Math.Max((q[0] - q[1] * 2 + q[2]).Len(), (q[1] - q[2] * 2 + q[3]).Len()); int n = Math.Clamp((int)Math.Ceiling(Math.Sqrt(.75 * d / Math.Max(tol, 1e-6))), 1, 300);
            for (int i = 1; i < n; i++) { double t = (double)i / n, u = 1 - t; r.Add(q[0] + (q[1] - q[0]) * (3 * u * u * t) + (q[2] - q[0]) * (3 * u * t * t) + (q[3] - q[0]) * (t * t * t)); } r.Add(q[3]);
        }
        return r;
    }
    public override Entity Apply(Xf m) => this with { V = V.Select(m.Do).ToArray() };
    public override IReadOnlyList<Vtx> Grips() => V;
    public override Entity MoveGrip(int i, Vtx to) { var v = (Vtx[])V.Clone(); v[i] = to; return this with { V = v }; }
}
