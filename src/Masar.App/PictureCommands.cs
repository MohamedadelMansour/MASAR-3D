using Masar.Core;
namespace Masar.App;

/// <summary>Pictures in the drawing, on the sheets and in the title block.</summary>
public sealed partial class MainWindow
{
    const string FromFile = "From a file...", KeepIn = "In the project", KeepOut = "In its own file";
    static Avalonia.Platform.Storage.FilePickerFileType PicTypes => T("Picture", Pictures.Endings.Select(e => "*" + e).ToArray());
    /// <summary>Reads a picture file. Small ones, and those named by a network path, are kept in the project unless the person wants otherwise.</summary>
    static async Task<Picture> ReadPicture(string f, bool? keep = null)
    {
        f = Path.GetFullPath(f); if (new FileInfo(f).Length > 500_000_000) throw new InvalidDataException("The file is larger than 500 MB."); var b = await File.ReadAllBytesAsync(f); var (w, h) = Images.Size(b); var p = new Picture(Path.GetFileName(f), w, h) { Source = f }; bool k = keep ?? b.Length <= Pictures.Small; if (Pictures.Remote(f)) k = true; if (k && b.Length > 60_000_000) throw new InvalidDataException("This picture is too large to be kept in the project (60 MB). Leave it in its own file, on a drive with a letter."); return k ? p with { Data = b } : p;
    }
    /// <summary>Finds the pictures a drawing names. The missing ones keep their names, so that their places stay visible.</summary>
    async Task<List<Picture>> FindPictures(IEnumerable<Picture> l, string? folder)
    {
        var r = new List<Picture>(); var lost = new List<string>(); foreach (var q in l)
        {
            if (q.Data != null) { r.Add(q); continue; } var f = Pictures.Find(q.Source ?? "", folder); if (f == null) { lost.Add(q.Name); r.Add(q); continue; }
            try { r.Add(await ReadPicture(f) with { Name = q.Name, W = q.W, H = q.H }); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say($"Warning: the picture {q.Name} was not read: {e.Message}"); r.Add(q); }
        }
        if (lost.Count > 0) Say($"Warning: pictures not found: {string.Join(", ", lost.Take(8))}{(lost.Count > 8 ? ", ..." : "")}. Put them beside the drawing, or use IMAGES to say where they are."); return r;
    }
    /// <summary>File names for the pictures of a DWG: those kept in the project go into a folder beside it.</summary>
    static (Func<Picture, string> Name, List<(string File, byte[] Data)> Out) PicturesFor(Project p, string dwg)
    {
        var used = Pictures.Used(p); var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var o = new List<(string, byte[])>(); var sub = Path.GetFileNameWithoutExtension(dwg) + "-images"; var dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dwg))!, sub); var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var q in p.Pictures.Where(q => used.Contains(q.Name))) { if (q.Data == null) { names[q.Name] = q.Source ?? q.Name; continue; } var n = Pictures.FileName(q); var u = n; bool Other(string x) => File.Exists(Path.Combine(dir, x)) && !(new FileInfo(Path.Combine(dir, x)).Length == q.Data.Length && File.ReadAllBytes(Path.Combine(dir, x)).AsSpan().SequenceEqual(q.Data)); for (int i = 2; taken.Contains(u) || Other(u); i++) u = $"{Path.GetFileNameWithoutExtension(n)} {i}{Path.GetExtension(n)}"; taken.Add(u); names[q.Name] = $".\\{sub}\\{u}"; o.Add((Path.Combine(dir, u), q.Data)); }
        return (q => names.GetValueOrDefault(q.Name, q.Name), o);
    }
    static async Task WritePictures(List<(string File, byte[] Data)> o) { foreach (var (f, d) in o) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); if (!File.Exists(f)) await File.WriteAllBytesAsync(f, d); } }

    /// <summary>Picture chosen from the project or from a file; null = none.</summary>
    async Task<Picture?> ChoosePicture(string title, string? extra, Func<string, string>? note, bool keepAsk)
    {
        var have = doc.P.Pictures.Select(q => q.Name).ToArray(); string from = FromFile; if (have.Length > 0) { if (await Dlg.Form(this, title, extra, Ch("Picture", FromFile, have.Prepend(FromFile).ToArray())) is not { } r) return null; from = r[0]; } if (from != FromFile) return doc.P.Picture(from);
        if (await Open(title, PicTypes) is not { } f) return null; bool? keep = null; if (keepAsk && !Pictures.Remote(f)) { long n = new FileInfo(f).Length; if (n > Pictures.Small) { var a = await Dlg.Ask(this, "Where is the picture kept?", $"{Path.GetFileName(f)} has {n / 1e6:0.#} MB. In its own file the project stays small, but the file must go along with it.", KeepOut, KeepIn, "Cancel"); if (a is not (0 or 1)) return null; keep = a == 1; } } else if (!keepAsk) keep = true; return await ReadPicture(f, keep);
    }
    void RegisterPictures()
    {
        cmd.Add("IMAGEATTACH", "IMAGE IAT ATTACH IMAGEINSERT", async () =>
        {
            if (await ChoosePicture("Attach a picture", null, null, true) is not { } q) return; ImageEnt Box_(Pt p, double w) => new(q.Name, Vtx.Of(p), new(w, 0), new(0, w * q.H / q.W)) { Layer = doc.Current }; string? world = null; if (q.Source is { } src && !Pictures.Remote(src)) world = Pictures.WorldFiles(src).FirstOrDefault(File.Exists); ImageEnt? made = null;
            if (world != null) { var (p, u, v) = Pictures.World(await File.ReadAllTextAsync(world), q.W, q.H); if (await Dlg.Ask(this, "Place of the picture", FormattableString.Invariant($"{Path.GetFileName(world)} says where it lies: lower left corner E {p.X:0.00} N {p.Y:0.00}, {u.Len():0.0} x {v.Len():0.0} m. This is right when the file is in the coordinate system of the project and in metres."), "Use it", "Pick the place", "Cancel") is var a && a == 0) made = new(q.Name, p, u, v) { Layer = doc.Current }; else if (a != 1) return; }
            if (made == null) { var o = await cmd.Point("Specify lower left corner of the picture"); var r = await cmd.Get("Specify width by a second point, or type it in metres", o, z => new Entity[] { Box_(o.P(), Math.Max(Math.Abs(z.X - o.X), 1e-3)) }, num: true); if (r.Empty) return; double w = r.Num ?? Math.Abs(r.P!.Value.X - o.X); Need(w > 1e-6, "The width must be positive."); made = Box_(o.P(), w); }
            bool first = doc.P.Entities.Count + doc.P.Points.Count == 0; doc.Edit("Attach picture", p => { var to = Pictures.Merge(p, new[] { q }); p.Entities.Add(to(made)); }); if (world != null || first) plan.ZoomAll(); if (doc.P.Picture(((ImageEnt)doc.P.Entities[^1]).Picture) is { } now && Images.Error(now) is { } bad) Say($"Warning: the picture cannot be shown: {bad}."); Say($"{q.Name}: {q.W} x {q.H} pixels, " + (q.Data != null ? "kept in the project." : "stays in its own file.") + (world == null ? " ALIGN with two known points brings a scanned map to its true place and size." : ""));
        });
        cmd.Add("SHIMAGE", "", async () =>
        {
            Sh(); if (await ChoosePicture("Picture on the sheet", null, null, true) is not { } q) return; ImageEnt B_(Pt a, Pt b) { double w = Math.Max(Math.Abs(b.X - a.X), .5); return new(q.Name, new(b.X < a.X ? a.X - w : a.X, b.Y < a.Y ? a.Y - w * q.H / q.W : a.Y), new(w, 0), new(0, w * q.H / q.W)); }
            var o = await At_("First corner of the picture"); var t = await At_("Other corner (the width counts)", o, p => new Entity[] { B_(o, p) }); Need(Math.Abs(t.X - o.X) >= 1, "The picture is too small."); sheet.Change("Picture on the sheet", l => l); var n = sheet.Name; doc.Edit("Picture on the sheet", p => { var to = Pictures.Merge(p, new[] { q }); int i = p.Layouts.FindIndex(l => l.Name == n); p.Layouts[i] = p.Layouts[i] with { Notes = p.Layouts[i].Notes.Append(to(B_(o, t))).ToArray() }; }); sheet.Picks = new[] { 999 + sheet.Sheet!.Notes.Length };
        });
        cmd.Add("IMAGECLIP", "ICL", async () =>
        {
            var all = doc.P.Entities.OfType<ImageEnt>().Where(doc.Usable).ToList(); Need(all.Count > 0, "There is no picture in the drawing that can be changed (IMAGEATTACH)."); var i = all.Count == 1 ? all[0] : doc.Sel.OfType<ImageEnt>().ToList() is { Count: 1 } one ? one[0] : null; // a click anywhere inside is enough here
            while (i == null) { var r = await cmd.Get("Click inside a picture"); if (r.P is not { } at) return; i = all.Where(x => Geo.Inside(at.P(), x.Ring())).MinBy(x => x.Width() * x.Height()); if (i == null) Say("No picture there."); } Entity e = i;
            var k = await cmd.Get("Specify first corner of the part to keep", keys: new[] { "Polygon", "Whole" }); if (k.Empty) return; var ring = new List<Pt>();
            if (k.Key == "Whole") { cmd.Swap("Whole picture", new() { e }, x => ((ImageEnt)x) with { Clip = Array.Empty<Pt>() }); return; }
            if (k.Key == "Polygon") { ring.Add((await cmd.Point("Specify first point")).P()); while (true) { var r = await cmd.Get(ring.Count < 3 ? "Specify next point" : "Specify next point, or Enter to close", Vtx.Of(ring[^1]), z => new[] { new PolyEnt(ring.Append(z.P()).Select(q => Vtx.Of(q)).ToArray(), true) }); if (r.P is { } p) { if (p.P().Dist(ring[^1]) > 1e-6) ring.Add(p.P()); } else if (ring.Count >= 3) break; else if (r.Empty) return; } }
            else { var a = k.P!.Value; var b = await cmd.Point("Specify other corner", a, z => new[] { new PolyEnt(Area.Rect(a.P(), z.P()).Select(q => Vtx.Of(q)).ToArray(), true) }); ring.AddRange(Area.Rect(a.P(), b.P())); }
            var c = i.Cut(ring); Need(c.Length > 2, "That area does not touch the picture."); cmd.Swap("Clip picture", new() { e }, _ => i with { Clip = c });
        });
        cmd.Add("IMAGES", "IMAGEMANAGER", async () =>
        {
            Need(doc.P.Pictures.Count > 0, "There is no picture yet (IMAGEATTACH)."); const string again = "Read the file again", swap = "Use another file", save = "Save it as a file", drop = "Remove it everywhere"; var used = Pictures.Used(doc.P); foreach (var q in doc.P.Pictures.Where(q => used.Contains(q.Name))) Say($"{q.Name}: {q.W} x {q.H}, " + (q.Data != null ? $"in the project ({q.Data.Length / 1e6:0.00} MB)" : q.Source) + (Images.Error(q) is { } bad ? $"  WARNING: {bad}" : "")); var names = doc.P.Pictures.Where(q => used.Contains(q.Name)).Select(q => q.Name).ToArray(); Need(names.Length > 0, "No picture is in use.");
            if (await Dlg.Form(this, "Pictures", string.Join("\n", doc.P.Pictures.Where(q => used.Contains(q.Name)).Take(12).Select(q => $"{q.Name}: {(q.Data != null ? "in the project" : q.Source)}{(Images.Error(q) != null ? "  (not shown)" : "")}")), Ch("Picture", names[0], names), Ch("Do", again, again, "Keep it in the project", "Leave it in its own file", swap, save, drop)) is not { } r) return; var x = doc.P.Picture(r[0])!; void Put(string what, Picture n) { doc.Edit(what, p => p.Pictures[p.Pictures.FindIndex(q => q.Name == x.Name)] = n with { Name = x.Name }); Say(Images.Error(n) is { } bad ? $"Warning: {x.Name}: {bad}." : $"{x.Name}: done."); }
            switch (r[1])
            {
                case again: Need(x.Source != null && !Pictures.Remote(x.Source) && File.Exists(x.Source), $"Its file was not found: {x.Source}. Choose \"{swap}\"."); Put("Read picture again", await ReadPicture(x.Source!, x.Data != null)); break;
                case "Keep it in the project": if (x.Data != null) { Say("It is there already."); break; } Need(x.Source != null && !Pictures.Remote(x.Source) && File.Exists(x.Source), $"Its file was not found: {x.Source}. Choose \"{swap}\"."); Put("Keep picture", await ReadPicture(x.Source!, true)); break;
                case "Leave it in its own file": if (x.Data == null) { Say("It is there already."); break; } if (x.Source == null || Pictures.Remote(x.Source) || !File.Exists(x.Source) || !(await File.ReadAllBytesAsync(x.Source)).AsSpan().SequenceEqual(x.Data)) { if (await SaveTo("Save the picture", Path.GetFileNameWithoutExtension(x.Name), Path.GetExtension(Pictures.FileName(x))[1..], "Picture") is not { } f) return; Need(!Pictures.Remote(f), "Choose a drive with a letter."); await File.WriteAllBytesAsync(f, x.Data); x = x with { Source = f }; } Put("Picture in its file", x with { Data = null }); break;
                case swap: if (await Open("Picture", PicTypes) is not { } g) return; Put("Other picture", await ReadPicture(g)); break;
                case save: var d = x.Data ?? (x.Source != null && !Pictures.Remote(x.Source) && File.Exists(x.Source) ? await File.ReadAllBytesAsync(x.Source) : null); Need(d != null, "The picture is not there."); if (await SaveTo("Save the picture", Path.GetFileNameWithoutExtension(x.Name), Path.GetExtension(Pictures.FileName(x with { Data = d }))[1..], "Picture") is not { } o) return; await File.WriteAllBytesAsync(o, d!); Say("Saved " + o); break;
                default: if (await Dlg.Ask(this, "Remove the picture?", $"{x.Name} goes from the drawing, the sheets and the title blocks.", "Remove", "Cancel") != 0) return; bool Is(Entity e) => e is ImageEnt i && i.Picture.Equals(x.Name, StringComparison.OrdinalIgnoreCase); doc.Edit("Remove picture", p => { p.Entities.RemoveAll(Is); for (int i = 0; i < p.Blocks.Count; i++) if (p.Blocks[i].Items.Any(Is)) p.Blocks[i] = p.Blocks[i] with { Items = p.Blocks[i].Items.Where(e => !Is(e)).ToArray() }; for (int i = 0; i < p.Layouts.Count; i++) p.Layouts[i] = p.Layouts[i] with { Notes = p.Layouts[i].Notes.Where(e => !Is(e)).Select(e => e is GroupEnt g && g.Items.Any(Is) ? g with { Items = g.Items.Where(q => !Is(q)).ToArray() } : e).ToArray(), Title = string.Equals(p.Layouts[i].Title.Logo, x.Name, StringComparison.OrdinalIgnoreCase) ? p.Layouts[i].Title with { Logo = null } : p.Layouts[i].Title }; p.Pictures.RemoveAll(q => q.Name == x.Name); p.Link(); }); break;
            }
        });
        foreach (var (c, t) in new[] { ("IMAGEATTACH", "Aerial photo, scanned map or logo; a world file places it"), ("IMAGECLIP", "Show only a part of a picture"), ("IMAGES", "List of pictures: read again, keep in the project, use another file"), ("SHIMAGE", "Picture or logo on the sheet") }) cmd.Tips[c] = t;
    }
}
