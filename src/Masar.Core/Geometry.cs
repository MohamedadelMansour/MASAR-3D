using System.Globalization;
namespace Masar.Core;

public readonly record struct Pt(double X, double Y)
{
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X - b.X, a.Y - b.Y);
    public static Pt operator *(Pt a, double k) => new(a.X * k, a.Y * k);
    public double Len() => Math.Sqrt(X * X + Y * Y);
    public double Dist(Pt b) => (this - b).Len();
    public double Dot(Pt b) => X * b.X + Y * b.Y;
    public double Cross(Pt b) => X * b.Y - Y * b.X;
    public double Angle() => Math.Atan2(Y, X);
    public static Pt Polar(double angle, double r = 1) => new(Math.Cos(angle) * r, Math.Sin(angle) * r);
}

public readonly record struct Pt3(double X, double Y, double Z) { public Pt P() => new(X, Y); }

/// <summary>Drawing vertex: plan position with an optional elevation.</summary>
public readonly record struct Vtx(double X, double Y, double? Z = null)
{
    public Pt P() => new(X, Y);
    public static Vtx Of(Pt p, double? z = null) => new(p.X, p.Y, z);
}

public readonly record struct Box(double X0, double Y0, double X1, double Y1)
{
    public static readonly Box Empty = new(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
    public bool IsEmpty() => X1 < X0;
    public Box Add(Pt p) => new(Math.Min(X0, p.X), Math.Min(Y0, p.Y), Math.Max(X1, p.X), Math.Max(Y1, p.Y));
    public Box Add(Box b) => new(Math.Min(X0, b.X0), Math.Min(Y0, b.Y0), Math.Max(X1, b.X1), Math.Max(Y1, b.Y1));
    public Box Grow(double d) => new(X0 - d, Y0 - d, X1 + d, Y1 + d);
    public bool Hits(Box b) => X0 <= b.X1 && b.X0 <= X1 && Y0 <= b.Y1 && b.Y0 <= Y1;
    public bool Has(Pt p) => p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1;
    public bool Has(Box b) => b.X0 >= X0 && b.X1 <= X1 && b.Y0 >= Y0 && b.Y1 <= Y1;
    public static Box Of(IEnumerable<Pt> ps) { var b = Empty; foreach (var p in ps) b = b.Add(p); return b; }
}

public static class Geo
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Arabic-Indic (٠-٩) and Eastern Arabic (۰-۹) digits and the Arabic decimal separator as plain ASCII, so numbers typed on an Arabic keyboard read the same everywhere.</summary>
    public static string Digits(string s) => s.All(c => c < '\u0660') ? s : string.Concat(s.Select(c => c is >= '\u0660' and <= '\u0669' ? (char)('0' + c - '\u0660') : c is >= '\u06f0' and <= '\u06f9' ? (char)('0' + c - '\u06f0') : c == '\u066b' ? '.' : c == '\u066c' ? '\0' : c).Where(c => c != '\0'));

    /// <summary>A first line that names its columns ("Point,Northing,Easting,...") rather than holding data, or has no digit in it (any language), so a bad first data row is still reported.</summary>
    public static bool Header(string line) { if (!line.Any(char.IsDigit)) return true; var words = line.ToLowerInvariant().Split(new[] { ',', ';', '\t', ' ', '"' }, StringSplitOptions.RemoveEmptyEntries); string[] names = { "point", "no", "number", "id", "name", "code", "northing", "easting", "elevation", "level", "desc", "description", "station", "offset", "x", "y", "z", "n", "e", "p", "d" }; return words.Count(w => names.Contains(w)) >= 2; }

    public static Pt Closest(Pt p, Pt a, Pt b)
    {
        var d = b - a; var l = d.Dot(d);
        return l == 0 ? a : a + d * Math.Clamp((p - a).Dot(d) / l, 0, 1);
    }
    public static double SegDist(Pt p, Pt a, Pt b) => p.Dist(Closest(p, a, b));

    /// <summary>Intersection of segments (or infinite lines when bounded is false).</summary>
    public static Pt? Intersect(Pt a, Pt b, Pt c, Pt d, bool bounded = true)
    {
        Pt r = b - a, s = d - c; var den = r.Cross(s);
        if (Math.Abs(den) <= 1e-12 * r.Len() * s.Len() || den == 0) return null;
        double t = (c - a).Cross(s) / den, u = (c - a).Cross(r) / den;
        const double e = 1e-9;
        if (bounded && (t < -e || t > 1 + e || u < -e || u > 1 + e)) return null;
        return a + r * t;
    }

    public static bool Inside(Pt p, IReadOnlyList<Pt> poly)
    {
        bool c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if (poly[i].Y > p.Y != poly[j].Y > p.Y &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) c = !c;
        return c;
    }

    public static double Area(IReadOnlyList<Pt> p)
    {
        if (p.Count < 3) return 0;
        double s = 0; var o = p[0];
        for (int i = 1; i + 1 < p.Count; i++) s += (p[i] - o).Cross(p[i + 1] - o);
        return Math.Abs(s) / 2;
    }

    public static double Norm(double a) { a %= 2 * Math.PI; return a < 0 ? a + 2 * Math.PI : a; }
    /// <summary>Angle wrapped to (-pi, pi].</summary>
    public static double Wrap(double a) { a = Norm(a); return a > Math.PI ? a - 2 * Math.PI : a; }

    public static string Sta(double s)
    {
        var neg = s < 0; var mm = (long)Math.Round(Math.Abs(s) * 100);
        return $"{(neg && mm > 0 ? "-" : "")}{mm / 100000}+{(mm % 100000 / 100.0).ToString("000.00", Inv)}";
    }
    /// <summary>Surveying azimuth (clockwise from north) as D°M'S".</summary>
    public static string Azimuth(double mathAngle)
    {
        var s = (long)Math.Round(Norm(Math.PI / 2 - mathAngle) * 180 / Math.PI * 3600) % 1296000;
        return $"{s / 3600}°{s / 60 % 60:00}'{s % 60:00}\"";
    }
}

