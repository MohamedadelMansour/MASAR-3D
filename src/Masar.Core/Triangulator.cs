namespace Masar.Core;

/// <summary>
/// Constrained Delaunay triangulation (incremental insertion with ghost hull triangles).
/// Coordinates are snapped to an integer grid (0.1 mm for sites up to 100 km) so predicates are exact.
/// </summary>
public sealed class Triangulator
{
    const int G = -1, Dead = -2;
    readonly long[] X, Y;
    readonly int[] vt;                       // one live triangle per vertex
    int[] v = new int[768], n = new int[768]; // corners; neighbour opposite each corner
    int[] stamp = new int[256];
    int count, mark, last;
    readonly Stack<int> free = new();
    readonly HashSet<(int, int)> fixedEdges = new();
    public List<string> Warnings { get; } = new();

    /// <param name="pts">Points; duplicates in plan must already be merged on <see cref="Quantum"/>.</param>
    Triangulator(IReadOnlyList<Pt> pts, Pt o, double q)
    {
        X = new long[pts.Count]; Y = new long[pts.Count]; vt = new int[pts.Count];
        for (int i = 0; i < pts.Count; i++) { X[i] = (long)Math.Round((pts[i].X - o.X) / q); Y[i] = (long)Math.Round((pts[i].Y - o.Y) / q); }
    }

