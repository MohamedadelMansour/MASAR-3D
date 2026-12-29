namespace Masar.Core;

/// <summary>Intersection of two roads; the main road keeps its crown. R = curb return radii: ahead right, ahead left, back right, back left, seen along the main road.</summary>
public sealed record Junction(string Name, string Main, string Side, Pt At, double[] R)
{
    /// <summary>Strip of the typical section whose outer edge the curb returns join; null = the last one with pavement.</summary>
    public string? EdgeMain { get; init; }
    public string? EdgeSide { get; init; }
    public double Spacing { get; init; } = 1;
}
/// <summary>One curb return, from the main road to the side road. Steep = steepest grade in percent.</summary>
public sealed record CurbReturn(string Name, double R, Pt Centre, double SMain, double SSide, List<Pt3> Edge, List<Pt3> Outer, double Length, double Steep);
public sealed record JunctionResult(List<CurbReturn> Returns, List<Opening> OnMain, List<Opening> OnSide, MeshData Pave, MeshData Shoulder, MeshData Slopes, MeshData Under, List<(Pt3 A, Pt3 B, bool Cut)> Rays, List<List<Pt3>> Lines, List<string> Notes, double Skew, double SMain, double SSide)
{
    /// <summary>Finished surface without upright faces.</summary>
    public MeshData Top() => Junctions.Join(new[] { Pave, Shoulder, Slopes });
}

public static class Junctions
{
    readonly record struct Meet(double SM, double TS, List<Leg> Legs);
    /// <summary>Out = direction of the side road's stations away from the main road; On = side of the main road, + = right.</summary>
    readonly record struct Leg(int Out, int On);
    static (List<(double X, double Z)> In, List<(double W, double Dz, double Step, double Deep)> Out, double Deep, Assembly Section) E(Road r, Profile p, double s, int side, string? edge) => Corridor.Edge(r, p, s, side > 0, edge);

    static Meet Find(Road rm, Road rs, Alignment am, Alignment sa, Profile pm, Pt near, string? em)
    {
        if (am.Elems.Count == 0 || sa.Elems.Count == 0) throw new InvalidDataException("Both roads need an alignment."); if (!pm.Valid) throw new InvalidDataException($"{rm.Name} needs a design profile."); double sm, ts; double Edge(double s, int k) => E(rm, pm, s, k, em).In[^1].X;
        var x = Route.Crossings(am, sa); if (x.Count > 0) (sm, ts) = x.MinBy(c => am.At(c.S).P.Dist(near));
        else
        {
            var ends = new[] { sa.Start, sa.End }.Select(t => { var p = sa.At(t).P; var (s, o) = am.Project(p); return (T: t, S: s, O: o, True: Math.Abs(am.At(s, o).Dist(p)) < .01); }).Where(e => e.True && Math.Abs(e.O) <= Edge(e.S, e.O < 0 ? -1 : 1) + 1e-6).ToList(); if (ends.Count == 0) throw new InvalidDataException($"{rs.Name} neither crosses {rm.Name} nor ends on it. Its first or last point must lie on the main road's pavement, best on its centreline."); var e = ends.MinBy(q => sa.At(q.T).P.Dist(near)); (sm, ts) = (e.S, e.T);
        }
        var legs = new List<Leg>(); foreach (var d in new[] { 1, -1 })
        {
            double room = d > 0 ? sa.End - ts : ts - sa.Start; if (room < .5) continue; double far = Math.Min(room, 5); int on = am.Project(sa.At(ts + d * far).P).Off > 0 ? 1 : -1; if (room > Edge(sm, on) + 1) legs.Add(new(d, on));
        }
        if (legs.Count == 0) throw new InvalidDataException($"{rs.Name} does not leave the pavement of {rm.Name}."); return new(sm, ts, legs);
    }

