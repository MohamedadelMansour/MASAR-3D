namespace Masar.Core;

/// <summary>Editing operations on whole objects. They return new objects and never change the drawing themselves.</summary>
public static class Shapes
{
    // ---- fillet and chamfer ----
    /// <summary>A straight side of a line or polyline: ends and index of the segment.</summary>
    sealed record Side(Entity E, int I, Vtx A, Vtx B);
    static bool Soft(PolyEnt p, int i) => p.Soft != null && Array.BinarySearch(p.Soft, i) >= 0;
    static Side? Pick(Entity e, Pt at)
    {
        if (e is LineEnt l) return l.A.P().Dist(l.B.P()) > 1e-9 ? new(e, 0, l.A, l.B) : null; if (e is not PolyEnt p) return null; int n = p.V.Length, best = -1; var d = double.MaxValue;
        for (int i = 0; i < n - (p.Closed ? 0 : 1); i++) { var x = Geo.SegDist(at, p.V[i].P(), p.V[(i + 1) % n].P()); if (x < d) { d = x; best = i; } }
        return best < 0 || Soft(p, best) || Soft(p, (best + 1) % n) ? null : new(e, best, p.V[best], p.V[(best + 1) % n]);
    }
    /// <summary>What replaces a corner: the two new ends and the points of the curve between them.</summary>
    sealed record Corner(Pt T1, Pt T2, Pt[] Mid, ArcEnt? Arc);
    static Corner Make(Pt x, Pt far1, Pt far2, double? radius, double d1, double d2)
    {
        double l1 = far1.Dist(x), l2 = far2.Dist(x); if (l1 < 1e-9 || l2 < 1e-9) throw new InvalidDataException("One of the sides has no length left."); Pt u = (far1 - x) * (1 / l1), v = (far2 - x) * (1 / l2);
        if (radius is not { } r) { if (d1 > l1 + 1e-9 || d2 > l2 + 1e-9) throw new InvalidDataException("The chamfer distance is longer than the side."); return new(x + u * d1, x + v * d2, Array.Empty<Pt>(), null); }
        if (r == 0) return new(x, x, Array.Empty<Pt>(), null); var phi = Math.Acos(Math.Clamp(u.Dot(v), -1, 1)); var t = r / Math.Tan(phi / 2); if (t > l1 + 1e-9 || t > l2 + 1e-9) throw new InvalidDataException(FormattableString.Invariant($"Radius {r:0.###} is too large here; the largest that fits is {Math.Min(l1, l2) * Math.Tan(phi / 2):0.###}."));
        var b = u + v; b *= 1 / b.Len(); Pt c = x + b * (r / Math.Sin(phi / 2)), p = x + u * t, q = x + v * t; var arc = ArcEnt.Through(p, c - b * r, q)!; var path = arc.Path(Math.Min(r * .0005, .001)); if (path[0].Dist(p) > path[^1].Dist(p)) path = path.Reverse().ToList(); return new(p, q, path.Skip(1).Take(path.Count - 2).ToArray(), arc);
    }
    static double? Zat(Vtx a, Vtx b, Pt p) { if (a.Z is not { } z || b.Z is not { } w) return null; var l = a.P().Dist(b.P()); return z == w || l == 0 ? z : z + (w - z) * (p - a.P()).Dot(b.P() - a.P()) / (l * l); }
    /// <summary>Joins two picked sides with an arc (radius) or a cut (distances d1, d2). Result: what to remove and what to add.</summary>
    public static (Entity[] Gone, Entity[] Made) Join2(Entity a, Pt pa, Entity b, Pt pb, double? radius, double d1 = 0, double d2 = 0)
    {
        if (Pick(a, pa) is not { } s || Pick(b, pb) is not { } t) throw new InvalidDataException("Pick lines or straight sides of polylines.");
        if (ReferenceEquals(a, b))
        {
            if (a is not PolyEnt p) throw new InvalidDataException("Pick two different sides."); int n = p.V.Length; bool swap; if (t.I == (s.I + 1) % n && (p.Closed || s.I + 1 < n)) swap = false; else if (s.I == (t.I + 1) % n && (p.Closed || t.I + 1 < n)) swap = true; else throw new InvalidDataException("Pick two sides that share a corner.");
            return (new[] { a }, new Entity[] { swap ? At(p, (t.I + 1) % n, radius, d2, d1) : At(p, (s.I + 1) % n, radius, d1, d2) });
        }
        if (Geo.Intersect(s.A.P(), s.B.P(), t.A.P(), t.B.P(), false) is not { } x) throw new InvalidDataException("The two sides are parallel.");
        // the picked part of each side is kept
        bool KeepA(Side q, Pt at) { Pt o = q.A.P(), d = q.B.P() - o; double l = d.Dot(d), k = (at - o).Dot(d) / l, c = (x - o).Dot(d) / l; return Math.Abs(k - c) < 1e-9 ? c > .5 : k < c; }
        bool k1 = KeepA(s, pa), k2 = KeepA(t, pb); Vtx f1 = k1 ? s.A : s.B, f2 = k2 ? t.A : t.B; if (((k1 ? s.B : s.A).P() - f1.P()).Dot(x - f1.P()) <= 0 || ((k2 ? t.B : t.A).P() - f2.P()).Dot(x - f2.P()) <= 0) throw new InvalidDataException("The picked parts do not meet; pick closer to the corner.");
        var c = Make(x, f1.P(), f2.P(), radius, d1, d2); Vtx v1 = Vtx.Of(c.T1, Zat(s.A, s.B, c.T1)), v2 = Vtx.Of(c.T2, Zat(t.A, t.B, c.T2));
        if (a is LineEnt la && b is LineEnt lb)
        {
            var r = new List<Entity>(); if (c.T1.Dist(f1.P()) > 1e-9) r.Add(k1 ? la with { B = v1 } : la with { A = v1 }); if (c.T2.Dist(f2.P()) > 1e-9) r.Add(k2 ? lb with { B = v2 } : lb with { A = v2 });
            if (c.Arc is { } arc) r.Add(arc with { Layer = a.Layer, Color = a.Color }); else if (c.T1.Dist(c.T2) > 1e-9) r.Add(new LineEnt(v1, v2) { Layer = a.Layer, Color = a.Color }); return (new[] { a, b }, r.ToArray());
        }
        // with a polyline the result is one polyline
        List<(Vtx V, bool S)> Chain(Side q, bool keepA)
        {
            if (q.E is LineEnt) return new() { (keepA ? q.A : q.B, false) }; var p = (PolyEnt)q.E; if (p.Closed || (keepA ? q.I + 2 != p.V.Length : q.I != 0)) throw new InvalidDataException("Only the end side of an open polyline can be joined to another object.");
            var l = p.V.Select((v, i) => (v, Soft(p, i))).ToList(); if (!keepA) l.Reverse(); l.RemoveAt(l.Count - 1); return l;
        }
        var o = Chain(s, k1); o.Add((v1, false)); o.AddRange(c.Mid.Select(m => (Vtx.Of(m, v1.Z == v2.Z ? v1.Z : null), true))); if (c.T1.Dist(c.T2) > 1e-9) o.Add((v2, false)); var e = Chain(t, k2); e.Reverse(); o.AddRange(e);
        return (new[] { a, b }, new Entity[] { Poly(o, false) with { Layer = a.Layer, Color = a.Color } });
    }
    static PolyEnt Poly(List<(Vtx V, bool S)> o, bool closed)
    {
        for (int i = o.Count - 1; i > 0; i--) if (o[i].V.P().Dist(o[i - 1].V.P()) < 1e-9) { if (!o[i].S) o[i - 1] = (o[i - 1].V, false); o.RemoveAt(i); }
        var s = Enumerable.Range(0, o.Count).Where(i => o[i].S).ToArray(); return new(o.Select(x => x.V).ToArray(), closed) { Soft = s.Length == 0 ? null : s };
    }
    static PolyEnt At(PolyEnt p, int i, double? radius, double d1, double d2)
    {
        int n = p.V.Length; Vtx a = p.V[(i - 1 + n) % n], x = p.V[i], b = p.V[(i + 1) % n]; var c = Make(x.P(), a.P(), b.P(), radius, d1, d2); var z = a.Z == x.Z && b.Z == x.Z;
        var o = p.V.Select((v, k) => (V: v, S: Soft(p, k))).ToList(); o.RemoveAt(i); o.InsertRange(i, c.Mid.Select(m => (Vtx.Of(m, z ? x.Z : null), true)).Prepend((Vtx.Of(c.T1, Zat(a, x, c.T1)), false)).Append((Vtx.Of(c.T2, Zat(x, b, c.T2)), false)));
        return Poly(o, p.Closed) with { Layer = p.Layer, Color = p.Color, Role = p.Role };
    }
    /// <summary>Every sharp corner of a polyline that has room; returns how many were done and how many were left.</summary>
    public static (PolyEnt E, int Done, int Left) Corners(PolyEnt p, double? radius, double d1 = 0, double d2 = 0)
    {
        int done = 0, left = 0; var n0 = p.V.Length;
        for (int i = p.Closed ? n0 - 1 : n0 - 2; i >= (p.Closed ? 0 : 1); i--)
        {
            int n = p.V.Length; if (Soft(p, i) || Soft(p, (i + 1) % n) || Soft(p, (i - 1 + n) % n)) continue; Pt u = p.V[i].P() - p.V[(i - 1 + n) % n].P(), v = p.V[(i + 1) % n].P() - p.V[i].P(); if (Math.Abs(u.Cross(v)) < 1e-9 * u.Len() * v.Len()) continue;
            try { p = At(p, i, radius, d1, d2); done++; } catch (InvalidDataException) { left++; }
        }
        return (p, done, left);
    }