    public static (Pt O, double Q) Quantum(Box b) =>
        (new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2), Math.Max(1e-4, Math.Max(b.X1 - b.X0, b.Y1 - b.Y0) / 1e9));

    public static int[] Run(IReadOnlyList<Pt> pts, IEnumerable<(int A, int B)> edges, out List<string> warnings)
    {
        var (o, q) = Quantum(Box.Of(pts));
        var t = new Triangulator(pts, o, q); t.Build();
        foreach (var (a, b) in edges) t.InsertEdge(a, b);
        warnings = t.Warnings;
        var r = new List<int>();
        for (int i = 0; i < t.count; i++)
            if (t.v[3 * i] >= 0 && t.v[3 * i + 1] >= 0 && t.v[3 * i + 2] >= 0) { r.Add(t.v[3 * i]); r.Add(t.v[3 * i + 1]); r.Add(t.v[3 * i + 2]); }
        return r.ToArray();
    }

    int Orient(int a, int b, int c) => Math.Sign((X[b] - X[a]) * (Y[c] - Y[a]) - (Y[b] - Y[a]) * (X[c] - X[a]));

    bool InCircle(int a, int b, int c, int d)
    {
        long ax = X[a] - X[d], ay = Y[a] - Y[d], bx = X[b] - X[d], by = Y[b] - Y[d], cx = X[c] - X[d], cy = Y[c] - Y[d];
        double al = (double)ax * ax + (double)ay * ay, bl = (double)bx * bx + (double)by * by, cl = (double)cx * cx + (double)cy * cy;
        double bcp = (double)bx * cy, bcm = (double)cx * by, cap = (double)cx * ay, cam = (double)ax * cy, abp = (double)ax * by, abm = (double)bx * ay;
        double det = al * (bcp - bcm) + bl * (cap - cam) + cl * (abp - abm);
        double perm = al * (Math.Abs(bcp) + Math.Abs(bcm)) + bl * (Math.Abs(cap) + Math.Abs(cam)) + cl * (Math.Abs(abp) + Math.Abs(abm));
        if (Math.Abs(det) > 2e-15 * perm) return det > 0;
        Int128 L(long x, long y) => (Int128)x * x + (Int128)y * y;
        Int128 C(long x1, long y1, long x2, long y2) => (Int128)x1 * y2 - (Int128)x2 * y1;
        return L(ax, ay) * C(bx, by, cx, cy) + L(bx, by) * C(cx, cy, ax, ay) + L(cx, cy) * C(ax, ay, bx, by) > 0;
    }

    int NewTri(int a, int b, int c)
    {
        int t;
        if (free.Count > 0) t = free.Pop();
        else
        {
            t = count++;
            if (3 * count > v.Length) { Array.Resize(ref v, v.Length * 2); Array.Resize(ref n, n.Length * 2); Array.Resize(ref stamp, stamp.Length * 2); }
        }
        v[3 * t] = a; v[3 * t + 1] = b; v[3 * t + 2] = c; stamp[t] = 0;
        if (a >= 0) vt[a] = t; if (b >= 0) vt[b] = t; if (c >= 0) vt[c] = t;
        return t;
    }

    static int Nx(int i) => i == 2 ? 0 : i + 1;
    static int Pv(int i) => i == 0 ? 2 : i - 1;

    void SetNb(int t, int a, int b, int nb) // neighbour of t across directed edge a->b
    {
        for (int i = 0; i < 3; i++) if (v[3 * t + Nx(i)] == a && v[3 * t + Pv(i)] == b) { n[3 * t + i] = nb; return; }
        throw new InvalidOperationException("Triangulation topology error");
    }

    void Build()
    {
        int N = X.Length; if (N < 3) throw new InvalidDataException("At least 3 distinct points are needed to build a surface.");
        // grid-serpentine order keeps the point-location walk short
        long x0 = X.Min(), y0 = Y.Min(); double w = Math.Max(1, X.Max() - x0), h = Math.Max(1, Y.Max() - y0);
        int g = Math.Max(1, (int)Math.Sqrt(N / 4.0));
        var key = new long[N]; var ord = new int[N];
        for (int i = 0; i < N; i++)
        {
            long r = Math.Min(g - 1, (long)((Y[i] - y0) / h * g)), c = Math.Min(g - 1, (long)((X[i] - x0) / w * g));
            key[i] = r * g + (r % 2 == 0 ? c : g - 1 - c); ord[i] = i;
        }
        Array.Sort(key, ord);
        int a = ord[0], b = ord[1], k = 2;
        while (k < N && Orient(a, b, ord[k]) == 0) k++;
        if (k == N) throw new InvalidDataException("All points are on one line; a surface cannot be built.");
        int c3 = ord[k]; if (Orient(a, b, c3) < 0) (a, b) = (b, a);
        int t = NewTri(a, b, c3), g0 = NewTri(c3, b, G), g1 = NewTri(a, c3, G), g2 = NewTri(b, a, G);
        n[3 * t] = g0; n[3 * t + 1] = g1; n[3 * t + 2] = g2;
        n[3 * g0 + 2] = n[3 * g1 + 2] = n[3 * g2 + 2] = t;
        SetNb(g0, b, G, g2); SetNb(g0, G, c3, g1); SetNb(g1, c3, G, g0); SetNb(g1, G, a, g2); SetNb(g2, a, G, g1); SetNb(g2, G, b, g0);
        last = t;
        for (int i = 2; i < N; i++) if (i != k) Insert(ord[i]);
    }

    bool Conflict(int t, int d)
    {
        int a = v[3 * t], b = v[3 * t + 1], c = v[3 * t + 2];
        if (a >= 0 && b >= 0 && c >= 0) return InCircle(a, b, c, d);
        int p, q; if (a < 0) (p, q) = (b, c); else if (b < 0) (p, q) = (c, a); else (p, q) = (a, b);
        int o = Orient(p, q, d); if (o != 0) return o > 0;
        return (X[d] - X[p]) * (X[d] - X[q]) + (Y[d] - Y[p]) * (Y[d] - Y[q]) < 0;
    }

    int Locate(int d)
    {
        int t = last;
        for (int guard = 0; guard <= 4 * count + 16; guard++)
        {
            bool moved = false;
            for (int i = 0; i < 3; i++)
            {
                int p = v[3 * t + Nx(i)], q = v[3 * t + Pv(i)];
                if (Orient(p, q, d) >= 0) continue;
                t = n[3 * t + i]; moved = true;
                if (v[3 * t] < 0 || v[3 * t + 1] < 0 || v[3 * t + 2] < 0) return t;
                break;
            }
            if (!moved) return t;
        }
        throw new InvalidOperationException("Point location did not converge");
    }

    readonly List<int> cav = new(); readonly Stack<int> st = new();
    readonly List<(int a, int b, int nb)> rim = new(); readonly Dictionary<int, int> byStart = new();
    void Insert(int d)
    {
        int t0 = Locate(d); mark++; cav.Clear(); rim.Clear(); byStart.Clear();
        st.Push(t0); stamp[t0] = mark;
        while (st.Count > 0)
        {
            int t = st.Pop(); cav.Add(t);
            for (int i = 0; i < 3; i++)
            {
                int u = n[3 * t + i]; if (stamp[u] == mark) continue;
                if (Conflict(u, d)) { stamp[u] = mark; st.Push(u); }
                else rim.Add((v[3 * t + Nx(i)], v[3 * t + Pv(i)], u));
            }
        }
        foreach (var t in cav) { v[3 * t] = Dead; free.Push(t); }
        foreach (var (a, b, nb) in rim)
        {
            int t = NewTri(d, a, b); n[3 * t] = nb; SetNb(nb, b, a, t); byStart[a] = t;
            if (a >= 0 && b >= 0) last = t;
        }
        foreach (var t in byStart.Values) { int u = byStart[v[3 * t + 2]]; n[3 * t + 1] = u; n[3 * u + 2] = t; }
    }

    static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
    int IndexOf(int t, int a) => v[3 * t] == a ? 0 : v[3 * t + 1] == a ? 1 : 2;

    /// <summary>Triangle holding directed edge a->b and the corner opposite it, or (-1,0).</summary>
    (int t, int i) Find(int a, int b)
    {
        int t = vt[a], s = t;
        do
        {
            int i = IndexOf(t, a); if (v[3 * t + Nx(i)] == b) return (t, Pv(i));
            t = n[3 * t + Nx(i)];
        } while (t != s);
        return (-1, 0);
    }

    /// <summary>Flips the edge opposite corner i of t; returns the new diagonal.</summary>
    (int, int) Flip(int t, int i)
    {
        int r = v[3 * t + i], p = v[3 * t + Nx(i)], q = v[3 * t + Pv(i)], u = n[3 * t + i], j = 0;
        while (v[3 * u + j] == p || v[3 * u + j] == q) j++;
        int s = v[3 * u + j];
        int nqr = n[3 * t + Nx(i)], nrp = n[3 * t + Pv(i)];              // across q->r, r->p
        int nps = n[3 * u + IndexOf(u, q)], nsq = n[3 * u + IndexOf(u, p)]; // across p->s, s->q
        v[3 * t] = r; v[3 * t + 1] = p; v[3 * t + 2] = s;
        v[3 * u] = r; v[3 * u + 1] = s; v[3 * u + 2] = q;
        n[3 * t] = nps; n[3 * t + 1] = u; n[3 * t + 2] = nrp;
        n[3 * u] = nsq; n[3 * u + 1] = nqr; n[3 * u + 2] = t;
        SetNb(nps, s, p, t); SetNb(nqr, r, q, u);
        vt[r] = vt[p] = vt[s] = t; vt[q] = u;
        return (r, s);
    }

    void InsertEdge(int a, int b)
    {
        while (a != b)
        {
            // find where a->b leaves the fan around a
            int t = vt[a], s = t, p = G, q = G, through = G, start = -1;
            do
            {
                int i = IndexOf(t, a); int e = v[3 * t + Nx(i)], f = v[3 * t + Pv(i)];
                if (e == b || f == b) { through = b; break; }
                if (e >= 0 && Orient(a, e, b) == 0 && (X[e] - X[a]) * (X[b] - X[a]) + (Y[e] - Y[a]) * (Y[b] - Y[a]) > 0) { through = e; break; }
                if (e >= 0 && f >= 0 && Orient(a, e, b) > 0 && Orient(a, f, b) < 0) { p = e; q = f; start = t; break; }
                t = n[3 * t + Nx(i)];
            } while (t != s);
            if (through != G) { fixedEdges.Add(Key(a, through)); a = through; continue; }
            if (start < 0) { Warnings.Add("A breakline segment could not be inserted."); return; }

            var cross = new Queue<(int, int)>(); int end = b; t = start;
            while (true)
            {
                if (fixedEdges.Contains(Key(p, q))) { Warnings.Add("Two breaklines cross; the later segment was skipped."); return; }
                cross.Enqueue((p, q));
                var (tt, i) = Find(q, p); int w = v[3 * tt + i];
                int o = w == b ? 0 : Orient(a, b, w);
                if (o == 0) { end = w; break; }
                if (o > 0) q = w; else p = w;
            }
            var made = new List<(int, int)>(); long guard = 50L * cross.Count * cross.Count + 1000;
            while (cross.Count > 0)
            {
                if (guard-- < 0) { Warnings.Add("A breakline segment could not be inserted."); return; }
                var (c, d) = cross.Dequeue(); var (t1, i1) = Find(c, d);
                int r = v[3 * t1 + i1], u = n[3 * t1 + i1], j = 0; while (v[3 * u + j] == c || v[3 * u + j] == d) j++;
                int w = v[3 * u + j];
                if (Orient(r, w, c) * Orient(r, w, d) >= 0) { cross.Enqueue((c, d)); continue; }
                Flip(t1, i1);
                bool still = r != a && r != end && w != a && w != end && Orient(a, end, r) * Orient(a, end, w) < 0;
                if (still) cross.Enqueue((r, w)); else made.Add((r, w));
            }
            fixedEdges.Add(Key(a, end));
            bool again = true;
            for (int pass = 0; again && pass < 100; pass++)
            {
                again = false;
                for (int k = 0; k < made.Count; k++)
                {
                    var (c, d) = made[k]; if (fixedEdges.Contains(Key(c, d))) continue;
                    var (t1, i1) = Find(c, d); int r = v[3 * t1 + i1], u = n[3 * t1 + i1], j = 0;
                    while (v[3 * u + j] == c || v[3 * u + j] == d) j++;
                    int w = v[3 * u + j]; if (r < 0 || w < 0) continue;
                    if (InCircle(r, c, d, w)) { made[k] = Flip(t1, i1); again = true; }
                }
            }
            a = end;
        }
    }
}