    public static JunctionResult Run(Junction j, Road rm, Road rs, Surface? ground)
    {
        if (j.R is not { Length: 4 } || j.R.Any(r => !(r >= .5))) throw new InvalidDataException("Curb return radii must be 0.5 m or more."); Alignment am = new(rm.Pis, rm.Start), sa = new(rs.Pis, rs.Start); Profile pm = new(rm.Pvis), ps = new(rs.Pvis); if (!ps.Valid) throw new InvalidDataException($"{rs.Name} needs a design profile."); double step = Math.Clamp(j.Spacing, .25, 5);
        var (sm, ts, legs) = Find(rm, rs, am, sa, pm, j.At, j.EdgeMain); var hm = Pt.Polar(am.At(sm).H); var hs = Pt.Polar(sa.At(ts).H); double sin = Math.Abs(hm.Cross(hs)), skew = Math.Asin(Math.Min(1, sin)) * 180 / Math.PI; if (skew < 30) throw new InvalidDataException($"The roads meet at {skew:0}°. Below 30° this layout does not work; bend the side road first.");
        var rets = new List<CurbReturn>(); var om = new List<Opening>(); var notes = new List<string>(); var ends = new Dictionary<int, double>(); var pave = new Net(); var hard = new Net(); var slope = new Net(); var under = new Net(); var rays = new List<(Pt3, Pt3, bool)>(); var lines = new List<List<Pt3>>(); if (skew < 60) notes.Add($"The roads meet at {skew:0}°; 60° to 90° is usual.");
        Pt3 Main(double s, int on) { var e = E(rm, pm, s, on, j.EdgeMain).In[^1]; var p = am.At(s, on * e.X); return new(p.X, p.Y, e.Z); } Pt3 Side(double t, int k) { var e = E(rs, ps, t, k, j.EdgeSide).In[^1]; var p = sa.At(t, k * e.X); return new(p.X, p.Y, e.Z); }
        foreach (var leg in legs)
        {
            var d = leg.Out; var on = leg.On; var half = new Dictionary<int, (CurbReturn C, double S, double T, List<(double W, double Dz, double Step, double Deep)> OM, List<(double W, double Dz, double Step, double Deep)> OS, Pt Centre, int Arc, double[] W)>(); double em = E(rm, pm, sm, on, j.EdgeMain).In[^1].X;
            foreach (var e in new[] { 1, -1 })
            {
                int k = (hm * e).Dot(new Pt(hs.Y, -hs.X)) > 0 ? 1 : -1; double R = j.R[(e > 0 ? 0 : 2) + (on > 0 ? 0 : 1)]; var who = $"{(e > 0 ? "Ahead" : "Back")} {(on > 0 ? "right" : "left")}";
                // the centre lies at the radius from both edges
                Pt F(double s, double t) => am.At(s, on * (E(rm, pm, s, on, j.EdgeMain).In[^1].X + R)) - sa.At(t, k * (E(rs, ps, t, k, j.EdgeSide).In[^1].X + R)); double es = E(rs, ps, Math.Clamp(ts + d, sa.Start, sa.End), k, j.EdgeSide).In[^1].X; Pt u = hm * e, v = hs * d; double cos = u.Dot(v);
                double S = sm + e * (es + R + (em + R) * cos) / sin, T = ts + d * (em + R + (es + R) * cos) / sin; bool ok = false; for (int i = 0; i < 40; i++)
                {
                    S = Math.Clamp(S, Math.Max(am.Start, pm.Start), Math.Min(am.End, pm.End)); T = Math.Clamp(T, Math.Max(sa.Start, ps.Start), Math.Min(sa.End, ps.End)); var f = F(S, T); if (f.Len() < 1e-7) { ok = true; break; } const double h = 1e-3; double qs = S + h > Math.Min(am.End, pm.End) ? -h : h, qt = T + h > Math.Min(sa.End, ps.End) ? -h : h; Pt a = (F(S + qs, T) - f) * (1 / qs), b = (F(S, T + qt) - f) * (1 / qt); var det = a.Cross(b); if (Math.Abs(det) < 1e-9) break; S -= f.Cross(b) / det; T -= a.Cross(f) / det;
                }
                if (!ok || (S - sm) * e <= 0 || (T - ts) * d <= 0) throw new InvalidDataException($"{who}: a curb return of {R:0.##} m does not fit between the edges. The roads may end too early there, or curve too much; try another radius.");
                var c = am.At(S, on * (E(rm, pm, S, on, j.EdgeMain).In[^1].X + R)); Pt3 A = Main(S, on), C = Side(T, k); double a0 = (A.P() - c).Angle(), sw = Geo.Wrap((C.P() - c).Angle() - a0), len = Math.Abs(sw) * R; int n = Math.Max(8, (int)Math.Ceiling(len / step));
                double Gr(Func<double, Pt3> at, double s, double dir, double lo, double hi) { double x0 = Math.Clamp(s - .05 * dir, lo, hi), x1 = Math.Clamp(s + .05 * dir, lo, hi); Pt3 p = at(x0), q = at(x1); return (q.Z - p.Z) / Math.Max(1e-9, p.P().Dist(q.P())); }
                double g0 = Gr(s => Main(s, on), S, -e, Math.Max(am.Start, pm.Start), Math.Min(am.End, pm.End)), g1 = Gr(t => Side(t, k), T, d, Math.Max(sa.Start, ps.Start), Math.Min(sa.End, ps.End)); double Zc(double w) => (2 * w * w * w - 3 * w * w + 1) * A.Z + (w * w * w - 2 * w * w + w) * len * g0 + (3 * w * w - 2 * w * w * w) * C.Z + (w * w * w - w * w) * len * g1;
                // short first and last pieces, so that the slopes there stand square to the roads
                var ws = Enumerable.Range(0, n + 1).Select(i => i / (double)n).ToList(); if (len > .5) { ws.Insert(1, .02 / len); ws.Insert(n + 1, 1 - .02 / len); n += 2; } var arc = ws.Select(w => { var p = c + Pt.Polar(a0 + sw * w, R); return new Pt3(p.X, p.Y, Zc(w)); }).ToList(); arc[0] = A; arc[^1] = C; double steep = arc.Zip(arc.Skip(1), (p, q) => Math.Abs(q.Z - p.Z) / p.P().Dist(q.P())).Max() * 100;
                half[k] = (new(who, R, c, S, T, arc, new(), len, steep), S, T, E(rm, pm, S, on, j.EdgeMain).Out, E(rs, ps, T, k, j.EdgeSide).Out, c, n, ws.ToArray());
            }
            double tEnd = d > 0 ? half.Values.Max(x => x.T) : half.Values.Min(x => x.T); ends[d] = tEnd; om.Add(new(half.Values.Min(x => x.S), half.Values.Max(x => x.S), on, j.EdgeMain));
            // where the side road's centreline passes the main road's edge
            double Off(double t) { var (s, o) = am.Project(sa.At(t).P); return on * o - E(rm, pm, s, on, j.EdgeMain).In[^1].X; } double t0 = ts, t9 = tEnd; if (Off(t0) > 1e-6) throw new InvalidDataException($"{rs.Name} starts beyond the edge of {rm.Name}. Extend it to the main road's centreline."); for (int i = 0; i < 60; i++) { var m = (t0 + t9) / 2; if (Off(m) < 0) t0 = m; else t9 = m; }
            double sE = am.Project(sa.At(t0).P).S; var mid = Main(sE, on); var gap = mid.Z - ps.ZAt(t0)!.Value; if (Math.Abs(gap) > .02) notes.Add(FormattableString.Invariant($"{rs.Name} is {Math.Abs(gap):0.00} m {(gap > 0 ? "below" : "above")} the edge of {rm.Name} at {Geo.Sta(t0)}. The difference is spread over the intersection; INTERSECTIONPROFILE corrects the side road."));
            var rim = new Dictionary<int, List<Pt3>>(); foreach (var (k, h) in half)
            {
                var l = h.C.Edge.ToList(); double more = Math.Abs(tEnd - h.T); if (more > 1e-6) { int n = Math.Max(1, (int)Math.Ceiling(more / step)); for (int i = 1; i <= n; i++) l.Add(Side(h.T + (tEnd - h.T) * i / n, k)); } rim[k] = l;
                // shoulder: strips beyond the edge change from those of the main road to those of the side road along the return
                var wm = h.OM; var ws = h.OS; if (wm.Count != ws.Count) { (double, double, double, double) One(List<(double W, double Dz, double Step, double Deep)> q) => (q.Sum(x => x.W), q.Sum(x => x.Dz + x.Step), 0, q.Select(x => x.Deep).DefaultIfEmpty(0).Max()); wm = new() { One(wm) }; ws = new() { One(ws) }; } if (Math.Max(wm.Sum(x => x.W), ws.Sum(x => x.W)) > h.C.R - .1) throw new InvalidDataException($"{h.C.Name}: the radius must be larger than the strips outside the edge ({Math.Max(wm.Sum(x => x.W), ws.Sum(x => x.W)):0.##} m).");
                int left = -(d * k); var cur = l; for (int q = 0; q < wm.Count; q++)
                {
                    if (wm[q].W + ws[q].W < 1e-6 && wm[q].Step == 0 && ws[q].Step == 0) continue; double st0 = wm[q].Step, st1 = ws[q].Step; double F(int i) => i <= h.Arc ? h.W[i] : 1; if (st0 != 0 || st1 != 0) { var up = cur.Select((p, i) => p with { Z = p.Z + st0 + (st1 - st0) * F(i) }).ToList(); hard.Strip(cur, up); cur = up; }
                    var next = new List<Pt3>(); for (int i = 0; i < cur.Count; i++) { double f = F(i), w = wm[q].W + (ws[q].W - wm[q].W) * f, z = wm[q].Dz + (ws[q].Dz - wm[q].Dz) * f; Pt dir; if (i <= h.Arc) { dir = h.Centre - l[i].P(); dir *= 1 / dir.Len(); } else { var a = sa.At(h.T + (tEnd - h.T) * (i - h.Arc) / (l.Count - 1 - h.Arc)); dir = Pt.Polar(a.H - Math.PI / 2, k); } next.Add(new(cur[i].X + dir.X * w, cur[i].Y + dir.Y * w, cur[i].Z + z)); }
                    hard.Strip(cur, next); List<Pt3> Down(List<Pt3> v) => v.Select((p, i) => p with { Z = p.Z - (wm[q].Deep + (ws[q].Deep - wm[q].Deep) * F(i)) }).ToList(); under.Strip(Down(cur), Down(next)); cur = next;
                }
                var ret = h.C with { Outer = cur }; rets.Add(ret); lines.Add(l); if (!ReferenceEquals(cur, l)) lines.Add(cur);
                if (ground != null)
                {
                    var sec = E(rm, pm, h.S, on, j.EdgeMain).Section; try { var g = Grader.Run(new PolyEnt(cur.Select(p => new Vtx(p.X, p.Y, p.Z)).ToArray()), left > 0 ? GradeSide.Left : GradeSide.Right, new[] { new GradeStep(GradeTo.Surface, sec.CutSlope, sec.FillSlope) }, ground, false, Math.Max(1, step)); slope.Add(g.Mesh); rays.AddRange(g.Rays); foreach (var (x, _) in g.Ends) lines.Add(x); if (g.Missed > .01) notes.Add($"{h.C.Name}: along {g.Missed:0.0} m the slope does not reach the ground."); } catch (InvalidDataException x) { notes.Add($"{h.C.Name}: no side slope. {x.Message}"); }
                }
            }
            // pavement between the main road's edge, the two returns and the end section of the side road
            var L = rim[-1]; var Rr = rim[1]; // rows go by the distance from the main road's edge, as a part of the whole, so they never cross
            double[] Cum(List<Pt3> l) { var c = l.Select(p => { var (s, o) = am.Project(p.P()); return on * o - E(rm, pm, s, on, j.EdgeMain).In[^1].X; }).ToArray(); c[0] = 0; for (int i = 1; i < c.Length; i++) c[i] = Math.Max(c[i], c[i - 1] + 1e-9); return c.Select(x => x / c[^1]).ToArray(); } var cl = Cum(L); var cr = Cum(Rr); int nt = Math.Max(8, (int)Math.Ceiling(Math.Abs(tEnd - t0) / step)); var mids = Enumerable.Range(0, nt + 1).Select(i => { var t = t0 + (tEnd - t0) * i / nt; var p = sa.At(t).P; return new Pt3(p.X, p.Y, t); }).ToList(); var cm = Cum(mids);
            var us = cl.Concat(cr).Order().Aggregate(new List<double>(), (l, u) => { if (l.Count == 0 || u - l[^1] > 3e-4) l.Add(u); return l; }); us[^1] = 1; Pt3 On(List<Pt3> l, double[] c, double u) { double x = u; int i = Math.Clamp(Array.BinarySearch(c, x) is var b && b >= 0 ? b : ~b - 1, 0, c.Length - 2); double f = Math.Clamp((x - c[i]) / (c[i + 1] - c[i]), 0, 1); return Mix(l[i], l[i + 1], f); }
            int nu = us.Count - 1, nh = Math.Clamp((int)Math.Ceiling(Math.Max(L[0].P().Dist(mid.P()), Rr[0].P().Dist(mid.P())) / 1.5), 4, 40); double deepM = E(rm, pm, sm, on, j.EdgeMain).Deep, deepS = E(rs, ps, tEnd, 1, j.EdgeSide).Deep;
            var row0 = new Pt3[2 * nh + 1]; var row1 = new Pt3[2 * nh + 1]; for (int i = 0; i <= 2 * nh; i++) { double w = (i - nh) / (double)nh; int k = w < 0 ? -1 : 1; row0[i] = i == nh ? mid : Main(sE + Math.Abs(w) * (half[k].S - sE), on); var e = E(rs, ps, tEnd, k, j.EdgeSide).In; double x = Math.Abs(w) * e[^1].X; int q = Math.Clamp(e.FindIndex(p => p.X >= x - 1e-9), 1, Math.Max(1, e.Count - 1)); var z = e.Count == 1 ? e[0].Z : e[q].X - e[q - 1].X < 1e-9 ? e[q].Z : e[q - 1].Z + (e[q].Z - e[q - 1].Z) * (x - e[q - 1].X) / (e[q].X - e[q - 1].X); var p1 = sa.At(tEnd, k * x); row1[i] = new(p1.X, p1.Y, z); }
            Pt3[]? prev = null; for (int r = 0; r <= nu; r++)
            {
                double u = us[r], t = On(mids, cm, u).Z; Pt3 a = On(L, cl, u), b = On(Rr, cr, u); var m = sa.At(t).P; var mz = ps.ZAt(t)!.Value + gap * (1 - u) * (1 - u) * (1 + 2 * u); var c = new Pt3(m.X, m.Y, mz); var row = new Pt3[2 * nh + 1];
                for (int i = 0; i <= 2 * nh; i++) { double w = (i - nh) / (double)nh; Pt3 B(Pt3 l0, Pt3 c0, Pt3 r0) => w < 0 ? Mix(c0, l0, -w) : Mix(c0, r0, w); Pt3 p = B(a, c, b), d0 = B(row0[0], row0[nh], row0[^1]), d1 = B(row1[0], row1[nh], row1[^1]); row[i] = new(p.X + (1 - u) * (row0[i].X - d0.X) + u * (row1[i].X - d1.X), p.Y + (1 - u) * (row0[i].Y - d0.Y) + u * (row1[i].Y - d1.Y), p.Z + (1 - u) * (row0[i].Z - d0.Z) + u * (row1[i].Z - d1.Z)); }
                if (prev != null) { pave.Strip(prev, row, true); double q0 = deepM + (deepS - deepM) * us[r - 1], q1 = deepM + (deepS - deepM) * u; under.Strip(prev.Select(p => p with { Z = p.Z - q0 }).ToArray(), row.Select(p => p with { Z = p.Z - q1 }).ToArray()); } prev = row;
            }
            if (pave.Bad()) notes.Add("The pavement folds over itself; use a larger radius or less skew."); foreach (var h in half.Values) if (h.C.Steep > 12) notes.Add($"{h.C.Name}: the curb return reaches {h.C.Steep:0.0}%.");
        }
        var all = ends.Values.Append(ts).ToList(); double lo = legs.Any(l => l.Out < 0) ? all.Min() : Math.Min(ts, sa.Start), hi = legs.Any(l => l.Out > 0) ? all.Max() : Math.Max(ts, sa.End);
        return new(rets, om, new() { new(lo - (lo <= sa.Start ? 1 : 0), hi + (hi >= sa.End ? 1 : 0), 0) }, pave.Mesh(), hard.Mesh(), slope.Mesh(), under.Mesh(), rays, lines, notes, skew, sm, ts);
    }
    static Pt3 Mix(Pt3 a, Pt3 b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

    sealed class Net
    {
        readonly List<Pt3> v = new(); readonly List<int> t = new(); double plus, minus;
        public void Strip(IReadOnlyList<Pt3> a, IReadOnlyList<Pt3> b, bool watch = false) { int k = v.Count, n = a.Count; v.AddRange(a); v.AddRange(b); for (int i = 0; i + 1 < n; i++) { Tri(k + i, k + i + 1, k + n + i + 1); Tri(k + i, k + n + i + 1, k + n + i); } void Tri(int p, int q, int r) { var w = (v[q].P() - v[p].P()).Cross(v[r].P() - v[p].P()); if (watch) { if (w > 0) plus += w / 2; else minus -= w / 2; } t.AddRange(w >= 0 ? new[] { p, q, r } : new[] { p, r, q }); } }
        /// <summary>True when more than 20 cm2 lies the other way round; starts counting again.</summary>
        public bool Bad() { bool b = Math.Min(plus, minus) > .002; plus = minus = 0; return b; }
        public void Add(MeshData m) { int k = v.Count; v.AddRange(m.V); t.AddRange(m.T.Select(i => i + k)); }
        public MeshData Mesh() => new(v.ToArray(), t.ToArray());
    }
    /// <summary>One mesh with shared corners and without upright faces.</summary>
    public static MeshData Join(IEnumerable<MeshData> all)
    {
        var id = new Dictionary<(long, long), int>(); var v = new List<Pt3>(); var t = new List<int>(); Pt? o = null; foreach (var m in all) { int Id(int i) { var p = m.V[i]; o ??= p.P(); long x = (long)Math.Floor((p.X - o.Value.X) / 1e-3), y = (long)Math.Floor((p.Y - o.Value.Y) / 1e-3); for (long a = x - 1; a <= x + 1; a++) for (long b = y - 1; b <= y + 1; b++) if (id.TryGetValue((a, b), out var k) && v[k].P().Dist(p.P()) < 1e-3) return k; id[(x, y)] = v.Count; v.Add(p); return v.Count - 1; } for (int i = 0; i < m.T.Length; i += 3) { int a = Id(m.T[i]), b = Id(m.T[i + 1]), c = Id(m.T[i + 2]); if (a == b || b == c || a == c) continue; var w = (v[b].P() - v[a].P()).Cross(v[c].P() - v[a].P()); if (Math.Abs(w) < 1e-9) continue; t.AddRange(w > 0 ? new[] { a, b, c } : new[] { a, c, b }); } } return new(v.ToArray(), t.ToArray());
    }
    /// <summary>Earthwork under the intersection: to the underside of the pavement and to the side slopes.</summary>
    public static (double Cut, double Fill, double Pave) Volumes(JunctionResult r, Surface ground)
    {
        double cut = 0, fill = 0; foreach (var m in new[] { Join(new[] { r.Under }), Join(new[] { r.Slopes }) }) if (m.T.Length > 0) { var v = Terrain.Between(ground, new(m.V, m.T)); cut += v.Cut; fill += v.Fill; } return (Math.Max(0, cut) + 0.0, Math.Max(0, fill) + 0.0, new Surface(r.Pave.V, r.Pave.T).Stats().Area2D);
    }

    /// <summary>Side road's profile changed so that it follows the main road's crossfall and then returns to its own line within the given length.</summary>
    public static Pvi[] Tie(Junction j, Road rm, Road rs, double length, double curve)
    {
        Alignment am = new(rm.Pis, rm.Start), sa = new(rs.Pis, rs.Start); Profile pm = new(rm.Pvis), ps = new(rs.Pvis); if (!ps.Valid) throw new InvalidDataException($"{rs.Name} needs a design profile."); var (sm, ts, legs) = Find(rm, rs, am, sa, pm, j.At, j.EdgeMain); if (!(length > 0)) throw new InvalidDataException("The length must be positive.");
        var add = new List<Pvi>(); double lo = ts, hi = ts; foreach (var leg in legs)
        {
            double Off(double t) { var (s, o) = am.Project(sa.At(t).P); return leg.On * o - E(rm, pm, s, leg.On, j.EdgeMain).In[^1].X; } double a = ts, b = leg.Out > 0 ? Math.Min(ts + 200, sa.End) : Math.Max(ts - 200, sa.Start); for (int i = 0; i < 60; i++) { var m = (a + b) / 2; if (Off(m) < 0) a = m; else b = m; } var ze = E(rm, pm, am.Project(sa.At(a).P).S, leg.On, j.EdgeMain).In[^1].Z;
            var end = a + leg.Out * length; bool past = leg.Out > 0 ? end >= Math.Min(sa.End, ps.End) - 1 : end <= Math.Max(sa.Start, ps.Start) + 1; if (past) throw new InvalidDataException($"The side road is shorter than that length at {Geo.Sta(a)}."); add.Add(new(a, ze)); add.Add(new(end, ps.ZAt(end)!.Value, curve)); if (leg.Out > 0) hi = end; else lo = end;
        }
        add.Add(new(ts, pm.ZAt(sm)!.Value)); if (legs.Count == 1) { if (legs[0].Out > 0) lo = Math.Min(lo, sa.Start); else hi = Math.Max(hi, sa.End); }
        var keep = ps.V.Where(v => v.S < lo - 1e-6 || v.S > hi + 1e-6).ToList(); var r = keep.Concat(add).OrderBy(v => v.S).ToArray(); if (new Profile(r) is { Valid: false }) { r = r.Select(v => add.Contains(v) ? v with { L = 0 } : v).ToArray(); if (new Profile(r) is { Valid: false } p) throw new InvalidDataException(string.Join(" ", p.Errors) + " Use a shorter length."); } return r;
    }
}