    // ---- stretch, break, join ----
    /// <summary>Moves the ends that lie in the area; objects wholly inside move as they are. Null = nothing of it is inside.</summary>
    public static Entity? Stretch(Entity e, IReadOnlyList<Pt> area, Pt by)
    {
        var m = Xf.Move(by); if (Area.Inside(e, area)) return e.Apply(m); bool In(Vtx v) => Geo.Inside(v.P(), area);
        switch (e)
        {
            case LineEnt l: return In(l.A) || In(l.B) ? l with { A = In(l.A) ? m.Do(l.A) : l.A, B = In(l.B) ? m.Do(l.B) : l.B } : null;
            case PolyEnt p:
                {
                    // points of an arc move only when both of its ends do; an arc with one end moved becomes straight pieces
                    if (!p.V.Any(In)) return null; var mv = p.V.Select(In).ToArray(); var soft = p.Soft?.ToHashSet(); int n = p.V.Length;
                    if (soft != null) for (int i = 0; i < n; i++) if (!soft.Contains(i)) { int j = i + 1; while (j < n && soft.Contains(j)) j++; if (j == i + 1 || j >= n && !p.Closed) continue; bool both = mv[i] && mv[j % n], none = !mv[i] && !mv[j % n]; if (both || none) for (int k = i + 1; k < j; k++) mv[k] = both; else for (int k = i + 1; k < j; k++) { soft.Remove(k); } }
                    return mv.Any(x => x) ? p with { V = p.V.Select((v, i) => mv[i] ? m.Do(v) : v).ToArray(), Soft = soft is { Count: > 0 } ? soft.OrderBy(x => x).ToArray() : null } : null;
                }
            case SplineEnt s: return s.V.Any(In) ? s with { V = s.V.Select(v => In(v) ? m.Do(v) : v).ToArray() } : null;
            case ArcEnt a: { bool p = Geo.Inside(a.P0(), area), q = Geo.Inside(a.P1(), area); if (p && q) return a.Apply(m); if (!p && !q) return null; Pt s = a.P0() + (p ? by : new Pt(0, 0)), t = a.P1() + (q ? by : new Pt(0, 0)); var ch = t - s; if (ch.Len() < 1e-9) return null; var k = Math.Tan(a.Sweep / 4); return ArcEnt.Through(s, (s + t) * .5 + new Pt(ch.Y, -ch.X) * (k / 2), t) is { } r ? r with { Layer = a.Layer, Color = a.Color, C = Vtx.Of(r.C.P(), a.C.Z) } : null; }
            case CircleEnt c: return In(c.C) ? c.Apply(m) : null;
            case DimEnt d: { var g = d.Grips(); if (!g.Any(In)) return null; Entity r = d; for (int i = 0; i < g.Count; i++) if (In(g[i])) r = r.MoveGrip(i, m.Do(g[i])); return r; }
            case HatchEnt h: return h.Loops.Any(l => l.Any(q => Geo.Inside(q, area))) ? h with { Loops = h.Loops.Select(l => l.Select(q => Geo.Inside(q, area) ? q + by : q).ToArray()).ToArray() } : null;
            default: return e.Grips().Count > 0 && In(e.Grips()[0]) ? e.Apply(m) : null;
        }
    }
    /// <summary>Takes away the part from a to b (the same point twice only splits). Circles lose the part counter-clockwise from a to b.</summary>
    public static List<Entity> Break(Entity e, Pt a, Pt b)
    {
        bool same = a.Dist(b) < 1e-9;
        switch (e)
        {
            case CircleEnt c: { if (same) throw new InvalidDataException("A circle needs two different points."); double s = (b - c.C.P()).Angle(), t = (a - c.C.P()).Angle(); return new() { new ArcEnt(c.C, c.R, Geo.Norm(s), Geo.Norm(t - s)) { Layer = c.Layer, Color = c.Color } }; }
            case ArcEnt r:
                {
                    double On(Pt p) { var x = Geo.Norm((p - r.C.P()).Angle() - r.Start); return x <= r.Sweep ? x : x - r.Sweep < 2 * Math.PI - x ? r.Sweep : 0; } double s = Math.Min(On(a), On(b)), t = Math.Max(On(a), On(b)); var o = new List<Entity>();
                    if (s * r.R > 1e-6) o.Add(r with { Sweep = s }); if ((r.Sweep - t) * r.R > 1e-6) o.Add(r with { Start = Geo.Norm(r.Start + t), Sweep = r.Sweep - t }); return o;
                }
            case PolyEnt { Closed: true } p:
                {
                    var path = p.Path(0); double s = Modify.Along(path, a), t = Modify.Along(path, b), len = p.Length(); var open = p with { Closed = false, Role = PolyRole.None, V = p.V.Append(p.V[0]).ToArray() }; if (same || s > t) { var r = new List<Entity>(); var one = same ? Turn(open, s, len) : Modify.Piece(open, open.V, t, s); if (one != null) r.Add(one); return r; }
                    var q = Turn(open, t, len); return Modify.Piece(q, q.V, 0, len - (t - s)) is { } k ? new() { k } : new();
                }
            case LineEnt or PolyEnt:
                {
                    var path = e.Path(0); double s = Modify.Along(path, a), t = Modify.Along(path, b), len = 0; if (s > t) (s, t) = (t, s); for (int i = 0; i + 1 < path.Count; i++) len += path[i].Dist(path[i + 1]); var v = e is LineEnt l ? new[] { l.A, l.B } : ((PolyEnt)e).V;
                    return new[] { Modify.Piece(e, v, 0, s), Modify.Piece(e, v, t, len) }.OfType<Entity>().ToList();
                }
            default: throw new InvalidDataException("Only lines, polylines, arcs and circles can be broken.");
        }
    }
    /// <summary>The same closed run, opened at distance s.</summary>
    static PolyEnt Turn(PolyEnt open, double s, double len)
    {
        PolyEnt? a = (PolyEnt?)Modify.Piece(open, open.V, s, len), b = (PolyEnt?)Modify.Piece(open, open.V, 0, s); if (a == null || b == null) return (a ?? b)!; var o = a.V.Select((v, i) => (v, Soft(a, i))).ToList(); o.AddRange(b.V.Select((v, i) => (v, Soft(b, i))).Skip(1)); return Poly(o, false) with { Layer = open.Layer, Color = open.Color };
    }
    /// <summary>Chains lines, arcs and open polylines whose ends touch within tol. Lines on one straight line become one line, gaps included.</summary>
    public static (List<Entity> Gone, List<Entity> Made) Join(IEnumerable<Entity> src, double tol = 1e-3)
    {
        var all = src.Where(e => e is LineEnt or ArcEnt or PolyEnt { Closed: false }).ToList(); if (all.Count < 2) return (new(), new());
        if (all.All(e => e is LineEnt) && all.OfType<LineEnt>().ToList() is var ln && ln.MaxBy(l => l.A.P().Dist(l.B.P())) is { } big)
        {
            Pt o = big.A.P(), d = big.B.P() - o; if (d.Len() > 1e-9) { d *= 1 / d.Len(); if (ln.All(l => Math.Abs(d.Cross(l.A.P() - o)) < tol && Math.Abs(d.Cross(l.B.P() - o)) < tol)) { var v = ln.SelectMany(l => new[] { l.A, l.B }).OrderBy(q => (q.P() - o).Dot(d)).ToList(); return (all, new() { ln[0] with { A = v[0], B = v[^1] } }); } }
        }
        List<(Vtx V, bool S)> Run(Entity e) { if (e is LineEnt l) return new() { (l.A, false), (l.B, false) }; if (e is PolyEnt p) return p.V.Select((v, i) => (v, Soft(p, i))).ToList(); var a = (ArcEnt)e; var q = a.Path(Math.Min(a.R * .0005, .001)); return q.Select((v, i) => (Vtx.Of(v, a.C.Z), i > 0 && i < q.Count - 1)).ToList(); }
        var gone = new List<Entity>(); var made = new List<Entity>(); var left = all.Select(e => (E: e, R: Run(e))).ToList();
        while (left.Count > 0)
        {
            var (first, run) = left[0]; left.RemoveAt(0); var used = new List<Entity> { first }; bool more = true;
            while (more)
            {
                more = false; if (run.Count > 2 && run[0].V.P().Dist(run[^1].V.P()) <= tol) break;
                for (int i = 0; i < left.Count; i++)
                {
                    var r = left[i].R; Pt s = run[0].V.P(), t = run[^1].V.P(), a = r[0].V.P(), b = r[^1].V.P(); bool end = t.Dist(a) <= tol || t.Dist(b) <= tol; if (!end && s.Dist(a) > tol && s.Dist(b) > tol) continue; if (!end) run.Reverse(); if ((end ? t : s).Dist(a) > tol) r.Reverse();
                    run.AddRange(r.Skip(1)); used.Add(left[i].E); left.RemoveAt(i); more = true; break;
                }
            }
            if (used.Count < 2) continue; bool closed = run.Count > 3 && run[0].V.P().Dist(run[^1].V.P()) <= tol; if (closed) run.RemoveAt(run.Count - 1); gone.AddRange(used); made.Add(Poly(run, closed) with { Layer = first.Layer, Color = first.Color, Role = used.All(e => e is PolyEnt { Role: PolyRole.Breakline }) ? PolyRole.Breakline : PolyRole.None });
        }
        return (gone, made);
    }