/// <summary>2D similarity transform.</summary>
public readonly record struct Xf(double A, double B, double C, double D, double E, double F)
{
    public Pt Do(Pt p) => new(A * p.X + C * p.Y + E, B * p.X + D * p.Y + F);
    public Vtx Do(Vtx v) => Vtx.Of(Do(v.P()), v.Z);
    public double Scale() => Math.Sqrt(Math.Abs(A * D - B * C));
    public bool Mirrored() => A * D - B * C < 0;
    public double Angle(double a) => new Pt(A * Math.Cos(a) + C * Math.Sin(a), B * Math.Cos(a) + D * Math.Sin(a)).Angle();
    public static Xf Move(Pt d) => new(1, 0, 0, 1, d.X, d.Y);
    static Xf About(double a, double b, double c, double d, Pt o) => new(a, b, c, d, o.X - a * o.X - c * o.Y, o.Y - b * o.X - d * o.Y);
    public static Xf Rotate(Pt o, double t) => About(Math.Cos(t), Math.Sin(t), -Math.Sin(t), Math.Cos(t), o);
    public static Xf ScaleBy(Pt o, double k) => About(k, 0, 0, k, o);
    /// <summary>Moves a1 to b1 and turns a1-a2 to the direction b1-b2; with scale, a2 lands exactly on b2.</summary>
    public static Xf Align(Pt a1, Pt b1, Pt a2, Pt b2, bool scale)
    {
        Pt u = a2 - a1, v = b2 - b1; if (u.Len() < 1e-9 || v.Len() < 1e-9) throw new InvalidDataException("The two points must be different."); double t = v.Angle() - u.Angle(), k = scale ? v.Len() / u.Len() : 1, c = k * Math.Cos(t), s = k * Math.Sin(t);
        return new(c, s, -s, c, b1.X - c * a1.X + s * a1.Y, b1.Y - s * a1.X - c * a1.Y);
    }
    public static Xf Mirror(Pt p, Pt q)
    {
        var t = 2 * (q - p).Angle();
        return About(Math.Cos(t), Math.Sin(t), Math.Sin(t), -Math.Cos(t), p);
    }
}
