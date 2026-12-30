using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Skia.Helpers;
using Avalonia.Threading;
using Masar.Core;
using SkiaSharp;
using Sheet = Masar.Core.Layout;
namespace Masar.App;

/// <summary>PLOT: the drawing or its sheets to a PDF, a picture or a printer, with a preview of the paper.</summary>
public sealed partial class MainWindow
{
    const string PDF = "PDF file", PNG = "PNG picture", ThisSheet = "This layout", AllSheets = "All layouts", SomeSheets = "Chosen layouts", Shown_ = "Display", Whole = "Extents", Win_ = "Window", SamePaper = "As the layout", FitIt = "Fit to the paper", OtherScale = "Other", MidPage = "Centre of the paper", FromCorner = "From the lower left corner";
    /// <summary>What the dialog holds; kept while a window is picked in the drawing.</summary>
    sealed class PlotState
    {
        public string To = PDF, What = Whole, Paper = "A3", Dir = "Auto", Scale = FitIt, Place = MidPage, Ink = "Colour"; public double W = 420, H = 297, Margin = 10, Num = 500, Dx, Dy; public int Dpi = 300, Copies = 1; public bool Open = true; public HashSet<string> Names = new(); public Box Area = Core.Box.Empty; public double Twist; public byte[]? Mode; public string? ModeOf;
        public bool Sheets => What is ThisSheet or AllSheets or SomeSheets || What.StartsWith("Set ");
    }
    PlotState? plotWas; static readonly Dictionary<string, List<PrintPaper>> driverPapers = new();
    static List<PrintPaper> PapersOf(string printer) { if (!OperatingSystem.IsWindows()) return new(); if (!driverPapers.TryGetValue(printer, out var l)) driverPapers[printer] = l = Printer.Papers(printer); return l; }
    List<Sheet> SheetsOf(PlotState s) => s.What switch { ThisSheet => sheet.Sheet is { } l ? new() { l } : new(), AllSheets => doc.P.Layouts.ToList(), SomeSheets => doc.P.Layouts.Where(l => s.Names.Contains(l.Name)).ToList(), _ => s.Sheets ? doc.P.Layouts.Where(l => "Set " + l.Set == s.What).ToList() : new() };