    public static PolyEnt Reverse(PolyEnt p) { var n = p.V.Length; return p with { V = p.V.Reverse().ToArray(), Soft = p.Soft?.Select(i => n - 1 - i).OrderBy(i => i).ToArray() }; }
    public static PolyEnt Insert(PolyEnt p, int after, Vtx v) { var o = p.V.Select((x, i) => (x, Soft(p, i))).ToList(); o.Insert(after + 1, (v, false)); var s = Enumerable.Range(0, o.Count).Where(i => o[i].Item2).ToArray(); return p with { V = o.Select(x => x.x).ToArray(), Soft = s.Length == 0 ? null : s }; }
    public static PolyEnt Remove(PolyEnt p, int k) { var s = p.Soft?.Where(i => i != k).Select(i => i > k ? i - 1 : i).ToArray(); return p with { V = p.V.Where((_, i) => i != k).ToArray(), Soft = s is { Length: > 0 } ? s : null }; }

    /// <summary>One step apart: blocks into their pieces, dimensions and paragraphs into lines and texts, polylines into lines and arcs. Null = already simple.</summary>
    public static List<Entity>? Explode(Entity e)
    {
        switch (e)
        {
            case Compound c: return c.Parts().ToList();
            case HatchEnt { Gap: > 0 } h: return h.Lines().Take(200000).Select(l => (Entity)new LineEnt(Vtx.Of(l.A), Vtx.Of(l.B)) { Layer = h.Layer, Color = h.Color }).ToList();
            case SplineEnt s: return new() { new PolyEnt(s.Path(.001).Select(p => Vtx.Of(p)).ToArray()) { Layer = s.Layer, Color = s.Color } };
            case PolyEnt p:
                {
                    var r = new List<Entity>(); int n = p.V.Length; var b = p.Soft == null || p.V.Any(v => v.Z != p.V[0].Z) ? p.V.Select(v => (new Pt3(v.X, v.Y, 0), 0.0)).ToList() : DwgSave.Arcs(p.V.Select(v => new Pt3(v.X, v.Y, 0)).ToList(), p.Soft, p.Closed).ToList(); bool flat = b.Count != n; var z = p.V[0].Z;
                    for (int i = 0; i < b.Count - (p.Closed ? 0 : 1); i++)
                    {
                        Pt s = b[i].Item1.P(), t = b[(i + 1) % b.Count].Item1.P(); if (s.Dist(t) < 1e-12) continue; Entity x;
                        if (b[i].Item2 != 0) { var ch = t - s; var a = ArcEnt.Through(s, (s + t) * .5 + new Pt(ch.Y, -ch.X) * (b[i].Item2 / 2), t); if (a == null) continue; x = a with { C = Vtx.Of(a.C.P(), z) }; } else x = flat ? new LineEnt(Vtx.Of(s, z), Vtx.Of(t, z)) : new LineEnt(p.V[i], p.V[(i + 1) % n]);
                        r.Add(x with { Layer = p.Layer, Color = p.Color });
                    }
                    return r;
                }
            default: return null;
        }
    }

