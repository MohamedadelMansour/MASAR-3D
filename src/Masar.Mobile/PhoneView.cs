using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Masar.App;
using Masar.Core;
namespace Masar.Mobile;

/// <summary>Opens and shows drawings and projects on a phone. It changes nothing in the files: it reads its own copy.</summary>
public sealed class PhoneView : UserControl
{
    const int Kept = 12; static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Masar", "Recent");
    readonly Doc doc = new(); readonly PlanView plan; readonly LayoutView sheet; readonly ProfileView profile; readonly Panel stage = new(); readonly Marks marks; readonly Fingers fingers = new();
    readonly TextBlock title = Ui.Txt("Masar", null, 15, true), busyText = Ui.Txt("", null, 15); readonly Button views; readonly Border panel, busy; readonly StackPanel body = new() { Spacing = 8, Margin = new(12, 0, 12, 12) }; readonly TextBlock head = Ui.Txt("", Ui.Accent, 15, true); readonly Panel start = new(); readonly Button measure, info;
    string at = "Model"; bool measuring, working; readonly List<Vtx> points = new(); Pt? touched; readonly List<string> notes = new(); ulong lastTap; Point lastAt;

    public PhoneView()
    {
        Prefs.Set("OSNAP", "end,mid,center,int,node"); plan = new(doc) { PickBox = 16, Reach = 24, IsHitTestVisible = false }; sheet = new(doc) { Hints = false, IsVisible = false, IsHitTestVisible = false }; profile = new(doc) { Hints = false, IsVisible = false, IsHitTestVisible = false }; marks = new(this) { IsHitTestVisible = false };
        stage.Children.AddRange(new Control[] { plan, sheet, profile, marks }); stage.RenderTransformOrigin = RelativePoint.TopLeft; var pad = new Border { Background = Brushes.Transparent }; pad.PointerPressed += (_, e) => { fingers.Down(e.Pointer.Id, e.GetPosition(pad), e.Timestamp); e.Pointer.Capture(pad); e.Handled = true; };
        pad.PointerMoved += (_, e) => { if (fingers.Move(e.Pointer.Id, e.GetPosition(pad)) is { } m) Slide(m.From, m.To, m.By); }; pad.PointerReleased += (_, e) => { var p = e.GetPosition(pad); if (fingers.Move(e.Pointer.Id, p) is { } m) Slide(m.From, m.To, m.By); var tap = fingers.Up(e.Pointer.Id, p, e.Timestamp); e.Pointer.Capture(null); if (fingers.Count == 0) Settle(); if (tap is { } t) Tap(t, e.Timestamp); };
        pad.PointerCaptureLost += (_, e) => { fingers.Lost(e.Pointer.Id); if (fingers.Count == 0) Settle(); }; pad.PointerWheelChanged += (_, e) => { var p = e.GetPosition(pad); Go(p, p, Math.Pow(1.2, e.Delta.Y)); };

        title.TextTrimming = TextTrimming.CharacterEllipsis; title.VerticalAlignment = VerticalAlignment.Center; title.Margin = new(10, 0); views = Big("Model ▾", Views); views.IsVisible = false; views.MaxWidth = 170; var bar = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Background = Ui.Panel }; var open = Big("Open", () => _ = Pick()); foreach (var (c, i) in new (Control, int)[] { (open, 0), (title, 1), (views, 2) }) { Grid.SetColumn(c, i); bar.Children.Add(c); }
        measure = Big("Measure", () => Mode(!measuring)); info = Big("Info", () => Mode(false)); var foot = new Grid { ColumnDefinitions = new("*,*,*,*,*"), Background = Ui.Panel }; int n = 0; foreach (var b in new[] { Big("Fit", Fit), info, measure, Big("Layers", Layers), Big("More", More) }) { b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Padding = new(2, 0); Grid.SetColumn(b, n++); foot.Children.Add(b); }
        var close = Big("×", Close); close.HorizontalAlignment = HorizontalAlignment.Right; head.VerticalAlignment = VerticalAlignment.Center; head.Margin = new(12, 0); var top = new Grid(); top.Children.Add(head); top.Children.Add(close);
        panel = new() { Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new(0, 1, 0, 0), CornerRadius = new(12, 12, 0, 0), VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false, Child = new DockPanel { Children = { top, new ScrollViewer { Content = body } } } }; DockPanel.SetDock(top, Dock.Top);
        var turning = new ProgressBar { Width = 180 };
        busy = new() { Background = Brush.Parse("#B015191F"), IsVisible = false, Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 14, Children = { turning, busyText } } }; busyText.HorizontalAlignment = HorizontalAlignment.Center;
        busy.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) turning.IsIndeterminate = busy.IsVisible; }; // moving while hidden it would use the battery
        var mid = new Panel { ClipToBounds = true, Background = Ui.Bg }; mid.Children.AddRange(new Control[] { stage, pad, start, panel, busy }); mid.SizeChanged += (_, e) => panel.MaxHeight = e.NewSize.Height * .55; var all = new DockPanel { Background = Ui.Panel, Children = { bar, foot, mid } }; DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); Content = all; Mode(false); Start();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); if (TopLevel.GetTopLevel(this) is { } t) t.BackRequested += Back; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { if (TopLevel.GetTopLevel(this) is { } t) t.BackRequested -= Back; base.OnDetachedFromVisualTree(e); }
    /// <summary>The back button closes what is open on the drawing before it leaves the program.</summary>
    void Back(object? s, RoutedEventArgs e) { if (panel.IsVisible) { Close(); e.Handled = true; } else if (measuring) { Mode(false); e.Handled = true; } else if (at != "Model") { Show("Model"); e.Handled = true; } }
    static Button Big(string s, Action a) { var b = new Button { Content = s, FontSize = 14, MinHeight = 48, MinWidth = 48, Padding = new(12, 0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center }; b.Click += (_, _) => a(); return b; }
    static Button Row(string s, Action a) { var b = Big(s, a); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Background = Ui.Line; b.Content = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8) }; return b; }

    // ---- the picture under the fingers ----
    void Go(Point from, Point to, double by) { if (sheet.IsVisible) sheet.Slide(from, to, by); else if (profile.IsVisible) profile.Slide(from, to, by); else plan.Slide(from, to, by); marks.InvalidateVisual(); }
    /// <summary>A light drawing follows the fingers itself; a heavy one is moved as a picture and drawn again when they leave.</summary>
    public void Slide(Point from, Point to, double by)
    {
        if (stage.RenderTransform == null && (profile.IsVisible || plan.IsVisible && plan.Took < 15)) { fingers.Clear(); Go(from, to, by); return; }
        var t = fingers.Total; stage.RenderTransform = new MatrixTransform(Matrix.CreateScale(t.By, t.By) * Matrix.CreateTranslation(t.To.X, t.To.Y));
    }
    void Settle() { var t = fingers.Total; fingers.Clear(); if (stage.RenderTransform == null) return; stage.RenderTransform = null; Go(default, t.To, t.By); }
    void Fit() { if (sheet.IsVisible) sheet.Whole(); else if (profile.IsVisible) { profile.Fit(); profile.InvalidateVisual(); } else plan.ZoomAll(); marks.InvalidateVisual(); }
    void Tap(Point p, ulong time)
    {
        bool twice = time - lastTap < 300 && Math.Abs(p.X - lastAt.X) + Math.Abs(p.Y - lastAt.Y) < 40; lastTap = twice ? 0 : time; lastAt = p; if (twice && !measuring) { Go(p, p, 2.5); return; } if (profile.IsVisible) { profile.Read(p); return; } if (sheet.IsVisible || start.IsVisible) return;
        var w = plan.W(p); if (measuring) { points.Add(plan.SnapNear(w) ?? Vtx.Of(w)); Measured(); return; } About(w);
    }

    // ---- information ----
    static string EN(Pt p, double? z = null) => FormattableString.Invariant($"E {p.X:0.000}\nN {p.Y:0.000}") + (z is { } h ? FormattableString.Invariant($"\nZ {h:0.000}") : "");
    void About(Pt w)
    {
        var off = doc.P.Layers.Where(l => !l.Visible).Select(l => l.Name).ToHashSet(); var sp = plan.ShowPoints ? doc.P.Points.Where(x => !off.Contains(x.Layer())).Select(x => (x: (SurveyPoint?)x, d: x.P().Dist(w) * plan.Scale)).Where(x => x.d < 22).OrderBy(x => x.d).Select(x => x.x).FirstOrDefault() : null; var e = sp == null ? plan.HitAll(w).FirstOrDefault() : null; touched = sp?.P() ?? w; string t, s;
        if (sp is { } q) { doc.Select(Array.Empty<Entity>(), false); (t, s) = ($"Point {q.Id}", EN(q.P(), q.Z) + (string.IsNullOrEmpty(q.Desc) ? "" : $"\nDescription: {q.Desc}")); }
        else if (e != null) { doc.Select(new[] { e }, false); var x = Reading.Describe(e).Split('\n', 2); (t, s) = (x[0], x[^1].Trim()); }
        else { doc.Select(Array.Empty<Entity>(), false); (t, s) = ("Place", EN(w)); }
        if (doc.Surf?.ElevationAt(touched.Value) is { } g) s += FormattableString.Invariant($"\n\nSurface level here: {g:0.000}"); if (doc.Calc is { } k && k.Al.Elems.Count > 0) { var (st, o) = k.Al.Project(touched.Value); if (Math.Abs(o) < 500) s += FormattableString.Invariant($"\n{k.Road.Name}: station {k.Al.Sta(st)}, offset {Math.Abs(o):0.000} {(Math.Abs(o) < 5e-4 ? "" : o < 0 ? "left" : "right")}") + (k.Pr.ZAt(st) is { } z ? FormattableString.Invariant($", design level {z:0.000}") : ""); }
        Open(t, new SelectableTextBlock { Text = s, FontSize = 14, TextWrapping = TextWrapping.Wrap }); marks.InvalidateVisual();
    }
    void Mode(bool m) { if (m && at != "Model") Show("Model"); measuring = m; points.Clear(); touched = null; measure.Foreground = m ? Ui.Accent : Brushes.White; info.Foreground = m ? Brushes.White : Ui.Accent; doc.Select(Array.Empty<Entity>(), false); if (m) Measured(); else Close(); marks.InvalidateVisual(); }
    void Measured()
    {
        string s = "Tap points on the drawing. Ends, middles, centres, crossings and survey points close to the finger are taken exactly."; if (points.Count == 1) s = EN(points[0].P(), points[0].Z);
        else if (points.Count > 1)
        {
            Vtx a = points[^2], b = points[^1]; double d = a.P().Dist(b.P()), sum = points.Zip(points.Skip(1), (x, y) => x.P().Dist(y.P())).Sum(); s = FormattableString.Invariant($"Distance: {d:0.000} m") + (d > 0 ? $"\nAzimuth: {Geo.Azimuth((b.P() - a.P()).Angle())}" : ""); if (a.Z is { } z0 && b.Z is { } z1) s += FormattableString.Invariant($"\nLevel difference: {z1 - z0:0.000} m") + (d > 0 ? FormattableString.Invariant($"  ({(z1 - z0) / d * 100:0.00}%)") : "");
            if (points.Count > 2) s += FormattableString.Invariant($"\nTotal length: {sum:0.000} m\nArea when closed: {Math.Abs(Geo.Area(points.Select(p => p.P()).ToList())):#,0.000} m²");
        }
        Open("Measure", new SelectableTextBlock { Text = s, FontSize = 14, TextWrapping = TextWrapping.Wrap }, Ui.Row(Big("Undo last", () => { if (points.Count > 0) points.RemoveAt(points.Count - 1); Measured(); }), Big("Clear", () => { points.Clear(); Measured(); }))); marks.InvalidateVisual();
    }

    // ---- panels ----
    void Open(string t, params Control[] c) { head.Text = t; body.Children.Clear(); body.Children.AddRange(c); panel.IsVisible = true; }
    void Close() { panel.IsVisible = false; if (measuring) { measuring = false; Mode(false); return; } touched = null; marks.InvalidateVisual(); }
    void Views()
    {
        var l = new List<Control> { Row("Model", () => { Show("Model"); }) }; l.AddRange(doc.P.Layouts.Select(x => Row("Layout: " + x.Name, () => Show(x.Name, 1)))); l.AddRange(doc.P.Roads.Select((r, i) => (r, i)).Where(x => x.r.Pis.Length > 1).Select(x => Row("Profile: " + x.r.Name, () => { doc.Activate(x.i); Show(x.r.Name, 2); }))); Mode(false); Open("Show", l.ToArray());
    }
    void Show(string name, int kind = 0)
    {
        at = name; panel.IsVisible = false; if (measuring) Mode(false); plan.IsVisible = kind == 0; sheet.IsVisible = kind == 1; profile.IsVisible = kind == 2; marks.IsVisible = kind == 0; ((TextBlock)(views.Content = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis })!).Text = name + " ▾"; if (kind == 1) sheet.Open(name); if (kind == 2) Dispatcher.UIThread.Post(() => { profile.Read(null); Fit(); }, DispatcherPriority.Background);
    }
    CheckBox Tick(string s, bool on, Action<bool> f) { var c = new CheckBox { Content = s, IsChecked = on, MinHeight = 32, Margin = new(0, 6), FontSize = 14, Padding = new(8, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center }; c.IsCheckedChanged += (_, _) => { f(c.IsChecked == true); plan.Redraw(); }; return c; }
    void Layers()
    {
        Mode(false); void All(bool v) { doc.Edit("Layers", p => { for (int i = 0; i < p.Layers.Count; i++) p.Layers[i] = p.Layers[i] with { Visible = v }; }); Layers(); }
        var l = new List<Control> { Tick("Survey points", plan.ShowPoints, v => plan.ShowPoints = v), Tick("Contours", plan.ShowContours, v => plan.ShowContours = v), Tick("Surface triangles", plan.ShowTin, v => plan.ShowTin = v), Tick("Grid", plan.ShowGrid, v => plan.ShowGrid = v), Ui.Txt("Layers of the drawing", Ui.Accent, 14, true), Ui.Row(Big("All on", () => All(true)), Big("All off", () => All(false))) };
        l.AddRange(doc.P.Layers.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(x => Tick(x.Name, x.Visible, v => doc.Edit("Layer", p => { int i = p.Layers.FindIndex(y => y.Name == x.Name); if (i >= 0) p.Layers[i] = p.Layers[i] with { Visible = v }; })))); Open("Layers", l.ToArray());
    }
    void More() { Mode(false); Open("More", Row("Find a survey point...", Find), Row("Recent files...", () => { Close(); Start(); }), Row("Add fonts (.shx, .ttf)...", () => _ = AddFonts()), Row("Notes about this file", () => Open("Notes", new SelectableTextBlock { Text = notes.Count == 0 ? "Nothing to report." : string.Join("\n\n", notes), FontSize = 14, TextWrapping = TextWrapping.Wrap })), Ui.Txt("Masar viewer " + typeof(PhoneView).Assembly.GetName().Version?.ToString(3), Ui.Dim, 12)); }
    void Find()
    {
        var b = new TextBox { Watermark = "Point number or description", FontSize = 15, MinHeight = 46 }; var list = new StackPanel { Spacing = 6 }; void Look() { list.Children.Clear(); var t = b.Text?.Trim() ?? ""; if (t == "") return; var r = doc.P.Points.Where(q => q.Id == t).Concat(doc.P.Points.Where(q => q.Id != t && (q.Id.StartsWith(t, StringComparison.OrdinalIgnoreCase) || q.Desc?.Contains(t, StringComparison.OrdinalIgnoreCase) == true))).Take(20).ToList(); if (r.Count == 0) list.Children.Add(Ui.Txt("No such point.", Ui.Dim, 14)); list.Children.AddRange(r.Select(q => Row($"{q.Id}   {q.Desc}", () => { Show("Model"); plan.Center = q.P(); plan.Scale = Math.Max(plan.Scale, 8); plan.Redraw(); About(q.P()); }))); }
        b.TextChanged += (_, _) => Look(); Open("Find a point", b, list);
    }

    // ---- files ----
    void Start()
    {
        start.Children.Clear(); var l = new StackPanel { Spacing = 8, Margin = new(16) }; l.Children.Add(Ui.Txt("Masar", null, 26, true)); l.Children.Add(new TextBlock { Text = "Opens Masar projects (.masar), AutoCAD drawings (.dwg, .dxf) and LandXML. View and measure; nothing is changed in the file.", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, FontSize = 13 }); var o = Row("Open a file...", () => _ = Pick()); o.Background = Brush.Parse("#2F6FD0"); l.Children.Add(o);
        if (!doc.Blank) l.Children.Add(Row("Back to the drawing", () => start.IsVisible = false)); var r = Recent(); if (r.Count > 0) l.Children.Add(Ui.Txt("Recent", Ui.Accent, 14, true)); foreach (var f in r) l.Children.Add(Row(f.Name, () => _ = Load(f.FullName))); start.Children.Add(new Border { Background = Ui.Bg, Child = new ScrollViewer { Content = l } }); start.IsVisible = true;
    }
    static List<FileInfo> Recent() { try { return Directory.Exists(Home) ? new DirectoryInfo(Home).GetFiles().Where(f => !f.Name.EndsWith(".part")).OrderByDescending(f => f.LastWriteTimeUtc).ToList() : new(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); } }
    async Task Pick() { if (working || TopLevel.GetTopLevel(this) is not { } t) return; try { var f = await t.StorageProvider.OpenFilePickerAsync(new() { Title = "Open", AllowMultiple = false }); if (f.Count > 0) await Bring_(f[0].Name, () => f[0].OpenReadAsync()); } catch (Exception e) { Failed(e); } }
    public void Bring(string name, Func<Task<Stream>> get) => _ = Bring_(name, get);
    /// <summary>Copies the file into the program, because the permission of the other program may end, and opens the copy.</summary>
    async Task Bring_(string name, Func<Task<Stream>> get)
    {
        if (working) return; try
        {
            working = true; Busy("Copying " + name); var to = Path.Combine(Home, Incoming.Safe(name)); await Task.Run(async () => { Directory.CreateDirectory(Home); using (var s = await get()) using (var d = File.Create(to + ".part")) await s.CopyToAsync(d); File.Move(to + ".part", to, true); File.SetLastWriteTimeUtc(to, DateTime.UtcNow); foreach (var old in Recent().Skip(Kept)) old.Delete(); });
            working = false; await Load(to);
        }
        catch (Exception e) { Failed(e); } finally { working = false; busy.IsVisible = false; }
    }
    void Busy(string s) { busyText.Text = s; busy.IsVisible = true; }
    public void Failed(Exception e) { if (e is OperationCanceledException) return; Prefs.Log(e); busy.IsVisible = working = false; Open("Could not open", new SelectableTextBlock { Text = e is OutOfMemoryException ? "The file needs more memory than this phone gives." : e.Message, FontSize = 14, TextWrapping = TextWrapping.Wrap }); }
    public async Task Load(string path)
    {
        if (working) return; working = true; var name = Path.GetFileName(path); try
        {
            Busy("Reading " + name); Close(); await Task.Delay(30); notes.Clear(); Fonts.Near(null); var first = new byte[200]; int got; using (var s = File.OpenRead(path)) got = s.ReadAtLeast(first, first.Length, false); var kind = Incoming.KindOf(first[..got], name); DxfReader.Result? r = null; Project? p = null; string text = "";
            switch (kind)
            {
                case FileKind.Masar: p = await Task.Run(() => { var x = Project.Load(path); x.Link(); return x; }); if (p.Blocks.Count(b => b.Source != null) is > 0 and var refs) notes.Add($"{refs} attached drawing(s) are not in the project file, so they are not shown."); break;
                case FileKind.Dwg:
                    var (f, one) = await Task.Run(() => { var d = DwgFile.Open(File.ReadAllBytes(path)); return (d, d.Read()); }); r = one; if (f.Metres != 1 && r.Entities.Count + r.Points.Count + r.Cogo.Count > 0) { var (u, said) = Reading.Sizes(f, r); busy.IsVisible = false; var order = Enumerable.Range(0, u.Length).OrderBy(x => x != said).ToArray(); int k = await Choose($"The file says: {f.Unit}. That is often only the setting of the template. Which size is right for the whole drawing?", order.Select(x => u[x].Text + (x == said && u[x].K == f.Metres ? "   (by the file)" : "")).ToArray()); if (k >= 0) k = order[k]; if (k < 0) return; Busy("Reading " + name); if (u[k].K != 1) r = await Task.Run(() => f.Read(u[k].K)); } break;
                case FileKind.Dxf: r = await Task.Run(() => DxfReader.Read(Doc.ReadText(path))); break;
                case FileKind.Xml: text = await Task.Run(() => Doc.ReadText(path)); break;
                default: throw new InvalidDataException($"{name} is not a Masar project, DWG, DXF or LandXML file.");
            }
            Busy("Preparing " + name);
            // surfaces and roads are computed beside the screen, or Android would say that the program does not respond
            var done = await Task.Run(() =>
            {
                var w = new Doc(); w.Load(p ?? new(), null);
                if (r != null)
                {
                    Reading.Into(w, r, r.Pictures, kind == FileKind.Dwg ? "DWG" : "DXF"); if (r.Skipped.Count > 0) notes.Add("Not supported and not shown: " + string.Join(", ", r.Skipped.OrderByDescending(k => k.Value).Take(20).Select(k => $"{k.Key} ({k.Value})")) + "."); notes.AddRange(r.Notes.Distinct().Take(20)); if (r.Pictures.Any(q => q.Data == null)) notes.Add("Pictures that are separate files are shown as frames only.");
                    if (Fonts.Missing(r.Entities.OfType<TextEnt>().Select(t => t.Font)).ToList() is { Count: > 0 } miss) notes.Add($"Fonts not on this phone: {string.Join(", ", miss.Take(20))}. Their texts use a substitute, so widths and special letters can differ. Add the files with More > Add fonts, then open the drawing again.");
                }
                if (kind == FileKind.Xml) notes.AddRange(Reading.Xml(w, text, 2.5).Notes); if (w.P.Layers.Any(l => l.Locked)) w.Edit("Unlock", q => { for (int i = 0; i < q.Layers.Count; i++) q.Layers[i] = q.Layers[i] with { Locked = false }; });
                w.JustRead(); foreach (var x in w.P.Roads) _ = w.Of(x).Cor; return w.Leave();
            });
            Show("Model"); doc.Enter(done);
            title.Text = name; views.IsVisible = true; start.IsVisible = false; File.SetLastWriteTimeUtc(path, DateTime.UtcNow); await Task.Delay(30); plan.ZoomAll(); if (notes.Count > 0) Open("Notes", new SelectableTextBlock { Text = string.Join("\n\n", notes), FontSize = 14, TextWrapping = TextWrapping.Wrap });
        }
        catch (Exception e) { Failed(e); } finally { working = false; busy.IsVisible = false; }
    }
    TaskCompletionSource<int>? choice;
    async Task<int> Choose(string q, string[] a) { choice = new(); void Done(int i) { choice?.TrySetResult(i); panel.IsVisible = false; } var c = new List<Control> { new TextBlock { Text = q, TextWrapping = TextWrapping.Wrap, FontSize = 14 } }; c.AddRange(a.Select((x, i) => Row(x, () => Done(i)))); Open("Drawing units", c.ToArray()); void Gone(object? s, AvaloniaPropertyChangedEventArgs e) { if (e.Property == IsVisibleProperty && !panel.IsVisible) choice?.TrySetResult(-1); } panel.PropertyChanged += Gone; try { return await choice.Task; } finally { panel.PropertyChanged -= Gone; choice = null; } }
    async Task AddFonts()
    {
        if (TopLevel.GetTopLevel(this) is not { } t) return; try
        {
            int n = 0; var bad = new List<string>(); foreach (var f in await t.StorageProvider.OpenFilePickerAsync(new() { Title = "Add fonts", AllowMultiple = true })) { var name = Incoming.Safe(f.Name); if (!Fonts.Usable(name)) { bad.Add($"{name}: not a font file"); continue; } using var m = new MemoryStream(); using (var s = await f.OpenReadAsync()) await s.CopyToAsync(m); if (name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)) try { ShxFont.Read(m.ToArray()); } catch (InvalidDataException e) { bad.Add($"{name}: {e.Message}"); continue; } Directory.CreateDirectory(Fonts.Own); await File.WriteAllBytesAsync(Path.Combine(Fonts.Own, name), m.ToArray()); n++; }
            if (n > 0) { Fonts.Reset(); plan.Redraw(); } if (n + bad.Count > 0) Open("Fonts", new TextBlock { Text = $"{n} font(s) added." + (n > 0 ? " Open the drawing again for exact positions." : "") + (bad.Count > 0 ? "\nNot added:\n" + string.Join("\n", bad) : ""), FontSize = 14, TextWrapping = TextWrapping.Wrap });
        }
        catch (Exception e) { Failed(e); }
    }

    /// <summary>The touched place and the measured line, over the drawing.</summary>
    sealed class Marks : Control
    {
        static readonly IPen Line = new Pen(Brush.Parse("#FFE14D"), 2).ToImmutable(), Ring = new Pen(Brush.Parse("#4DA3FF"), 2).ToImmutable(); readonly PhoneView v; public Marks(PhoneView p) => v = p;
        public override void Render(DrawingContext c) { if (v.touched is { } t) { var s = v.plan.S(t); c.DrawEllipse(null, Ring, s, 9, 9); } for (int i = 0; i < v.points.Count; i++) { var s = v.plan.S(v.points[i].P()); if (i > 0) c.DrawLine(Line, v.plan.S(v.points[i - 1].P()), s); c.DrawEllipse(Ui.Bg, Line, s, 4, 4); } }
    }
}
