namespace Masar.Core;

/// <summary>A picture the drawing uses: kept in the project (Data), or only named by its file (Source). W and H in pixels.</summary>
public sealed record Picture(string Name, int W, int H)
{
    public string? Source { get; init; }
    public byte[]? Data { get; init; }
}

/// <summary>A placed picture. P = lower left corner, U = its whole width and V its whole height as vectors, so it can be turned, mirrored and stretched.</summary>
public record ImageEnt(string Picture, Vtx P, Pt U, Pt V) : Entity
{
    /// <summary>How far it is faded towards the background, 0 to 90 %.</summary>
    public double Fade { get; init; }
    /// <summary>The part that is shown, as fractions of width and height; empty = all.</summary>
    public Pt[] Clip { get; init; } = Array.Empty<Pt>();
    public Pt At(Pt f) => P.P() + U * f.X + V * f.Y;
    static readonly Pt[] All = { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
    public Pt[] Ring() => (Clip.Length > 2 ? Clip : All).Select(At).ToArray();
    public override IReadOnlyList<Pt> Path(double tol) { var r = Ring(); return r.Append(r[0]).ToList(); }
    public override Entity Apply(Xf m) { var o = m.Do(new Pt(0, 0)); return this with { P = m.Do(P), U = m.Do(U) - o, V = m.Do(V) - o }; }
    /// <summary>Four corners, then the middle.</summary>
    public override IReadOnlyList<Vtx> Grips() => All.Append(new(.5, .5)).Select(f => Vtx.Of(At(f))).ToArray();
    /// <summary>A corner changes the size about the opposite one and keeps the proportions; the middle moves it.</summary>
    public override Entity MoveGrip(int i, Vtx to)
    {
        if (i > 3) return Apply(Xf.Move(to.P() - At(new(.5, .5)))); Pt c = At(All[i]), o = At(All[(i + 2) % 4]), d = c - o; double k = (to.P() - o).Dot(d) / d.Dot(d); return k < 1e-4 || !double.IsFinite(k) ? this : this with { P = Vtx.Of(o + (P.P() - o) * k, P.Z), U = U * k, V = V * k };
    }
    /// <summary>The part of a ring that lies on the picture, as fractions.</summary>
    public Pt[] Cut(IReadOnlyList<Pt> ring)
    {
        double k = U.Cross(V); if (Math.Abs(k) < 1e-15) return Array.Empty<Pt>(); var p = ring.Select(q => { var d = q - P.P(); return new Pt(d.Cross(V) / k, U.Cross(d) / k); }).ToList();
        for (int s = 0; s < 4 && p.Count > 0; s++) { double In(Pt q) => s switch { 0 => q.X, 1 => 1 - q.X, 2 => q.Y, _ => 1 - q.Y }; var o = new List<Pt>(); for (int i = 0; i < p.Count; i++) { Pt a = p[i], b = p[(i + 1) % p.Count]; double x = In(a), y = In(b); if (x >= 0) o.Add(a); if (x >= 0 != y >= 0) o.Add(a + (b - a) * (x / (x - y))); } p = o; }
        return Geo.Area(p) == 0 ? Array.Empty<Pt>() : p.ToArray();
    }
    public double Width() => U.Len(); public double Height() => V.Len();
}

public static class Pictures
{
    /// <summary>Endings that are read. TIFF and ECW are not.</summary>
    public static readonly string[] Endings = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
    /// <summary>Files up to this size are kept in the project unless asked otherwise.</summary>
    public const int Small = 3_000_000;
    /// <summary>Places of the world file beside a picture: .jgw, .jpgw or .wld for .jpg.</summary>
    public static IEnumerable<string> WorldFiles(string file) { var e = System.IO.Path.GetExtension(file); if (e.Length >= 4) yield return System.IO.Path.ChangeExtension(file, $".{e[1]}{e[^1]}w"); yield return file + "w"; yield return System.IO.Path.ChangeExtension(file, ".wld"); }
    /// <summary>Six numbers: width of a pixel in x and y, height of a pixel in x and y, and the middle of the upper left pixel.</summary>
    public static (Vtx P, Pt U, Pt V) World(string text, int w, int h)
    {
        var n = text.Split(new[] { '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(s => double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, Geo.Inv, out var d) && double.IsFinite(d) ? d : throw new InvalidDataException($"The world file holds \"{(s.Length > 20 ? s[..20] : s)}\" instead of a number.")).ToArray(); if (n.Length != 6) throw new InvalidDataException($"A world file has six numbers; this one has {n.Length}.");
        Pt u = new(n[0], n[1]), v = new(n[2], n[3]); if (Math.Abs(u.Cross(v)) < 1e-12) throw new InvalidDataException("The world file gives the picture no area."); var top = new Pt(n[4], n[5]) - u * .5 - v * .5; return (Vtx.Of(top + v * h), u * w, v * -h);
    }
    /// <summary>File on the network by its path alone. Opening one can send the name and password of the person to another computer, so a drawing cannot make the program do it.</summary>
    public static bool Remote(string path) => path.Replace('/', '\\').TrimStart().StartsWith(@"\\");
    /// <summary>The file a drawing names, looked for beside the drawing first. Null = not found.</summary>
    public static string? Find(string named, string? folder, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists; if (string.IsNullOrWhiteSpace(named)) return null; var bits = named.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries); if (bits.Length == 0 || bits[^1] is "." or "..") return null; if (!Endings.Contains(System.IO.Path.GetExtension(bits[^1]).ToLowerInvariant())) return null;
        if (folder != null && !Remote(folder)) { for (int k = 1; k <= Math.Min(3, bits.Length); k++) if (!bits[^k..].Any(b => b == ".." || b.Contains(':')) && System.IO.Path.Combine(bits[^k..].Prepend(folder).ToArray()) is var f && exists(f)) return f; } else if (folder != null && exists(System.IO.Path.Combine(folder, bits[^1]))) return System.IO.Path.Combine(folder, bits[^1]);
        return !Remote(named) && System.IO.Path.IsPathRooted(named) && exists(named) ? named : null;
    }
    /// <summary>Adds pictures under free names; the result gives objects their new picture names.</summary>
    public static Func<Entity, Entity> Merge(Project p, IEnumerable<Picture> add)
    {
        var to = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var x in add)
        {
            if (p.Pictures.FirstOrDefault(q => q.W == x.W && q.H == x.H && (x.Data != null && q.Data != null ? x.Data.AsSpan().SequenceEqual(q.Data) : x.Data == null && q.Data == null && x.Source == q.Source)) is { } same) { to[x.Name] = same.Name; continue; } var n = Free(p, x.Name); to[x.Name] = n; p.Pictures.Add(x with { Name = n });
        }
        Entity One(Entity e) => e switch { ImageEnt i when to.TryGetValue(i.Picture, out var n) && n != i.Picture => i with { Picture = n }, GroupEnt g when g.Items.Flat().Any(q => q is ImageEnt) => g with { Items = g.Items.Select(One).ToArray() }, _ => e }; return One;
    }
    public static string Free(Project p, string n) { n = n.Trim(); if (n == "") n = "picture"; var u = n; for (int i = 2; p.Picture(u) != null; i++) u = $"{System.IO.Path.GetFileNameWithoutExtension(n)} {i}{System.IO.Path.GetExtension(n)}"; return u; }
    /// <summary>Names of the pictures that something in the project shows.</summary>
    public static HashSet<string> Used(Project p) => p.Entities.Where(e => e is not InsertEnt).Flat().Concat(p.Blocks.SelectMany(b => b.Items).Where(e => e is not InsertEnt).Flat()).Concat(p.Layouts.SelectMany(l => l.Notes).Flat()).OfType<ImageEnt>().Select(i => i.Picture).Concat(p.Layouts.Select(l => l.Title.Logo).OfType<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    /// <summary>Name under which a kept picture is written beside a drawing.</summary>
    public static string FileName(Picture q) { var n = string.Concat(q.Name.Select(c => c < ' ' || "<>/\\\":;?*|".Contains(c) ? '_' : c)).Trim(' ', '.'); var d = q.Data ?? Array.Empty<byte>(); var e = d.Length > 11 && d[0] == 0x89 && d[1] == 'P' ? ".png" : d.Length > 2 && d[0] == 0xFF && d[1] == 0xD8 ? ".jpg" : d.Length > 2 && d[0] == 'B' && d[1] == 'M' ? ".bmp" : d.Length > 3 && d[0] == 'G' && d[1] == 'I' ? ".gif" : d.Length > 11 && d[8] == 'W' && d[9] == 'E' ? ".webp" : ".png"; if (n == "") n = "picture"; var had = System.IO.Path.GetExtension(n).ToLowerInvariant(); return had == e || had == ".jpeg" && e == ".jpg" ? n : n + e; }
}