    // ---- overkill ----
    /// <summary>Finds duplicates, zero-length objects and lines lying over each other. Nothing is dropped unless the same geometry, layer and colour remains.</summary>
    public static (HashSet<Entity> Gone, List<Entity> Made, int Same, int Empty, int Merged) Overkill(IReadOnlyList<Entity> src, double tol = 1e-6)
    {
        var gone = new HashSet<Entity>(ReferenceEqualityComparer.Instance); int same = 0, empty = 0, merged = 0; string N(double v) => (Math.Round(v / tol) + 0.0).ToString("R", Geo.Inv); string V(Vtx v) => $"{N(v.X)},{N(v.Y)},{(v.Z is { } z ? N(z) : "-")}"; string A(double a) => Math.Round(Geo.Norm(a) * 1e8).ToString("R", Geo.Inv); string Least(IEnumerable<string> s) => s.Min(StringComparer.Ordinal)!;
        string? Key(Entity e) => e switch
        {
            LineEnt l => "L" + Least(new[] { V(l.A) + ";" + V(l.B), V(l.B) + ";" + V(l.A) }), CircleEnt c => "C" + V(c.C) + N(c.R), ArcEnt a => $"A{V(a.C)};{N(a.R)};{A(a.Start)};{A(a.Sweep)}", PointEnt p => "P" + V(p.P), TextEnt t => $"T{V(t.P)};{N(t.H)};{A(t.Angle)};{t.Font};{t.Wf:R};{t.Text}", MTextEnt m => $"M{V(m.P)};{N(m.H)};{A(m.Angle)};{N(m.Width)};{m.Text}",
            InsertEnt i => $"I{i.Block};{V(i.P)};{N(i.S)};{A(i.Angle)};{i.Flip}", PolyEnt p => "Y" + p.Role + p.Closed + PolyKey(p), _ => null
        };
        string PolyKey(PolyEnt p)
        {
            var v = p.V.Select(V).ToArray(); int n = v.Length; if (!p.Closed) return Least(new[] { string.Join(";", v), string.Join(";", v.Reverse()) }); var m = Least(v);
            return Least(Enumerable.Range(0, n).Where(i => v[i] == m).Take(8).SelectMany(i => new[] { string.Join(";", Enumerable.Range(0, n).Select(k => v[(i + k) % n])), string.Join(";", Enumerable.Range(0, n).Select(k => v[(i - k + n) % n])) }));
        }
        var seen = new HashSet<string>(); foreach (var e in src)
        {
            if (e is LineEnt l && l.A.P().Dist(l.B.P()) <= tol && (l.A.Z ?? 0) == (l.B.Z ?? 0) || e is PolyEnt p && p.V.All(q => q.P().Dist(p.V[0].P()) <= tol && q.Z == p.V[0].Z)) { gone.Add(e); empty++; continue; } if (Key(e) is { } k && !seen.Add($"{k}|{e.Layer}|{e.Color}")) { gone.Add(e); same++; }
        }
        var made = new List<Entity>();
        foreach (var g in src.OfType<LineEnt>().Where(l => !gone.Contains(l) && l.A.Z == l.B.Z).GroupBy(l => (l.Layer, l.Color, l.A.Z)))
        {
            double Dir(LineEnt l) { var a = Geo.Norm((l.B.P() - l.A.P()).Angle() + 1e-7) % Math.PI; return a; } var s = g.Select(l => (L: l, A: Dir(l), Src: new List<LineEnt> { l })).OrderBy(x => x.A).ToList();
            for (int i = 0; i < s.Count; i++) for (int j = i + 1; j < s.Count && s[j].A - s[i].A < 1e-6; j++)
            {
                Pt o = s[i].L.A.P(), d = s[i].L.B.P() - o; var len = d.Len(); d *= 1 / len; Pt a = s[j].L.A.P() - o, b = s[j].L.B.P() - o; if (Math.Abs(d.Cross(a)) > tol || Math.Abs(d.Cross(b)) > tol) continue; double u = a.Dot(d), w = b.Dot(d), lo = Math.Min(u, w), hi = Math.Max(u, w); if (lo > len + tol || hi < -tol) continue;
                Vtx p = lo < 0 ? u < w ? s[j].L.A : s[j].L.B : s[i].L.A, q = hi > len ? u < w ? s[j].L.B : s[j].L.A : s[i].L.B; s[i].Src.AddRange(s[j].Src); s[i] = (s[i].L with { A = p, B = q }, s[i].A, s[i].Src); s.RemoveAt(j); j = i; // a longer line may now reach others
            }
            foreach (var x in s.Where(x => x.Src.Count > 1)) { foreach (var l in x.Src) gone.Add(l); made.Add(x.L); merged += x.Src.Count - 1; }
        }
        return (gone, made, same, empty, merged);
    }