    static async Task<SKPicture> Record(Control v) { using var rec = new SKPictureRecorder(); await DrawingContextHelper.RenderAsync(rec.BeginRecording(new(0, 0, (float)v.Width, (float)v.Height)), v, new Rect(0, 0, v.Width, v.Height), new Vector(96, 96)); return rec.EndRecording(); }
    /// <summary>Paper of one page, turned as asked.</summary>
    static (double W, double H) PageSize(PlotState s, double cw, double ch, Sheet? l)
    {
        double w, h; if (s.Paper == SamePaper && l != null) return (l.W, l.H); if (s.Paper == "Custom") (w, h) = (s.W, s.H); else if (Papers.TryGetValue(s.Paper, out var q)) (w, h) = q; else if (PapersOf(s.To).FirstOrDefault(x => x.Name == s.Paper) is { } d) (w, h) = (d.W, d.H); else throw new InvalidDataException("Choose the paper."); if (!(w >= 50 && h >= 50 && w <= 5000 && h <= 5000)) throw new InvalidDataException("The paper must be between 50 and 5000 mm.");
        double a = Math.Min(w, h), b = Math.Max(w, h); return s.Dir switch { "Landscape" => (b, a), "Portrait" => (a, b), _ => cw > ch ? (b, a) : (a, b) };
    }
    /// <summary>One page and a word about its scale. The drawing is recorded once and can be drawn at any resolution.</summary>
    async Task<(PlotPage Page, string Note, bool Cut)> MakePage(PlotState s, Sheet? l)
    {
        const double u = 96 / 25.4; double cw, ch, k; string note; bool mono = s.Ink == "Black", exact = l != null && s.Paper == SamePaper && s.Scale == "1:1"; if (l == null && s.Area.IsEmpty()) throw new InvalidDataException("There is nothing to plot."); if (l != null) (cw, ch) = (l.W, l.H); else (cw, ch) = ((s.Area.X1 - s.Area.X0) * 1000, (s.Area.Y1 - s.Area.Y0) * 1000); if (!(cw > 0 && ch > 0)) throw new InvalidDataException("The area to plot is empty.");
        var (pw, ph) = PageSize(s, cw, ch, l); double m = exact ? 0 : s.Margin; if (!(m >= 0 && pw - 2 * m > 10 && ph - 2 * m > 10)) throw new InvalidDataException("That margin does not fit on the paper."); double iw = pw - 2 * m, ih = ph - 2 * m, fit = Math.Max(cw / iw, ch / ih), sc = s.Scale == FitIt ? fit : s.Scale == OtherScale ? s.Num : double.Parse(s.Scale[2..], CultureInfo.InvariantCulture); if (!(sc > 0) || !double.IsFinite(sc)) throw new InvalidDataException("The scale must be a positive number.");
        k = 1 / sc; var (box, seen) = SheetTools.Place(cw * k, ch * k, pw, ph, m, s.Place == MidPage, s.Dx, s.Dy); bool cut = !(seen.X0 <= box.X0 + .3 && seen.Y0 <= box.Y0 + .3 && seen.X1 >= box.X1 - .3 && seen.Y1 >= box.Y1 - .3); if (seen.X1 - seen.X0 < .5 || seen.Y1 - seen.Y0 < .5) throw new InvalidDataException("With that offset nothing is left on the paper.");
        note = FormattableString.Invariant($"Paper {pw:0.#} x {ph:0.#} mm") + (l != null ? Math.Abs(k - 1) < 1e-6 ? ", sheet at its true size" : $", sheet at {Ui.N(k * 100, 1)}% of its size: the scales written on it do not hold" : $", scale 1:{Ui.N(sc, 1)}") + (cut ? $". CUT: it needs 1:{Math.Ceiling(fit * (fit < 20 ? 100 : 1)) / (fit < 20 ? 100 : 1)}" : ""); Control v;
        if (l != null) v = LayoutView.Page(doc, l, mono); else { double z = 1000 / sc * u, w = (seen.X1 - seen.X0) * u, h = (seen.Y1 - seen.Y0) * u; var p = new PlanView(doc, true) { Mono = mono, Twist = s.Twist, Scale = z, At = sc, ShowTin = plan.ShowTin, ShowContours = plan.ShowContours, ShowPoints = plan.ShowPoints, ShowRoads = plan.ShowRoads, ShowGrid = false, Width = w, Height = h }; p.Center = p.Back(new(s.Area.X0 + ((seen.X0 + seen.X1) / 2 - box.X0) * sc / 1000, s.Area.Y0 + ((seen.Y0 + seen.Y1) / 2 - box.Y0) * sc / 1000)); v = p; }
        v.Measure(new(v.Width, v.Height)); v.Arrange(new(0, 0, v.Width, v.Height)); var pic = await Record(v); var at = l != null ? box : seen; float f = (float)((l != null ? k : 1) / u), vw = (float)v.Width, vh = (float)v.Height;
        return (new(pw, ph, c => { c.Save(); c.ClipRect(new((float)seen.X0, (float)(ph - seen.Y1), (float)seen.X1, (float)(ph - seen.Y0))); c.Translate((float)at.X0, (float)(ph - at.Y1)); c.Scale(f); c.ClipRect(new(0, 0, vw, vh)); c.DrawPicture(pic); c.Restore(); }), note, cut);
    }
    static void ToPdf(Stream to, IEnumerable<PlotPage> pages) { const double pt = 72 / 25.4; using var pdf = SKDocument.CreatePdf(to, new SKDocumentPdfMetadata { EncodingQuality = 88, RasterDpi = 300 }); foreach (var p in pages) { using var c = pdf.BeginPage((float)(p.W * pt), (float)(p.H * pt)); c.Scale((float)pt); p.Draw(c); pdf.EndPage(); } pdf.Close(); }
    static byte[] ToPng(PlotPage p, double dpi)
    {
        double k = dpi / 25.4; int w = Math.Max(1, (int)Math.Round(p.W * k)), h = Math.Max(1, (int)Math.Round(p.H * k)); if ((long)w * h > 250_000_000) throw new InvalidDataException($"{w} x {h} dots is too large a picture. Choose a lower resolution."); using var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); if (b.GetPixels() == IntPtr.Zero) throw new InvalidDataException("There is not enough memory for that picture. Choose a lower resolution."); using (var c = new SKCanvas(b)) { c.Clear(SKColors.White); c.Scale((float)k); p.Draw(c); } using var i = SKImage.FromBitmap(b); using var d = i.Encode(SKEncodedImageFormat.Png, 100); return d.ToArray();
    }

    Box ShownArea() { var c = plan.Turn(plan.Center); double w = plan.Bounds.Width / plan.Scale / 2, h = plan.Bounds.Height / plan.Scale / 2; return new(c.X - w, c.Y - h, c.X + w, c.Y + h); }
    void AreaOf(PlotState s)
    {
        if (s.What == Shown_) { s.Twist = plan.Twist; s.Area = ShownArea(); } else if (s.What == Whole) { s.Twist = plan.Twist; var b = plan.Extents(); if (b.IsEmpty()) { s.Area = b; return; } s.Area = Core.Box.Of(Core.Area.Rect(new(b.X0, b.Y0), new(b.X1, b.Y1)).Select(plan.Turn)); if (s.Area.X1 - s.Area.X0 < 1e-6 || s.Area.Y1 - s.Area.Y0 < 1e-6) s.Area = s.Area.Grow(1); s.Area = s.Area.Grow(.01 * Math.Max(s.Area.X1 - s.Area.X0, s.Area.Y1 - s.Area.Y0)); }
    }
    async Task PickArea(PlotState s) { var a = await cmd.Point("First corner of the area to plot"); var b = await cmd.Point("Other corner", a, q => new[] { new PolyEnt(plan.ScreenRect(a.P(), q.P()).Select(x => Vtx.Of(x)).ToArray(), true) }); var x = Core.Box.Of(new[] { plan.Turn(a.P()), plan.Turn(b.P()) }); Need(x.X1 - x.X0 > 0 && x.Y1 - x.Y0 > 0, "The two corners must span an area."); s.Area = x; s.Twist = plan.Twist; s.What = Win_; if (s.Paper == SamePaper) Model_(s); }
    static void Model_(PlotState s) { s.Paper = Prefs.Get("PLOT_PAPER", "A3"); if (s.Paper == SamePaper) s.Paper = "A3"; s.Margin = 10; s.Scale = FitIt; } static void Paper_(PlotState s) { s.Paper = SamePaper; s.Margin = 0; s.Scale = "1:1"; }

    async Task PlotNow(string? what)
    {
        sheet.Commit(); var from = sheet.IsVisible ? sheet.Name : null; var s = plotWas ?? new PlotState { To = Prefs.Get("PLOT_TO", PDF), Ink = Prefs.Get("PLOT_INK", "Colour"), Dir = "Auto" }; s.Copies = 1; if (what == Win_) await PickArea(s); else { s.What = what ?? (from != null ? ThisSheet : s.What is Shown_ or Whole ? s.What : Whole); if (s.Sheets) Paper_(s); else Model_(s); }
        while (true)
        {
            var act = await PlotDialog(s); plotWas = s; if (act == 0) return; if (act == 2) { ShowLayout(null); try { await PickArea(s); } catch (OperationCanceledException) { } if (from != null) ShowLayout(from); continue; }
            Prefs.Set("PLOT_TO", s.To); Prefs.Set("PLOT_INK", s.Ink); if (!s.Sheets) Prefs.Set("PLOT_PAPER", s.Paper); if (await Plot(s)) return;
        }
    }
    /// <summary>False when the person gave up the file name and may want to change something.</summary>
    async Task<bool> Plot(PlotState s)
    {
        var list = SheetsOf(s); Need(!s.Sheets || list.Count > 0, "No layout is chosen."); var name = !s.Sheets ? Base + "-plot" : list.Count == 1 ? $"{Base}-{string.Concat(list[0].Name.Split(Path.GetInvalidFileNameChars()))}" : Base + "-sheets"; string? f = null; if (s.To == PDF) f = await SaveTo("Save PDF", name, "pdf", "PDF"); else if (s.To == PNG) f = await SaveTo("Save picture", name, "png", "PNG picture"); if (f == null && (s.To is PDF or PNG)) return false;
        Say($"Plotting {(s.Sheets ? $"{list.Count} sheet(s)" : "the drawing")}..."); await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background); var made = new List<(PlotPage Page, string Note, bool Cut)>(); if (s.Sheets) foreach (var l in list) made.Add(await MakePage(s, l)); else made.Add(await MakePage(s, null)); var pages = made.Select(m => m.Page).ToList();
        if (s.To == PDF) { using var ms = new MemoryStream(); await Task.Run(() => ToPdf(ms, pages)); await File.WriteAllBytesAsync(f!, ms.ToArray()); }
        else if (s.To == PNG) { var stem = Path.Combine(Path.GetDirectoryName(f)!, Path.GetFileNameWithoutExtension(f)!); for (int i = 0; i < pages.Count; i++) { var p = pages[i]; var b = await Task.Run(() => ToPng(p, s.Dpi)); var g = pages.Count == 1 ? f! : $"{stem}-{i + 1:00}.png"; if (i == 0 && pages.Count > 1) { var old = Enumerable.Range(1, pages.Count).Count(n => File.Exists($"{stem}-{n:00}.png")); if (old > 0 && await Dlg.Ask(this, "Replace pictures", $"{old} picture(s) with these names are already there.", "Replace", "Cancel") != 0) return false; } await File.WriteAllBytesAsync(g, b); if (i == 0) f = g; } }
        else if (OperatingSystem.IsWindows()) foreach (var g in pages.GroupBy(p => (Math.Round(p.W, 1), Math.Round(p.H, 1)))) { var all = g.ToList(); var paper = PaperFor(s, all[0]); if (await Task.Run(() => !OperatingSystem.IsWindows() ? null : Printer.Print(s.To, name, all, paper, s.Copies, s.Ink == "Black", s.Dpi, s.ModeOf == s.To ? s.Mode : null)) is { } w) Say("Warning: " + w); }
        else throw new InvalidDataException($"\"{s.To}\" is not a printer of this computer."); var cut = made.Count(m => m.Cut); Say($"{(s.Sheets ? $"{pages.Count} sheet(s)" : "The drawing")} plotted to {f ?? s.To}. {made[0].Note}." + (cut > 0 && made.Count > 1 ? $" {cut} page(s) are cut." : "")); if (f != null && s.Open) Show(f); return true;
    }
    static PrintPaper? PaperFor(PlotState s, PlotPage p) => PapersOf(s.To).FirstOrDefault(x => x.Name == s.Paper) ?? PapersOf(s.To).Where(x => Math.Abs(Math.Min(x.W, x.H) - Math.Min(p.W, p.H)) < 2.5 && Math.Abs(Math.Max(x.W, x.H) - Math.Max(p.W, p.H)) < 2.5).OrderBy(x => Math.Abs(x.W + x.H - p.W - p.H)).FirstOrDefault();

    /// <summary>0 = closed, 1 = plot, 2 = pick a window in the drawing.</summary>
    async Task<int> PlotDialog(PlotState s)
    {
        int act = 0, page = 0, turn = 0; bool busy = true; var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; var printers = new List<string>(); if (OperatingSystem.IsWindows()) try { printers = Printer.Names(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException) { Say("The list of printers could not be read: " + e.Message); } if (s.To is not (PDF or PNG) && !printers.Contains(s.To)) s.To = PDF;
        ComboBox Cb(IEnumerable<string> o, string v) => new() { ItemsSource = o.ToArray(), SelectedItem = v, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; TextBox Tb(double x) => new() { Text = Ui.N(x, 4), FontSize = 12 };
        var what = Cb((sheet.Sheet != null ? new[] { ThisSheet } : Array.Empty<string>()).Concat(doc.P.Layouts.Count > 0 ? new[] { AllSheets, SomeSheets } : Array.Empty<string>()).Concat(doc.P.Sets.Select(x => "Set " + x.Name)).Concat(new[] { Shown_, Whole, Win_ }), s.What); if (what.SelectedItem == null) { s.What = Whole; Model_(s); what.SelectedItem = Whole; } var to = Cb(new[] { PDF, PNG }.Concat(printers), s.To); var paper = new ComboBox { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; var dir = Cb(new[] { "Auto", "Landscape", "Portrait" }, s.Dir); var scale = new ComboBox { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; var place = Cb(new[] { MidPage, FromCorner }, s.Place); var ink = Cb(new[] { "Colour", "Black" }, s.Ink); var dpi = Cb(new[] { "150", "300", "600" }, $"{s.Dpi}");
        TextBox w = Tb(s.W), h = Tb(s.H), mar = Tb(s.Margin), num = Tb(s.Num), dx = Tb(s.Dx), dy = Tb(s.Dy), cop = Tb(s.Copies); var open = new CheckBox { Content = "Open the file afterwards", IsChecked = s.Open, FontSize = 12, MinHeight = 24 }; var pick = Ui.Btn("Pick the window <", () => { }); var prop = Ui.Btn("Printer settings...", () => { }); var names = new StackPanel(); foreach (var l in doc.P.Layouts) { var c = new CheckBox { Content = l.Name, IsChecked = s.Names.Contains(l.Name), FontSize = 12, MinHeight = 22 }; c.IsCheckedChanged += (_, _) => { if (c.IsChecked == true) s.Names.Add(l.Name); else s.Names.Remove(l.Name); Later(); }; names.Children.Add(c); } var list = new ScrollViewer { Content = names, MaxHeight = 110 };
        Control F(string t, Control c) => Ui.Field(t, c); Control fw = F("Width (mm)", w), fh = F("Height (mm)", h), fs = F("Scale 1 :", num), fx = F("Offset right (mm)", dx), fy = F("Offset up (mm)", dy), fc = F("Copies", cop), fd = F("Resolution (dpi)", dpi), fr = F("Orientation", dir), fm = F("Margin (mm)", mar), fp = F("Place on the paper", place);
        var img = new Image { Stretch = Stretch.Uniform }; var note = Ui.Txt("", Ui.Dim); note.MinHeight = 34; var pageNo = Ui.Txt("", Ui.Dim); var back = Ui.Btn("<", () => { page--; Later(); }); var next = Ui.Btn(">", () => { page++; Later(); }); var pager = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { back, pageNo, next } };
        var left = Ui.Col(F("Printer or file", to), prop, F("What to plot", what), list, pick, F("Paper", paper), fw, fh, fr, fm, F("Scale", scale), fs, fp, fx, fy, F("Colour", ink), fd, fc, open); left.Spacing = 5;
        var ok = Ui.Btn("Plot", () => { }); ok.IsDefault = true; ok.Background = Ui.Accent; ok.Foreground = Ui.Bg; var no = Ui.Btn("Close", () => { }); no.IsCancel = true; var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } };
        var right = new DockPanel(); DockPanel.SetDock(row, Dock.Bottom); DockPanel.SetDock(note, Dock.Bottom); DockPanel.SetDock(pager, Dock.Bottom); right.Children.Add(row); right.Children.Add(note); right.Children.Add(pager); right.Children.Add(new Border { Background = PlanView.Br("#3A4048"), Padding = new(12), Margin = new(0, 0, 0, 6), Child = img }); var g = new Grid { ColumnDefinitions = new("340,16,*"), Margin = new(16) }; g.Children.Add(new ScrollViewer { Content = left, Padding = new(0, 0, 10, 0) }); Grid.SetColumn(right, 2); g.Children.Add(right);
        var win = new Window { Title = "Plot", Width = 940, Height = 640, MinWidth = 760, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Panel, Content = g }; 
        string Has(ComboBox c, IEnumerable<string> o, string v, string def) { var a = o.ToArray(); c.ItemsSource = a; if (!a.Contains(v)) v = a.Contains(def) ? def : a[0]; c.SelectedItem = v; return v; }
        void Fill()
        {
            busy = true; bool sh = s.Sheets, file = s.To is PDF or PNG; var own = PapersOf(s.To).Select(p => p.Name).ToList(); s.Paper = Has(paper, (sh ? new[] { SamePaper } : Array.Empty<string>()).Concat(own.Count > 0 ? own : Papers.Keys.OrderByDescending(k => k)).Append("Custom"), s.Paper, sh ? SamePaper : own.FirstOrDefault(p => p.StartsWith("A3")) ?? own.FirstOrDefault(p => p.StartsWith("A4")) ?? "A3"); s.Scale = Has(scale, sh ? new[] { "1:1", FitIt, "1:2", "1:4", OtherScale } : Sheets.Scales.Select(x => "1:" + Ui.N(x)).Prepend(FitIt).Append(OtherScale), s.Scale, sh ? "1:1" : FitIt);
            mar.Text = Ui.N(s.Margin, 4); list.IsVisible = s.What == SomeSheets; pick.IsVisible = s.What == Win_; fw.IsVisible = fh.IsVisible = s.Paper == "Custom"; fr.IsVisible = s.Paper != SamePaper; fm.IsVisible = !(sh && s.Paper == SamePaper && s.Scale == "1:1"); fs.IsVisible = s.Scale == OtherScale; fx.IsVisible = fy.IsVisible = s.Place == FromCorner; fd.IsVisible = s.To != PDF; fc.IsVisible = prop.IsVisible = !file; open.IsVisible = file; busy = false;
        }
        bool Read(bool all)
        {
            double N(TextBox t, string n) => Ui.Num(t.Text, out var q) ? q : throw new InvalidDataException($"{n}: enter a number."); try { if (fw.IsVisible) (s.W, s.H) = (N(w, "Width"), N(h, "Height")); if (fm.IsVisible) s.Margin = N(mar, "Margin"); if (fs.IsVisible) s.Num = N(num, "Scale"); if (fx.IsVisible) (s.Dx, s.Dy) = (N(dx, "Offset right"), N(dy, "Offset up")); if (fc.IsVisible) { var c = N(cop, "Copies"); if (c != Math.Floor(c) || c < 1 || c > 99) throw new InvalidDataException("Copies: a whole number from 1 to 99."); s.Copies = (int)c; } if (all && s.Sheets && SheetsOf(s).Count == 0) throw new InvalidDataException("Choose at least one layout."); if (all && s.What == Win_ && s.Area.IsEmpty()) throw new InvalidDataException("Pick the window first."); return true; } catch (InvalidDataException e) { Note(e.Message, true); return false; }
        }
        void Note(string t, bool bad) { note.Text = t; note.Foreground = bad ? Ui.Warn : Ui.Dim; } void Later() { if (busy) return; wait.Stop(); wait.Start(); }
        async Task Preview()
        {
            wait.Stop(); int me = ++turn; if (!Read(true)) { img.Source = null; return; } var l = SheetsOf(s); page = Math.Clamp(page, 0, Math.Max(0, l.Count - 1)); pager.IsVisible = l.Count > 1; back.IsEnabled = page > 0; next.IsEnabled = page < l.Count - 1; if (l.Count > 1) pageNo.Text = $"{page + 1} of {l.Count}: {l[page].Name}"; AreaOf(s);
            try { var (p, t, cut) = await MakePage(s, l.Count > 0 ? l[page] : null); if (me != turn) return; double z = Math.Min(1100 / Math.Max(p.W, p.H), 4); var b = ToPng(p, z * 25.4); using var ms = new MemoryStream(b); var was = img.Source as Bitmap; img.Source = new Bitmap(ms); was?.Dispose(); bool none = s.To is not (PDF or PNG) && PaperFor(s, p) == null; Note(t + (none ? ". This printer has no paper of that size: choose one of its own, or make a PDF" : ""), cut || none); } catch (InvalidDataException e) { if (me == turn) { img.Source = null; Note(e.Message, true); } }
        }
        void On(ComboBox c, Action<string> set) => c.SelectionChanged += (_, _) => { if (busy || c.SelectedItem is not string v) return; Read(false); set(v); Fill(); Later(); }; On(to, v => s.To = v); On(what, v => { bool was = s.Sheets; s.What = v; if (s.Sheets != was) { if (s.Sheets) Paper_(s); else Model_(s); } if (v == SomeSheets && s.Names.Count == 0 && sheet.Sheet is { } l) foreach (var c in names.Children.OfType<CheckBox>()) if ((string)c.Content! == l.Name) c.IsChecked = true; page = 0; }); On(paper, v => { if (s.Paper == SamePaper && v != SamePaper) (s.Scale, s.Margin) = (FitIt, 5); if (v == SamePaper) (s.Scale, s.Margin) = ("1:1", 0); s.Paper = v; }); On(dir, v => s.Dir = v); On(scale, v => s.Scale = v); On(place, v => s.Place = v); On(ink, v => s.Ink = v); On(dpi, v => s.Dpi = int.Parse(v, CultureInfo.InvariantCulture));
        foreach (var t in new[] { w, h, mar, num, dx, dy, cop }) t.TextChanged += (_, _) => Later(); open.IsCheckedChanged += (_, _) => s.Open = open.IsChecked == true; wait.Tick += async (_, _) => await Preview(); pick.Click += (_, _) => { Read(false); act = 2; win.Close(); }; ok.Click += (_, _) => { if (!Read(true)) return; AreaOf(s); act = 1; win.Close(); }; no.Click += (_, _) => win.Close();
        prop.Click += (_, _) => { if (!OperatingSystem.IsWindows()) return; try { if (Printer.Mode(s.To, s.ModeOf == s.To ? s.Mode : null, win.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, true) is { } m) (s.Mode, s.ModeOf) = (m, s.To); } catch (IOException e) { Note(e.Message, true); } };
        Fill(); win.Opened += async (_, _) => { busy = false; ok.Focus(); await Preview(); }; await win.ShowDialog(this); wait.Stop(); turn++; return act;
    }
    void RegisterPlot()
    {
        cmd.Add("PLOT", "PRINT -PLOT PLT", () => PlotNow(null)); cmd.Add("PLOTW", "", () => PlotNow(Win_)); cmd.Add("PLOTLAYOUT", "PUBLISH EXPORTPDF", () => { Need(doc.P.Layouts.Count > 0, "There is no layout yet. Use the + beside Model, or LAYOUT."); return PlotNow(sheet.Sheet != null && sheet.IsVisible ? ThisSheet : AllSheets); });
        cmd.Tips["PLOT"] = "Print or save as PDF, with a preview"; cmd.Tips["PLOTLAYOUT"] = "Sheets to PDF or printer"; cmd.Tips["PLOTW"] = "Pick a window of the drawing and plot it";
    }
}