    // ---- closed area around a point ----
    /// <summary>Grid over many segments that gives the few that can lie near a place.</summary>
    sealed class Near
    {
        readonly List<int>?[] cells; readonly int nx, ny; readonly double x0, y0; readonly int[] seen; int turn; readonly List<int> got = new(); public readonly double Cell;
        public Near((Pt A, Pt B)[] s)
        {
            x0 = s.Min(q => Math.Min(q.A.X, q.B.X)); y0 = s.Min(q => Math.Min(q.A.Y, q.B.Y)); double w = s.Max(q => Math.Max(q.A.X, q.B.X)) - x0, h = s.Max(q => Math.Max(q.A.Y, q.B.Y)) - y0; Cell = Math.Max(Math.Max(w, h) / Math.Clamp(Math.Sqrt(s.Length), 1, 1000), 1e-3); nx = (int)(w / Cell) + 1; ny = (int)(h / Cell) + 1; cells = new List<int>?[nx * ny]; seen = new int[s.Length];
            for (int i = 0; i < s.Length; i++)
            {
                var (a, b) = s[i].A.Y <= s[i].B.Y ? s[i] : (s[i].B, s[i].A); int r1 = Row(b.Y); for (int r = Row(a.Y); r <= r1; r++)
                {
                    double X(double y) => b.Y - a.Y < 1e-12 ? a.X : a.X + (b.X - a.X) * Math.Clamp((y - a.Y) / (b.Y - a.Y), 0, 1); double p = X(y0 + r * Cell), q = b.Y - a.Y < 1e-12 ? b.X : X(y0 + (r + 1) * Cell); if (p > q) (p, q) = (q, p); int c1 = Col(q + 1e-9); for (int c = Col(p - 1e-9); c <= c1; c++) (cells[r * nx + c] ??= new()).Add(i);
                }
            }
        }
        int Col(double x) => Math.Clamp((int)Math.Floor((x - x0) / Cell), 0, nx - 1); int Row(double y) => Math.Clamp((int)Math.Floor((y - y0) / Cell), 0, ny - 1);
        public List<int> At(Pt a, Pt b, double t)
        {
            got.Clear(); turn++; int c1 = Col(Math.Max(a.X, b.X) + t), r1 = Row(Math.Max(a.Y, b.Y) + t); for (int r = Row(Math.Min(a.Y, b.Y) - t); r <= r1; r++) for (int c = Col(Math.Min(a.X, b.X) - t); c <= c1; c++) if (cells[r * nx + c] is { } l) foreach (int i in l) if (seen[i] != turn) { seen[i] = turn; got.Add(i); } got.Sort(); return got;
        }
    }
    /// <summary>Smallest closed outline around p formed by the segments, which may cross and overrun. Null when the area is open (gaps larger than tol).</summary>
    public static Pt[]? Around(IEnumerable<(Pt A, Pt B)> segments, Pt p, double tol = 1e-4)
    {
        var s = segments.Select(q => (A: q.A - p, B: q.B - p)).Where(q => q.A.Dist(q.B) > tol).ToArray(); var o = new Pt(0, 0); if (s.Length == 0) return null; var near = new Near(s);
        var hits = new List<(double X, int I)>(); for (int i = 0; i < s.Length; i++) { var (a, b) = s[i]; if (a.Y > 0 == b.Y > 0) continue; var x = a.X + (b.X - a.X) * (0 - a.Y) / (b.Y - a.Y); if (x > tol) hits.Add((x, i)); }
        var done = new HashSet<int>();
        foreach (var (x, i) in hits.OrderBy(h => h.X))
        {
            if (done.Contains(i)) continue; var r = Walk(new Pt(x, 0), i); if (r == null) return null; var (loop, used) = r.Value; double area = 0; for (int k = 0; k < loop.Count; k++) area += loop[k].Cross(loop[(k + 1) % loop.Count]);
            if (loop.Count > 2 && area > 0 && Geo.Inside(o, loop)) return loop.Select(q => q + p).ToArray(); done.UnionWith(used); // the outside of an island: look further
        }
        return null;
        (List<Pt>, HashSet<int>)? Walk(Pt start, int seg)
        {
            var loop = new List<Pt>(); var used = new HashSet<int> { seg }; var cur = start; var end = s[seg].B.Y > s[seg].A.Y ? s[seg].B : s[seg].A; var dir0 = end - start; int s0 = seg;
            for (int step = 0; step < 20000; step++)
            {
                // the next place on this segment where another one meets it
                var len = cur.Dist(end); var d = (end - cur) * (1 / len); double best = len;
                for (double u = 0; u < best; u += near.Cell) foreach (int k in near.At(cur + d * u, cur + d * Math.Min(u + near.Cell, len), 2 * tol))
                {
                    if (k == seg) continue; Pt a = s[k].A - cur, b = s[k].B - cur; double ca = d.Cross(a), cb = d.Cross(b); if (ca > tol && cb > tol || ca < -tol && cb < -tol) continue; double da = a.Dot(d), db = b.Dot(d); if (Math.Max(da, db) < tol || Math.Min(da, db) > best) continue;
                    if (Math.Abs(ca) <= tol && da > tol && da < best) best = da; if (Math.Abs(cb) <= tol && db > tol && db < best) best = db; if (Math.Abs(ca) > tol && Math.Abs(cb) > tol) { var t = da + (db - da) * ca / (ca - cb); if (t > tol && t < best) best = t; }
                }
                var node = cur + d * best; if (step > 0 && seg == s0 && dir0.Dot(d) > 0 && (start - cur).Dot(d) > -tol && (node - start).Dot(d) > -tol) return (Clean(loop), used); loop.Add(node);
                // leave by the first branch clockwise from the way we came
                var back = (d * -1).Angle(); double turn = double.MaxValue; int next = -1; Pt to = default;
                foreach (int k in near.At(node, node, 2 * tol)) { if (Geo.SegDist(node, s[k].A, s[k].B) > tol) continue; foreach (var e in new[] { s[k].A, s[k].B }) { if (e.Dist(node) <= tol * 2) continue; var t = Geo.Norm(back - (e - node).Angle()); if (t < 1e-6) t += 2 * Math.PI; if (t < turn - 1e-9) { turn = t; next = k; to = e; } } }
                if (next < 0) return null; cur = node; seg = next; end = to; used.Add(seg);
            }
            return null;
        }
        List<Pt> Clean(List<Pt> l)
        {
            for (bool go = true; go && l.Count > 2;) { go = false; for (int i = 0; i < l.Count && l.Count > 2; i++) { int n = l.Count; Pt a = l[(i - 1 + n) % n], b = l[i], c = l[(i + 1) % n]; if (a.Dist(b) <= tol) { l.RemoveAt(i); go = true; break; } if (a.Dist(c) <= tol * 2) { l.RemoveAt(i); l.RemoveAt(i % l.Count); go = true; break; } } } return l;
        }
    }
    /// <summary>Filled area: what lies inside an odd number of loops. Loops may touch, but not cross.</summary>
    public static double HatchArea(IReadOnlyList<Pt[]> loops)
    {
        // a corner or the middle of a side that is not on the other loop tells whether one is inside the other
        static bool In(Pt[] l, Pt[] m) { foreach (var p in l.Concat(l.Select((a, i) => (a + l[(i + 1) % l.Length]) * .5))) if (Enumerable.Range(0, m.Length).All(i => Geo.SegDist(p, m[i], m[(i + 1) % m.Length]) > 1e-6)) return Geo.Inside(p, m); return Geo.Area(l) < Geo.Area(m); }
        double s = 0; for (int i = 0; i < loops.Count; i++) { int n = 0; for (int k = 0; k < loops.Count; k++) if (k != i && In(loops[i], loops[k])) n++; s += Geo.Area(loops[i]) * (n % 2 == 0 ? 1 : -1); } return Math.Abs(s);
    }
    /// <summary>Closed objects inside an outline, as hatch islands.</summary>
    public static IEnumerable<Pt[]> Islands(Pt[] outline, IEnumerable<Entity> ents, double tol = 1e-3)
    {
        var box = Box.Of(outline); foreach (var e in ents.Where(SiteTools.IsClosed)) { if (!box.Has(e.Bounds())) continue; var l = Loop(e); if (l.All(q => Geo.Inside(q, outline)) && Enumerable.Range(0, outline.Length).All(i => l.All(q => Geo.SegDist(q, outline[i], outline[(i + 1) % outline.Length]) > tol))) yield return l; }
    }
    public static Pt[] Loop(Entity e) { var l = e.Path(.001).ToList(); if (l.Count > 1 && l[0].Dist(l[^1]) < 1e-9) l.RemoveAt(l.Count - 1); return l.ToArray(); }
}
