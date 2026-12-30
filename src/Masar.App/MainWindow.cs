using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

public sealed partial class MainWindow : Window
{
    readonly Doc doc = new(); readonly PlanView plan; readonly CommandLine cmd; readonly ProfileView prof; readonly SectionView sect; readonly MassView mass; readonly View3D v3;
    readonly TextBox input = new() { FontSize = 13, FontFamily = new(Ar.Mono), MinHeight = 28, BorderThickness = new(0), Background = Brushes.Transparent }; readonly TextBlock prompt = Ui.Txt("Command:", Ui.Accent, 13), log = new() { FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Tag = Ar.Done }, coord = Ui.Txt("", Brushes.White), status = Ui.Txt("", Ui.Dim);
    readonly ScrollViewer logScroll; readonly List<string> lines = new(); readonly TabControl views, side; bool filling, closing, asking; string asked = "";

    public MainWindow()
    {
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Masar/Assets/masar.ico"))); Title = Prefs.App; Width = 1440; Height = 880; MinWidth = 900; MinHeight = 600; Background = Ui.Panel; WindowState = WindowState.Maximized;
        plan = new(doc); prof = new(doc); sect = new(doc); mass = new(doc); v3 = new(doc); cmd = new(doc, plan); Register(); RegisterSite(); RegisterGroups(); RegisterStyles(); RegisterCommon(); RegisterSurfaces(); RegisterPoints(); RegisterRoads(); RegisterRoads2(); RegisterAccept(); RegisterRevisions(); RegisterChecks(); RegisterPictures(); RegisterEconomy(); RegisterGis(); RegisterCorridor(); RegisterGrading(); RegisterParcels(); RegisterLayouts(); RegisterPlot(); RegisterSheets(); RegisterLinks(); RegisterPlans(); RegisterPipes(); RegisterRain(); RegisterJunctions(); RegisterMenus(); RegisterShell(); RegisterFiles();
        cmd.Prompt += s => { prompt.Text = asked = s; if (cmd.Waiting && views != null) { views.SelectedIndex = 0; if (sheet?.IsVisible == true) ShowLayout(null); } }; cmd.Log += Say; logScroll = new() { Content = log, Height = 58 };
        views = new() { Padding = new(0), ItemsSource = new[] { Tab("Plan", PlanPane()), Tab("3D", View3()), Tab("Profile", prof), Tab("Sections", Sections()), Tab("Volumes", Volumes()) } };
        side = new() { Padding = new(0), ItemsSource = new[] { Tab("Road", Scroll(RoadPane())), Tab("Surface", Scroll(SurfacePane())), Tab("Layers", Scroll(LayerPane())), Tab("Properties", Scroll(ObjectPane())), Tab("Points", Scroll(PointPane())) } };
        var cl = new DockPanel(); DockPanel.SetDock(prompt, Dock.Left); prompt.Margin = new(8, 0, 6, 0); cl.Children.Add(prompt); cl.Children.Add(input);
        var bottom = new StackPanel { Children = { new Border { Padding = new(8, 3), Child = logScroll, BorderBrush = Ui.Line, BorderThickness = new(0, 1, 0, 0) }, new Border { Child = cl, Background = Ui.Bg }, Status() } };
        mid = new Grid { ColumnDefinitions = new("245,4,*,4,355") }; int at = 0; foreach (var c in new Control[] { ToolPane(), new GridSplitter { Background = Ui.Line }, new Panel { Children = { views, start } }, new GridSplitter { Background = Ui.Line }, side }) { Grid.SetColumn(c, at++); c.ClipToBounds = true; mid.Children.Add(c); }
        var root = new DockPanel(); var rb = Ribbon(); if (Prefs.Get("TOOLSPACE", "On") == "Off") ShowTool(false); if (Prefs.Get("SIDEPANEL", "On") == "Off") ShowSide(false); DockPanel.SetDock(rb, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(rb); root.Children.Add(bottom); var fb = FileBar(); DockPanel.SetDock(fb, Dock.Top); root.Children.Add(fb); root.Children.Add(mid); layer = new Panel { Children = { root, suggest } }; Ar.Ltr(layer); Ar.Ltr(root, false); Ar.Ltr(suggest, false); Content = layer; Kids(root, rb, bottom, fb);
        suggest.Chosen += Chose; input.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) TextTyped(); }; input.LostFocus += (_, _) => suggest.Hide(); plan.Clicked += _ => input.Text = ""; plan.Hold = c => cmd.Hold(c, TypedText); plan.Tip = () => cmd.Tip(asked, TypedText, input.CaretIndex);
        plan.Moved += ShowCoord; doc.Changed += Fill; doc.SelChanged += FillObject; AddHandler(KeyDownEvent, Keys, RoutingStrategies.Tunnel); AddHandler(TextInputEvent, Typed, RoutingStrategies.Tunnel); side.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, side)) FillObject(); }; plan.AddHandler(PointerPressedEvent, (_, _) => input.Focus(), RoutingStrategies.Tunnel);
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter || e.Key == Key.Space && !(cmd.WantsText && (cmd.WantsWords || !string.IsNullOrEmpty(input.Text) && !cmd.IsOption(input.Text)))) { var s = Entered(TypedText); input.Text = ""; suggest.Hide(); e.Handled = true; cmd.Submit(s); } };
        Closing += OnClose; Opened += (_, _) => { input.Focus(); Fill(); FillTree(); if (doc.Path == null && !doc.HasModel && doc.P.Entities.Count == 0) StartPage(); Say("Ready."); };
    }

    /// <summary>The simple screen for children; only in that edition (Kids.cs).</summary>
    partial void Kids(DockPanel root, Control ribbon, Control bottom, Control fileBar);

    // ---- shell ----
    static TabItem Tab(string s, Control c) => new() { Header = s, Content = c, FontSize = 13, MinHeight = 30, Padding = new(12, 4) };
    static ScrollViewer Scroll(Control c) => new() { Content = new Border { Padding = new(12, 6, 14, 12), Child = c } };
    void Say(string s) { lines.Add(Ar.Show(s, false)); if (lines.Count > 200) lines.RemoveAt(0); log.Text = string.Join("\n", lines); Dispatcher.UIThread.Post(logScroll.ScrollToEnd, DispatcherPriority.Background); }
    Panel layer = null!;
    Control Status()
    {
        ToggleButton T(string s, bool on, Action<bool> f, string tip) { var b = new ToggleButton { Content = s, IsChecked = on, FontSize = 11, Padding = new(8, 1), MinHeight = 20 }; ToolTip.SetTip(b, tip); b.IsCheckedChanged += (_, _) => { f(b.IsChecked == true); plan.Redraw(); }; return b; }
        snapBtn = T("SNAP", true, v => plan.Snap = v, "Object snap (F3)"); orthoBtn = T("ORTHO", false, v => plan.Ortho = v, "Orthogonal mode (F8)");
        dynBtn = T("DYN", cmd.Dyn, v => { cmd.Dyn = v; Prefs.Set("DYN", v ? "On" : "Off"); suggest.Hide(); anchor = null; plan.Retrack(); }, "Dynamic input at the cursor (F12)");
        var r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { ScaleMenu(), snapBtn, SnapMenu(), orthoBtn, dynBtn, (cycBtn = T("CYCLE", plan.Cycling, SetCycling, "Selection cycling: a list when objects lie on top of each other (Ctrl+W)")), T("GRID", true, v => plan.ShowGrid = v, "Grid"), T("TIN", false, v => plan.ShowTin = v, "Surface triangles"), T("CONTOURS", true, v => plan.ShowContours = v, "Contours"), T("POINTS", true, v => plan.ShowPoints = v, "Survey points"), FollowToggle() } };
        var d = new DockPanel { Margin = new(8, 3), LastChildFill = true }; DockPanel.SetDock(r, Dock.Right); d.Children.Add(r); DockPanel.SetDock(coord, Dock.Left); d.Children.Add(coord); status.Margin = new(20, 0, 8, 0); status.TextWrapping = TextWrapping.NoWrap; d.Children.Add(status); return d;
    }
    /// <summary>Small arrow next to SNAP: which object snaps are on.</summary>
    Button SnapMenu()
    {
        var col = Ui.Col(Ui.Head("Object snaps")); var boxes = PlanView.SnapKinds.Select(k => new CheckBox { Content = k.Name, IsChecked = plan.SnapModes.Contains(k.Kind), FontSize = 12, MinHeight = 24 }).ToArray();
        for (int i = 0; i < boxes.Length; i++) { var (b, k) = (boxes[i], PlanView.SnapKinds[i].Kind); b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) plan.SnapModes.Add(k); else plan.SnapModes.Remove(k); Prefs.Set("OSNAP", string.Join(",", plan.SnapModes)); }; col.Children.Add(b); }
        col.Children.Add(Ui.Row(Ui.Btn("All", () => { foreach (var b in boxes) b.IsChecked = true; }), Ui.Btn("None", () => { foreach (var b in boxes) b.IsChecked = false; })));
        var f = new Flyout { Content = col, Placement = PlacementMode.Top }; f.Opened += (_, _) => boxes[0].Focus(); f.Closed += (_, _) => { plan.Redraw(); input.Focus(); }; var btn = new Button { Content = "▾", FontSize = 11, Padding = new(5, 1), MinHeight = 20, Flyout = f }; ToolTip.SetTip(btn, "Choose object snaps (OSNAP)");
        cmd.Add("OSNAP", "OS", () => { f.ShowAt(btn); return Task.CompletedTask; }); return btn;
    }
    ToggleButton snapBtn = null!, orthoBtn = null!;
    bool coordDue; void ShowCoord() { if (coordDue) return; coordDue = true; Dispatcher.UIThread.Post(() => { coordDue = false; Coord(); }, DispatcherPriority.Render); }
    void Coord()
    {
        var p = plan.Cursor; coord.Text = FormattableString.Invariant($"E {p.X:0.000}   N {p.Y:0.000}   Z {(doc.Surf?.ElevationAt(p.P())?.ToString("0.00", Geo.Inv) ?? "-")}"); if (plan.UcsOn) { var u = plan.ToUcs(p); coord.Text += FormattableString.Invariant($"   |  UCS X {u.X:0.000}  Y {u.Y:0.000}"); }
        if (doc.Calc is { Al.Elems.Count: > 0 } k) { var (s, o) = k.Al.Project(p.P()); status.Text = FormattableString.Invariant($"{k.Road.Name}:  sta {k.Al.Sta(s)}   offset {Math.Abs(o):0.00} {(o < 0 ? "L" : "R")}"); } else status.Text = "";
    }
    void Keys(object? s, KeyEventArgs e)
    {
        bool c = e.KeyModifiers.HasFlag(KeyModifiers.Control), box = FocusManager?.GetFocusedElement() is TextBox t && t != input;
        if (c && e.Key == Key.Tab && files.Count > 1) { e.Handled = true; GoFile((at + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? files.Count - 1 : 1)) % files.Count); }
        else if (e.Key == Key.Space && !box && (plan.CycleLasso() || e.KeyModifiers.HasFlag(KeyModifiers.Shift) && plan.CycleHover())) e.Handled = true;
        else if (!box && DynKey(e)) e.Handled = true;
        else if (sheet.IsVisible && views.SelectedIndex == 0 && !box && !cmd.Busy && (e.Key == Key.Escape && string.IsNullOrEmpty(input.Text) && sheet.Escape() || e.Key == Key.Delete && string.IsNullOrEmpty(input.Text))) { if (e.Key == Key.Delete) sheet.Delete(); e.Handled = true; }
        else if (e.Key == Key.Escape && !box) { input.Text = ""; suggest.Hide(); bool idle = !cmd.Busy && !plan.AreaOn; cmd.Cancel(); if (idle && ctx != null) Focus_(null); e.Handled = true; }
        else if (e.Key == Key.F3) { snapBtn.IsChecked = !snapBtn.IsChecked; e.Handled = true; } else if (e.Key == Key.F8) { orthoBtn.IsChecked = !orthoBtn.IsChecked; e.Handled = true; } else if (e.Key == Key.F12) { dynBtn.IsChecked = !dynBtn.IsChecked; e.Handled = true; }
        else if (e.Key == Key.Delete && !box && string.IsNullOrEmpty(input.Text)) { if (doc.Sel.Count + doc.SelPts.Count > 0) cmd.Run("ERASE"); e.Handled = true; }
        else if (c && !box && e.Key is Key.Z or Key.Y && c && !box) { cmd.Run(e.Key == Key.Z ? "UNDO" : "REDO"); e.Handled = true; }
        else if (c && e.Key == Key.F4) { e.Handled = true; input.Focus(); cmd.Run("CLOSE"); } else if (c && !box && e.Key == Key.W) { SetCycling(!plan.Cycling); e.Handled = true; } else if (c && e.Key == Key.D1) { ShowSide(true); side.SelectedIndex = 3; e.Handled = true; }
        else if (c && !box && !cmd.Busy && e.Key is Key.C or Key.X && c && !box && !cmd.Busy && string.IsNullOrEmpty(input.SelectedText)) { cmd.Run(e.Key == Key.X ? "CUTCLIP" : e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "COPYBASE" : "COPYCLIP"); e.Handled = true; }
        else if (c && !box && !cmd.Busy && e.Key == Key.V && clip != null && string.IsNullOrEmpty(input.Text)) { cmd.Run("PASTECLIP"); e.Handled = true; }
        else if (c && e.Key == Key.P) { e.Handled = true; input.Focus(); if (!cmd.Busy) cmd.Run("PLOT"); }
        else if (c && e.Key is Key.S or Key.O or Key.N && c) { e.Handled = true; input.Focus(); cmd.Run(e.Key == Key.S ? "SAVE" : e.Key == Key.O ? "OPEN" : "NEW"); }
        else if (c && !box && e.Key == Key.A) { var off = doc.P.Layers.Where(l => !l.Visible || l.Locked).Select(l => l.Name).ToHashSet(); if (!cmd.Busy) { doc.Select(doc.P.Entities.Where(doc.Usable), false); if (plan.ShowPoints) doc.SelectPoints(doc.P.Points.Where(q => !off.Contains(q.Layer()) && doc.Shown(q))); } else if (cmd.IsOption("ALL")) cmd.Submit("ALL"); e.Handled = true; }
    }
    void Typed(object? s, TextInputEventArgs e) { if (FocusManager?.GetFocusedElement() is TextBox or ComboBox || string.IsNullOrWhiteSpace(e.Text)) return; input.Focus(); input.Text += e.Text; input.CaretIndex = input.Text!.Length; e.Handled = true; }

    // ---- centre panes ----
    Control View3()
    {
        var s = new Slider { Minimum = 1, Maximum = 10, Value = 2, Width = 160 }; var t = Ui.Txt("Vertical ×2.0"); s.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) { v3.Exag = s.Value; t.Text = $"Vertical ×{s.Value.ToString("0.0", Geo.Inv)}"; v3.InvalidateVisual(); } };
        var g = new Grid(); g.Children.Add(v3); g.Children.Add(new Border { Background = Ui.Panel, CornerRadius = new(4), Padding = new(10, 2), Margin = new(10), HorizontalAlignment = Ar.On ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { t, s } } }); return g;
    }
    readonly Slider secSlider = new() { Minimum = 0, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 420 }; readonly TextBlock secText = Ui.Txt("");
    Control Sections()
    {
        void Go(int i) { if (sect.Cur == null) return; sect.Index = Math.Clamp(i, 0, doc.Calc!.Cor!.Sections.Count - 1); secSlider.Value = sect.Index; secText.Text = $"{sect.Index + 1} / {doc.Calc.Cor.Sections.Count}"; sect.Fit(); sect.InvalidateVisual(); }
        var goTo = new TextBox { Width = 120, Height = 26, MinHeight = 0, Padding = new(6, 4), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Watermark = "Go to station" }; goTo.KeyDown += (_, e) => { if (e.Key != Key.Enter || doc.Calc?.Cor is not { } c) return; e.Handled = true; double? s; try { s = doc.Calc.Al.Read(goTo.Text); } catch (InvalidDataException x) { Say(x.Message); return; } if (s is { } at) Go(Enumerable.Range(0, c.Sections.Count).MinBy(i => Math.Abs(c.Sections[i].S - at))); else Say("Enter a station such as 1250.5 or 1+250.5."); };
        secSlider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty && !filling) Go((int)Math.Round(secSlider.Value)); };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(10, 4), Children = { Ui.Btn("Previous", () => Go(sect.Index - 1)), secSlider, Ui.Btn("Next", () => Go(sect.Index + 1)), secText, goTo } }; var d = new DockPanel(); DockPanel.SetDock(bar, Dock.Bottom); d.Children.Add(bar); d.Children.Add(sect); return d;
    }
    readonly ListBox volList = new() { FontFamily = new(Ar.Mono), FontSize = 12, Background = Ui.Bg }; readonly TextBlock volSum = Ui.Txt("", null, 14);
    static string VRow(params string[] s) => Ar.Row(string.Concat(s.Select(x => Ar.Pad(x, 14))));
    Control Volumes()
    {
        var head = new TextBlock { Text = VRow("Station", "Cut m²", "Fill m²", "Cut m³", "Fill m³", "Cum cut", "Cum fill", "Mass"), FontFamily = volList.FontFamily, FontSize = 12, Foreground = Ui.Dim, Margin = new(12, 4) }; Ar.Ltr(head); Ar.Ltr(volList);
        var g = new Grid { RowDefinitions = new("Auto,2*,4,Auto,3*"), Background = Ui.Bg }; volSum.Margin = new(12, 8); var sp = new GridSplitter { Background = Ui.Line, ResizeDirection = GridResizeDirection.Rows }; int i = 0; foreach (var c in new Control[] { volSum, mass, sp, head, volList }) { Grid.SetRow(c, i++); g.Children.Add(c); } return g;
    }

    // ---- side panes ----
    readonly ComboBox roadBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 }; NumTable piT = null!, pviT = null!; readonly List<Action> fills = new(); readonly TextBlock roadInfo = Ui.Txt("", Ui.Dim), roadWarn = Ui.Txt("", Ui.Warn), noRoad = Ui.Txt("No road yet. Home > Alignment draws one by its PIs, or makes it from lines, arcs and polylines.", Ui.Dim); readonly StackPanel roadBody = new() { Spacing = 5 };
    Control RoadField(string label, Func<Road, double> get, Func<Road, double, Road> set, double min = double.MinValue) =>
        FieldBox(label, s => { if (!Ui.Num(s, out var d) || d < min) return false; doc.SetRoad(label, r => set(r, d)); return true; }, () => doc.Road is { } r ? Ui.N(get(r), 4) : "");
    /// <summary>Field whose baseline always comes from the model, so undo and edits elsewhere show up immediately.</summary>
    Control FieldBox(string label, Func<string, bool> commit, Func<string> get)
    {
        var b = new TextBox { FontSize = 12, MinHeight = 24, Padding = new(6, 3) }; void Go() { var t = b.Text ?? ""; if (filling || t == get()) return; if (!commit(t)) Say($"{label}: \"{t}\" is not a valid value."); b.Text = get(); }
        b.LostFocus += (_, _) => Go(); b.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } else if (e.Key == Key.Escape) { b.Text = get(); e.Handled = true; } }; fills.Add(() => { var s = get(); if (b.Text != s) b.Text = s; }); return Ui.Field(label, b);
    }
    readonly StackPanel simpleSec = new() { Spacing = 5 }; readonly TextBlock customSec = Ui.Txt("");
    Control RoadPane()
    {
        roadBox.SelectionChanged += (_, _) => { if (!filling) doc.Activate(roadBox.SelectedIndex); };
        piT = new(new[] { "Easting", "Northing", "Radius", "Ls in", "Ls out" }, new[] { 3, 3, 2, 2, 2 }, r => { if (r.Count < 2) { Say("An alignment needs at least two PIs."); return; } if (r.Any(x => x[2] < 0 || x[3] < 0 || x[4] < 0)) { Say("Radius and spiral length cannot be negative."); return; } doc.SetRoad("Edit PIs", q => q with { Pis = r.Select((x, i) => { bool one = r.Count == q.Pis.Length && q.Pis[i].LsOut == null && x[4] == q.Pis[i].Ls; return new Pi(x[0], x[1], x[2], x[3]) { LsOut = one || x[4] == x[3] ? null : x[4] }; }).ToArray() }); });
        pviT = new(new[] { "Station", "Elevation", "Curve L" }, new[] { 2, 3, 2 }, r => { if (r.Any(x => x[2] < 0)) { Say("Curve length cannot be negative."); return; } doc.SetRoad("Edit PVIs", q => q with { Pvis = r.Select(x => new Pvi(x[0], x[1], x[2])).OrderBy(p => p.S).ToArray() }); });
        Road S(Road r, Func<Assembly, Assembly> f) => r with { Section = f(r.Section) };
        simpleSec.Children.AddRange(new Control[] { RoadField("Lane width (m)", r => r.Section.LaneWidth, (r, v) => S(r, a => a with { LaneWidth = v }), .1), RoadField("Lane slope (%)", r => r.Section.LaneSlope, (r, v) => S(r, a => a with { LaneSlope = v })), RoadField("Shoulder width (m)", r => r.Section.ShoulderWidth, (r, v) => S(r, a => a with { ShoulderWidth = v }), 0), RoadField("Shoulder slope (%)", r => r.Section.ShoulderSlope, (r, v) => S(r, a => a with { ShoulderSlope = v })), RoadField("Pavement depth (m)", r => r.Section.Pavement, (r, v) => S(r, a => a with { Pavement = v }), 0) }); fills.Add(() => { var m = doc.Road?.Section; bool own = m?.Right != null || m?.Left != null; simpleSec.IsVisible = !own; customSec.IsVisible = own; if (own) customSec.Text = string.Join("\n", new[] { true, false }.Select(r => $"{(r ? "Right" : "Left")}: " + string.Join(", ", m!.Parts(r).Select(p => $"{p.Name} {Ui.N(p.W)}")))); });
        roadBody.Children.AddRange(new Control[] {
            FieldBox("Name", s => { if (s.Trim().Length == 0) return false; doc.SetRoad("Rename road", r => r with { Name = s.Trim() }); return true; }, () => doc.Road?.Name ?? ""), roadInfo, roadWarn,
            Ui.Head("Horizontal alignment (PIs)"), piT, Ui.Head("Design profile (PVIs)"), pviT, Ui.Row(Ui.Btn("Add PVI", AddPvi), Ui.Btn("Best fit", () => cmd.Run("PROFILEFIT")), Ui.Btn("Suggest", () => cmd.Run("SUGGEST"))),
            Ui.Head("Design settings"), RoadField("Start station", r => r.Start, (r, v) => r with { Start = v }), RoadField("Design speed (km/h)", r => r.Speed, (r, v) => r with { Speed = v }, 20), RoadField("Maximum grade (%)", r => r.MaxGrade, (r, v) => r with { MaxGrade = v }, 0), RoadField("Section interval (m)", r => r.Interval, (r, v) => r with { Interval = v }, .5), RoadField("Interval on curves", r => r.CurveInterval, (r, v) => r with { CurveInterval = v }, 0), RoadField("Fill factor", r => r.FillFactor, (r, v) => r with { FillFactor = v }, .01),
            Ui.Head("Typical section"), simpleSec, customSec, Ui.Row(Ui.Btn("Edit section...", () => cmd.Run("ASSEMBLY")), Ui.Btn("Regions...", () => cmd.Run("REGION")), Ui.Btn("Superelevation...", () => cmd.Run("SUPERELEVATION"))),
            RoadField("Cut slope (H : 1V)", r => r.Section.CutSlope, (r, v) => S(r, a => a with { CutSlope = v }), .01), RoadField("Fill slope (H : 1V)", r => r.Section.FillSlope, (r, v) => S(r, a => a with { FillSlope = v }), .01), RoadField("Ditch depth (m)", r => r.Section.DitchDepth, (r, v) => S(r, a => a with { DitchDepth = v }), 0), RoadField("Ditch width (m)", r => r.Section.DitchWidth, (r, v) => S(r, a => a with { DitchWidth = v }), 0), RoadField("Maximum reach (m)", r => r.Section.MaxReach, (r, v) => S(r, a => a with { MaxReach = v }), 5) });
        return Ui.Col(roadBox, noRoad, roadBody);
    }
    async void AddPvi()
    {
        if (doc.Calc is not { } k) return; var r = await Dlg.Form(this, "Add PVI", null, new Dlg.F("Station (m)", Ui.N((k.Al.Start + k.Al.End) / 2, 2)), new Dlg.F("Elevation", Ui.N(k.GroundLine.FirstOrDefault(g => !double.IsNaN(g.Z)).Z, 2)), new Dlg.F("Curve length (m)", "0"));
        if (r == null) return; double[] v = r.Select(x => { Ui.Num(x, out var d); return d; }).ToArray(); if (v[0] < k.Al.Start - 1e-6 || v[0] > k.Al.End + 1e-6 || v[2] < 0) { Say("The station must be on the alignment and the curve length cannot be negative."); return; } doc.SetRoad("Add PVI", q => q with { Pvis = q.Pvis.Append(new(v[0], v[1], v[2])).OrderBy(p => p.S).ToArray() });
    }
    readonly TextBlock surfInfo = Ui.Txt(""), surfWarn = Ui.Txt("", Ui.Warn);
    Control SurfacePane()
    {
        Control F(string l, Func<Project, double> g, Action<Project, double> s, double min) => FieldBox(l, t => { if (!Ui.Num(t, out var v) || v < min) return false; doc.Edit(l, p => s(p, v)); return true; }, () => Ui.N(g(doc.P), 4));
        return Ui.Col(Ui.Head("Current surface"), surfInfo, surfWarn, Ui.Row(Ui.Btn("Build from points", () => cmd.Run("SURFACE")), Ui.Btn("Remove surface", () => doc.Edit("Remove surface", p => { p.SurfaceOn = false; p.Imported = null; p.Edits.Clear(); p.SurfaceName = p.SurfaceLines = null; if (p.SurfaceGroup == Project.NoPoints) p.SurfaceGroup = null; })), Ui.Btn("New surface", () => cmd.Run("CREATESURFACE"))), Ui.Head("Settings"),
            F("Minor contour (m)", p => p.Minor, (p, v) => p.Minor = v, .001), F("Major contour (m)", p => p.Major, (p, v) => p.Major = v, .001), F("Max triangle edge (0 = off)", p => p.MaxEdge, (p, v) => p.MaxEdge = v, 0), Ui.Txt("Breaklines and the boundary are polylines in the drawing: select them, then use Home > Surfaces > Add breaklines or Add boundary.", Ui.Dim), editHead, editList, Ui.Head("Other surfaces"), Ui.Txt("Click a name to make it the current surface. The roads always use the current one.", Ui.Dim, 11), saved, Ui.Row(Ui.Btn("Save copy", () => cmd.Run("SURFSAVE")), Ui.Btn("Import LandXML", () => cmd.Run("SURFIMPORT")), Ui.Btn("Import DEM", () => cmd.Run("DEM"))));
    }
    readonly StackPanel layers = new() { Spacing = 2 }; static readonly string[] Palette = { "#FFFFFF", "#FF5555", "#FFD84D", "#5BE07A", "#4DDCF0", "#5B9BFF", "#E07BFF", "#FF9A4D", "#9AA5B1" };
    Control LayerPane()
    {
        var add = Ui.Btn("New layer", async () => { var r = await Dlg.Form(this, "New layer", null, new Dlg.F("Name", "", null, false)); if (r == null || r[0].Trim() is not { Length: > 0 } n) return; if (doc.P.Layers.Any(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) { Say($"Layer \"{n}\" already exists."); return; } doc.Edit("New layer", p => p.Layers.Add(new(n, Palette[p.Layers.Count % Palette.Length]))); doc.Current = n; FillLayers(); });
        return Ui.Col(Ui.Txt("Click a name to make it current. Click the colour to change it.", Ui.Dim), layers, Ui.Row(add, Ui.Btn("Rename current", RenameLayer), Ui.Btn("Move selection to current", () => { if (doc.Sel.Count == 0) return; var s = new HashSet<Entity>(doc.Sel, ReferenceEqualityComparer.Instance); doc.Edit("Change layer", p => { for (int i = 0; i < p.Entities.Count; i++) if (s.Contains(p.Entities[i])) p.Entities[i] = p.Entities[i] with { Layer = doc.Current }; }); })));
    }
    async void RenameLayer()
    {
        var was = doc.Current; if (was == "0") { Say("Layer 0 cannot be renamed; click another layer first."); return; } var r = await Dlg.Form(this, "Rename layer", null, new Dlg.F("Name", was, null, false)); if (r == null || r[0].Trim() is not { Length: > 0 } n || n == was) return; if (doc.P.Layers.Any(l => l.Name != was && l.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) { Say($"Layer \"{n}\" already exists."); return; }
        Entity E(Entity e) => e.Layer == was ? e with { Layer = n } : e;
        doc.Edit("Rename layer", p => { for (int i = 0; i < p.Layers.Count; i++) if (p.Layers[i].Name == was) p.Layers[i] = p.Layers[i] with { Name = n }; for (int i = 0; i < p.Entities.Count; i++) p.Entities[i] = E(p.Entities[i]); for (int i = 0; i < p.Points.Count; i++) if (p.Points[i].On == was) p.Points[i] = p.Points[i] with { On = n }; for (int i = 0; i < p.Blocks.Count; i++) if (p.Blocks[i].Items.Any(e => e.Layer == was)) p.Blocks[i] = p.Blocks[i] with { Items = p.Blocks[i].Items.Select(E).ToArray() }; p.Link(); }); doc.Current = n; FillLayers();
    }
    void FillLayers()
    {
        layers.Children.Clear(); if (!filling) { filling = true; layerBox.SelectedItem = doc.Current; filling = false; }
        for (int i = 0; i < doc.P.Layers.Count; i++)
        {
            int k = i; var l = doc.P.Layers[i]; void Set(Layer n) => doc.Edit("Layer", p => p.Layers[k] = n); var g = new Grid { ColumnDefinitions = new("26,*,Auto,Auto,24") };
            var c = new Button { Background = PlanView.Br(l.Color), Width = 18, Height = 18, Padding = new(0) }; c.Click += (_, _) => Set(l with { Color = Palette[(Array.IndexOf(Palette, l.Color) + 1) % Palette.Length] });
            var n = new Button { Content = l.Name + (l.Name == doc.Current ? "  (current)" : ""), Background = Brushes.Transparent, FontSize = 12, FontWeight = l.Name == doc.Current ? FontWeight.Bold : FontWeight.Normal, Padding = new(4, 2), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left }; n.Click += (_, _) => { doc.Current = l.Name; FillLayers(); };
            CheckBox K(string s, bool v, Func<bool, Layer> f) { var b = new CheckBox { Content = s, IsChecked = v, FontSize = 11, MinWidth = 0, Margin = new(4, 0) }; b.IsCheckedChanged += (_, _) => Set(f(b.IsChecked == true)); return b; }
            var on = K("On", l.Visible, v => l with { Visible = v }); var lk = K("Lock", l.Locked, v => l with { Locked = v }); var x = new Button { Content = "×", Background = Brushes.Transparent, Padding = new(5, 0), IsEnabled = l.Name != "0" };
            x.Click += (_, _) => { if (doc.P.Entities.Any(e => e.Layer == l.Name) || doc.P.Points.Any(q => q.Layer() == l.Name)) Say($"Layer \"{l.Name}\" still has objects; move or erase them first."); else doc.Edit("Delete layer", p => p.Layers.RemoveAt(k)); };
            int j = 0; foreach (var q in new Control[] { c, n, on, lk, x }) { Grid.SetColumn(q, j++); g.Children.Add(q); } layers.Children.Add(g);
        }
    }
    static string Describe(Entity e)
    {
        string V(Vtx v) => FormattableString.Invariant($"E {v.X:0.000}  N {v.Y:0.000}") + (v.Z is { } z ? FormattableString.Invariant($"  Z {z:0.000}") : ""); return $"{Kind(e)}\nLayer: {e.Layer}\n{(e.Color is { } cl ? $"Colour: {cl}\n" : "")}\n" + e switch
        {
            LineEnt l => FormattableString.Invariant($"{V(l.A)}\n{V(l.B)}\n\nLength: {l.A.P().Dist(l.B.P()):0.000} m\nAzimuth: {Geo.Azimuth((l.B.P() - l.A.P()).Angle())}"),
            PolyEnt p => (p.Name != null ? $"Name: {p.Name}\n" : "") + FormattableString.Invariant($"Role: {p.Role}\nVertices: {p.V.Length}\nLength: {p.Length():0.000} m\n") + (p.Closed ? FormattableString.Invariant($"Area: {Geo.Area(p.V.Select(v => v.P()).ToList()):#,0.000} m²\n") : "") + "\n" + string.Join("\n", p.V.Take(40).Select(V)),
            CircleEnt c => FormattableString.Invariant($"{V(c.C)}\nRadius: {c.R:0.000}\nArea: {Math.PI * c.R * c.R:#,0.000} m²"), ArcEnt a => FormattableString.Invariant($"{V(a.C)}\nRadius: {a.R:0.000}\nLength: {a.R * a.Sweep:0.000} m"), TextEnt t => $"{V(t.P)}\nHeight: {Ui.N(t.H)}\n\n{t.Text}", PointEnt p => V(p.P), HatchEnt h => FormattableString.Invariant($"Loops: {h.Loops.Length}\nArea: {AreaOf(h):#,0.000} m²"), InsertEnt i => FormattableString.Invariant($"Name: {i.Block}\n{V(i.P)}\nScale: {i.S:0.####}{(i.Flip ? " (mirrored)" : "")}\nRotation: {i.Angle * 180 / Math.PI:0.####}°\nObjects: {i.Items.Length}"),
            MTextEnt m => $"{V(m.P)}\nHeight: {Ui.N(m.H)}\n\n{m.Text}", DimEnt d => $"{d.Kind}: {d.Label()}\nText height: {Ui.N(d.H)}", ParcelEnt a => FormattableString.Invariant($"Number: {a.Number}\nName: {a.Name}\nArea: {a.Area():#,0.000} m²\nPerimeter: {a.Perimeter():0.000} m\nSides: {a.V.Length}\nNote: {a.Note}"), ImageEnt i => FormattableString.Invariant($"{i.Picture}\n{V(i.P)}\nWidth: {i.Width():0.###} m\nHeight: {i.Height():0.###} m\nFade: {i.Fade:0}%"), SplineEnt s => $"Points: {s.V.Length}\n\n" + string.Join("\n", s.V.Take(40).Select(V)), _ => ""
        };
    }
    static string Kind(Entity e) => e switch { LineEnt => "Line", PolyEnt { Role: PolyRole.Breakline } => "Breakline", PolyEnt { Role: PolyRole.Boundary } => "Boundary", PolyEnt { Role: PolyRole.Hole } => "Surface hole", PolyEnt { Name: not null } => "Feature line", ParcelEnt => "Parcel", PolyEnt => "Polyline", CircleEnt => "Circle", ArcEnt => "Arc", PointEnt => "Point", HatchEnt => "Hatch", InsertEnt => "Block", MTextEnt => "Paragraph", DimEnt => "Dimension", SplineEnt => "Spline", ImageEnt => "Picture", _ => "Text" };

    void Fill()
    {
        if (doc.Path != lastPath && (lastPath = doc.Path) != null) Remember(doc.Path!); ShowFiles(); filling = true; try
        {
            layerBox.ItemsSource = doc.P.Layers.Select(l => l.Name).ToList(); layerBox.SelectedItem = doc.Current;
            Title = $"{(doc.Dirty ? "* " : "")}{NameOf(files[at])} - {Prefs.App}"; roadBox.ItemsSource = doc.P.Roads.Select(r => r.Name).ToList(); roadBox.SelectedIndex = doc.Road == null ? -1 : doc.Active; roadBody.IsVisible = roadBox.IsVisible = doc.Road != null; noRoad.IsVisible = doc.Road == null; foreach (var f in fills) f(); FillLayers(); FillPoints();
            var c = doc.Calc; var cor = c?.Cor;
            if (c != null)
            {
                piT.Set(c.Road.Pis.Select(p => new[] { p.X, p.Y, p.R, p.Ls, p.Out() }).ToList()); pviT.Set(c.Road.Pvis.Select(p => new[] { p.S, p.Z, p.L }).ToList()); roadInfo.Text = $"Length {Ui.N(c.Al.End - c.Al.Start, 2)} m   ({c.Al.Range()})";
                var w = c.Al.Errors.Concat(c.Road.Pvis.Length > 0 ? c.Pr.Errors : new()).Concat(cor?.Warnings.Except(c.Al.Errors) ?? (c.Road.Pvis.Length > 1 && c.CorridorError is { } ce && !c.Pr.Errors.Contains(ce) ? new[] { ce } : Array.Empty<string>())).Concat(c.Checks).Distinct().ToList(); roadWarn.Text = string.Join("\n", w.Select(x => "• " + x)); roadWarn.IsVisible = w.Count > 0;
            }
            secSlider.Maximum = Math.Max(0, (cor?.Sections.Count ?? 1) - 1); if (sect.Cur != null) { secSlider.Value = sect.Index; secText.Text = $"{sect.Index + 1} / {cor!.Sections.Count}"; } sect.Fit(); sect.InvalidateVisual(); mass.Fit(); mass.InvalidateVisual();
            volSum.Text = cor == null ? c?.CorridorError ?? "Create an alignment first." : FormattableString.Invariant($"Cut {cor.Cut:#,0} m³     Fill {cor.Fill:#,0} m³     Net {cor.Cut - cor.Fill * c!.Road.FillFactor:+#,0;-#,0;0} m³") + (cor.Warnings.Count > 0 ? "\n" + string.Join("\n", cor.Warnings) : ""); volSum.Foreground = cor is { Warnings.Count: 0 } ? Brushes.White : Ui.Warn;
            string Q(double v, string f = "#,0.0") => v.ToString(f, Geo.Inv); volList.ItemsSource = cor?.Volumes.Select(v => VRow(doc.Calc!.Al.Sta(v.S), Q(v.CutA, "0.00"), Q(v.FillA, "0.00"), Q(v.Cut), Q(v.Fill), Q(v.CumCut), Q(v.CumFill), Q(v.Mass))).ToList();
            if (doc.Surf is { } s) { var t = s.Stats(); surfInfo.Text = (doc.P.SurfaceName ?? "Ground") + FormattableString.Invariant($"\nPoints: {t.Points:#,0}\nTriangles: {t.Triangles:#,0}\nElevation: {t.MinZ:0.00} to {t.MaxZ:0.00}\nPlan area: {t.Area2D:#,0} m²\nSurface area: {t.Area3D:#,0} m²") + (doc.P.Imported != null ? "\nSource: fixed triangles (imported or copied)" : ""); } else surfInfo.Text = $"Not built. {doc.P.Points.Count} survey point(s) loaded.";
            var sw = (doc.SurfError is { } se ? new[] { se } : Array.Empty<string>()).Concat(doc.Surf?.Warnings ?? new()).ToList(); surfWarn.Text = string.Join("\n", sw.Select(x => "• " + x)); surfWarn.IsVisible = sw.Count > 0;
        }
        finally { filling = false; }
    }

    // ---- files ----
    static FilePickerFileType T(string n, params string[] p) => new(Ar.T(n)) { Patterns = p };
    async Task<string?> Open(string title, params FilePickerFileType[] t) => (await StorageProvider.OpenFilePickerAsync(new() { Title = Ar.T(title), FileTypeFilter = t })).FirstOrDefault()?.TryGetLocalPath();
    async Task<List<string>> OpenMany(string title, params FilePickerFileType[] t) => (await StorageProvider.OpenFilePickerAsync(new() { Title = Ar.T(title), AllowMultiple = true, FileTypeFilter = t })).Select(x => x.TryGetLocalPath()).OfType<string>().ToList();
    async Task<string?> SaveTo(string title, string name, string ext, string kind, params FilePickerFileType[] more) => (await StorageProvider.SaveFilePickerAsync(new() { Title = Ar.T(title), SuggestedFileName = name, DefaultExtension = ext, FileTypeChoices = more.Prepend(T(kind, "*." + ext)).ToArray() }))?.TryGetLocalPath();
    static FilePickerFileType TxtFile => T("Text file", "*.txt"); static bool IsTxt(string f) => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase); static FilePickerFileType OtherText(string ext) => ext == "txt" ? T("CSV file", "*.csv") : TxtFile;
    async Task<string?> Folder(string title) => (await StorageProvider.OpenFolderPickerAsync(new() { Title = Ar.T(title) })).FirstOrDefault()?.TryGetLocalPath();
    string Base => (doc.Path ?? files[at].From) is { } f ? Path.GetFileNameWithoutExtension(f) : "project";
    static bool IsDwg(string p) => p.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase);
    async Task<bool> Save(bool ask) { var p = ask ? null : doc.Path; p ??= await SaveTo("Save project", Base, "masar", "Masar project", T("AutoCAD 2013 drawing", "*.dwg")); if (p == null) return false; OnlyHere(p); if (IsDwg(p)) return await SaveDwg(p); doc.P.Save(p); doc.MarkSaved(p); Say("Saved " + p); return true; }
    async Task<bool> Safe() { if (!doc.Dirty) return true; return await Dlg.Ask(this, "Unsaved changes", $"Save the changes to {NameOf(files[at])} first?", "Save", "Don't save", "Cancel") switch { 0 => await Save(false) && !doc.Dirty, 1 => true, _ => false }; }
    /// <summary>DWG files this session wrote itself; any other existing file is replaced only after a clear warning.</summary>
    readonly HashSet<string> written = new(StringComparer.OrdinalIgnoreCase);
    async Task<bool> SaveDwg(string f)
    {
        f = Path.GetFullPath(f);
        while (File.Exists(f) && !written.Contains(f))
        {
            var a = await Dlg.Ask(this, "Replace this drawing?", $"{Path.GetFileName(f)} was not written by Masar in this session. Replacing it loses what Masar does not keep: blocks, dimensions as dimensions, layouts and paper space, linetypes, xrefs, and all Civil 3D objects.", "Use another name", "Replace it", "Cancel"); if (a == 1) break;
            if (a != 0 || await SaveTo("Save as DWG", Path.GetFileNameWithoutExtension(f) + "-masar", "dwg", "AutoCAD 2013 drawing") is not { } g) { Say("The DWG was not saved."); return false; } OnlyHere(g); f = Path.GetFullPath(g);
        }
        var p = doc.P; var s = doc.Surf; var roads = p.Roads.Select(r => (r, doc.Of(r).Cor)).ToList(); bool tin = plan.ShowTin, model = doc.HasModel; bool pages = false; if (p.Layouts.Count > 0) { sheet.Commit(); p = doc.P; var a = await Dlg.Ask(this, "Layouts in the DWG", $"The project has {p.Layouts.Count} layout(s). They can go into the DWG as paper space with real viewports, so the scales and hidden layers stay. If AutoCAD reports a problem, save again with the drawing only.", "With layouts", "Drawing only", "Cancel"); if (a is not (0 or 1)) { Say("The DWG was not saved."); return false; } pages = a == 0; } double cross = 0; int lines = roads.Sum(r => r.Cor?.Sections.Count ?? 0);
        if (lines > 10000)
        {
            int few = roads.Sum(r => r.Cor is { } c ? Export.Crossing(c, 10).Count() : 0); var a = await Dlg.Ask(this, "Long corridors in the DWG", $"The corridors have {lines:#,0} lines across. All of them make a large DWG that takes long to save and to open in AutoCAD. The light one has a line across every 10 m, and its lines along the road leave out only points that lie on a straight within 0.1 mm.", $"Light ({few:#,0} lines across)", $"All ({lines:#,0})", "Cancel"); if (a is not (0 or 1)) { Say("The DWG was not saved."); return false; } if (a == 0) cross = 10;
        }
        Say($"Writing {Path.GetFileName(f)}..."); var edges = doc.JunctionLines(); Func<SheetChart, List<Entity>>? charts = null; if (pages) { var drawn = p.Layouts.SelectMany(l => l.Charts).Distinct().ToDictionary(c => c, doc.Chart); charts = c => drawn[c]; } var pics = PicturesFor(p, f); var b = await Task.Run(() => DwgSave.Plan(p, s, roads, tin, charts, edges, pics.Name, cross)); if (b.Length > 5_000_000) await Task.Run(() => GC.Collect(2, GCCollectionMode.Aggressive, true, true)); // gives the memory of the save back to Windows
        var tmp = f + ".tmp"; try { await File.WriteAllBytesAsync(tmp, b); File.Move(tmp, f, true); } finally { if (File.Exists(tmp)) File.Delete(tmp); } written.Add(f); await WritePictures(pics.Out); if (pics.Out.Count > 0) Say($"{pics.Out.Count} picture(s) written to the folder {Path.GetFileName(Path.GetDirectoryName(pics.Out[0].File)!)}; send it along with the DWG.");
        if (p.Blocks.Where(x => x.Source != null && x.Items.Length == 0).Select(x => x.Name).ToList() is { Count: > 0 } lost) Say($"Warning: these references are not loaded, so the DWG has nothing of them: {string.Join(", ", lost)}.");
        if (!model && ReferenceEquals(p, doc.P)) doc.MarkSaved(f); Say($"Saved {f} (AutoCAD 2013 format, metres)." + (model ? " The DWG holds plain drawing objects only. Save the project as .masar too, to keep survey points, surfaces, roads, blocks and dimensions editable." : "")); return true;
    }
    static bool Drawing(string p) => p.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase);
    public async void OpenPath(string p)
    {
        try { await OpenOne(p); } catch (OperationCanceledException) { Say("*Cancel*"); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException) { Say($"Could not open {p}: {e.Message}"); }
    }
    void OnClose(object? s, WindowClosingEventArgs e) { input.Focus(); if (closing || !AnyDirty) return; e.Cancel = true; if (asking) return; asking = true; Dispatcher.UIThread.Post(AskClose); }
    async void AskClose() { try { if (!await Quiet()) return; if (await SafeAll(_ => true)) { closing = true; Close(); } } catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException) { Say("Could not save: " + x.Message); } finally { asking = false; } }
    public void OnCrash(Exception e)
    {
        string where; try
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Prefs.Folder); Directory.CreateDirectory(d); where = Path.Combine(d, "recovery.masar"); doc.P.Save(where); File.WriteAllText(Path.Combine(d, "error.txt"), e.ToString()); int n = 1;
            foreach (var f in files) if (f.State is { Dirty: true } q) q.P.Save(Path.Combine(d, $"recovery-{++n}.masar")); where = "A recovery copy was saved to " + where + (n > 1 ? $", and {n - 1} more beside it for the other open files" : "");
        }
        catch (Exception x) { where = "The recovery copy could not be saved: " + x.Message; }
        Say($"Unexpected error: {e.Message}. {where}");
    }
    void Report(string what, List<string> bad) { Say(what); if (bad.Count > 0) _ = Dlg.Ask(this, "Some rows were skipped", $"{bad.Count} row(s) could not be read:\n\n" + string.Join("\n", bad.Take(30)) + (bad.Count > 30 ? $"\n... and {bad.Count - 30} more" : ""), "Close"); }
    /// <summary>The drawing in metres; the person confirms the unit when the file names another one.</summary>
    async Task<(DxfReader.Result, double)> InMetres(DwgFile file, DxfReader.Result r)
    {
        if (file.Metres == 1 || r.Entities.Count + r.Points.Count + r.Cogo.Count == 0) return (r, 1);
        // the unit in the file is often just the template's, so the person sees what each choice means
        var b = Core.Box.Of(r.Entities.Take(200000).Select(e => e.Bounds()).Where(x => !x.IsEmpty()).SelectMany(x => new Pt[] { new(x.X0, x.Y0), new(x.X1, x.Y1) }).Concat(r.Points.Select(q => new Pt(q.P.X, q.P.Y))).Concat(r.Cogo.Select(q => new Pt(q.E, q.N)))); double w = b.X1 - b.X0, h = b.Y1 - b.Y0;
        var u = new (string N, double K)[] { ("Metres", 1), ("Centimetres", .01), ("Millimetres", .001), ("Feet", .3048), ("Inches", .0254) }; string Text((string N, double K) x) => $"{x.N}: {Ui.N(w * x.K, 2)} x {Ui.N(h * x.K, 2)} m"; var said = u.FirstOrDefault(x => x.K == file.Metres); if (said.N == null || Math.Max(w, h) * said.K < 5) said = u[0];
        var a = await Dlg.Form(this, "Drawing units", $"The file says: {file.Unit}. That is often only the template's setting, so choose the line whose drawing size is right. Masar works in metres.", new Dlg.F("One drawing unit is", Text(said), u.Select(Text).ToArray())) ?? throw new OperationCanceledException(); var k = u.First(x => Text(x) == a[0]).K; return (k == 1 ? r : await Task.Run(() => file.Read(k)), k);
    }
    /// <summary>Brings a DWG or DXF into the project; fresh starts a new project, once the file has been read.</summary>
    async Task AddDrawing(string f, bool fresh)
    {
        bool dwg = IsDwg(f); DxfReader.Result r; bool texts = true; Fonts.Near(Path.GetDirectoryName(Path.GetFullPath(f)));
        if (dwg)
        {
            Say($"Reading {Path.GetFileName(f)}..."); var (file, one) = await Task.Run(() => { var d = DwgFile.Open(File.ReadAllBytes(f)); return (d, d.Read()); }); r = one; texts = file.CogoTexts;
            (r, _) = await InMetres(file, r);
        }
        else r = DxfReader.Read(Doc.ReadText(f));
        var pics = await FindPictures(r.Pictures, Path.GetDirectoryName(Path.GetFullPath(f))); if (fresh) { Loaded_(new(), null, f); Remember(f); } var rest = r.Points.Where((_, i) => !r.Own.ContainsKey(i)).ToList(); var draw = r.Drawing().ToList(); bool hasZ = rest.Any(q => q.P.Z != 0), had = doc.P.Points.Count > 0; int renumbered = 0; var src = dwg ? "DWG" : "DXF";
        doc.Edit("Import " + src, p => { foreach (var l in r.Layers) if (p.Layers.All(x => x.Name != l.Name)) p.Layers.Add(l); var to = Pictures.Merge(p, pics); p.Entities.AddRange(draw.Select(to)); foreach (var l in r.Sheets) { var n = l.Name; for (int i = 2; p.Layouts.Any(q => q.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); i++) n = $"{l.Name} ({i})"; p.Layouts.Add(l with { Name = n, Notes = l.Notes.Select(to).ToArray() }); } renumbered = r.AddCogo(p) + r.AddOwn(p); if (hasZ) { long id = long.Parse(CommandLine.NextId(p)); p.Points.AddRange(rest.Select(q => new SurveyPoint((id++).ToString(), q.P.Y, q.P.X, q.P.Z, src) { On = q.Layer == "0" ? null : q.Layer })); } else p.Entities.AddRange(rest.Select(q => new PointEnt(new(q.P.X, q.P.Y)) { Layer = q.Layer })); });
        if (fresh) doc.JustRead();
        Say($"Imported {draw.Count} objects from {Path.GetFileName(f)}" + (r.Own.Count > 0 ? $", {r.Own.Count} survey points saved by Masar with their numbers and descriptions" + (renumbered > 0 && r.Cogo.Count == 0 ? $" ({renumbered} got new numbers because theirs were already used)" : "") : "") + (hasZ ? $" and {rest.Count} survey points" : rest.Count > 0 ? $"; {rest.Count} POINT objects have no elevation and came in as drawing points" : "") + (r.Skipped.Count > 0 ? ". Not supported and skipped: " + string.Join(", ", r.Skipped.OrderByDescending(k => k.Value).Take(12).Select(k => $"{k.Key} ({k.Value})")) + (r.Skipped.Count > 12 ? ", ..." : "") : "."));
        if (r.Sheets.Count > 0) Say($"{r.Sheets.Count} layout(s) came with their windows and scales: {string.Join(", ", r.Sheets.Take(8).Select(l => l.Name))}{(r.Sheets.Count > 8 ? ", ..." : "")}. Compare one of them with the drawing before you plot."); foreach (var x in r.Notes.Distinct().Take(8)) Say("Note: " + x);
        if (r.Cogo.Count > 0)
        {
            int noZ = r.Cogo.Count(q => q.Z == null), zero = r.Cogo.Count(q => q.Z == 0), named = r.Cogo.Count(q => q.Desc != "" || q.Name != "");
            Say($"{r.Cogo.Count} Civil 3D (COGO) points read, numbers {r.Cogo[0].Number} to {r.Cogo[^1].Number}: number, easting, northing, elevation, layer" + (named > 0 ? $", and name or description for {named}" : "") + ". Next: Home > Surfaces > Build from survey points." + (renumbered > 0 ? $" {renumbered} got new numbers because theirs were already used in this project." : ""));
            if (noZ > 0) Say($"Warning: {noZ} COGO point(s) have no elevation, so they are left out of the surface."); if (zero > 0 && zero < r.Cogo.Count) Say($"Warning: {zero} COGO point(s) have elevation 0.00. Check them before building a surface."); if (!texts) Say("Warning: the names and descriptions of the COGO points could not be read.");
        }
        if (r.Skipped.TryGetValue(Cogo.Entity, out var lost)) Say($"Warning: {lost} Civil 3D (COGO) point(s) could not be read from this file. In Civil 3D export them with Export Points or LandXML.");
        if (r.Skipped.Where(k => k.Key.StartsWith("AECC", StringComparison.OrdinalIgnoreCase) && k.Key != Cogo.Entity).Sum(k => k.Value) is > 0 and var civil) Say($"Warning: {civil} other Civil 3D object(s) (surfaces, alignments, labels) cannot be read from a DWG. In Civil 3D use Export to LandXML, or Export Civil 3D Drawing for plain objects.");
        if (Fonts.Missing(r.Entities.OfType<TextEnt>().Select(t => t.Font)).ToList() is { Count: > 0 } miss) Say($"Warning: fonts not found on this computer: {string.Join(", ", miss.Take(10))}. Their texts use a substitute. Add the files with FONTS, then import the drawing again for exact positions.");
        plan.ZoomAll();
    }
    void Need(bool ok, string msg) { if (!ok) throw new InvalidDataException(msg); }

    void Register()
    {
        cmd.Add("QUIT", "EXIT", () => { Dispatcher.UIThread.Post(Close); return Task.CompletedTask; });
        cmd.Add("NEW", "QNEW", () => { NewFile(); return Task.CompletedTask; }); cmd.Add("SAVE", "QSAVE", () => Save(false)); cmd.Add("SAVEAS", "", () => Save(true)); cmd.Add("DEMO", "", async () => { Loaded_(Demo.Create(), null); Say("Demo site loaded. The terrain is synthetic, not real survey data."); await Task.CompletedTask; });
        cmd.Add("OPEN", "", async () => { foreach (var p in await OpenMany("Open", T("Masar project or drawing", "*.masar", "*.dwg", "*.dxf"))) try { await OpenOne(p); } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException) { Say($"Error: could not open {p}: {e.Message}"); } });
        cmd.Add("IMPORTPOINTS", "IP CREATEPOINTIMPORTFROMFILE", async () =>
        {
            if (await Open("Survey points", T("Point files", "*.csv", "*.txt", "*.pts", "*.xyz"), T("All files", "*.*")) is not { } f) return; var txt = Doc.ReadText(f); var show = string.Join("\n", txt.Split('\n').Where(l => l.Trim().Length > 0).Take(4).Select(l => l.Trim())); var r = await Dlg.Form(this, "Import points", "First rows of the file:\n" + show + "\n\nP = number, N = northing, E = easting, Z = elevation, D = description, X = skip\nFor another order, type it in the last field.", new("Column order", Prefs.Get("PT_FMT", "PNEZD") is var pf && PointFile.Formats.Contains(pf) ? pf : "PNEZD", PointFile.Formats), new("Other order (optional)", PointFile.Formats.Contains(pf) ? "" : pf, null, false)); if (r == null) return; var fmt = PointFile.Format(r[1].Trim() == "" ? r[0] : r[1]); Prefs.Set("PT_FMT", fmt);
            var (pts, bad) = PointFile.Read(txt, fmt); Need(pts.Count > 0, "No points could be read with that column order." + (bad.Count > 0 ? " First one: " + bad[0] : "")); doc.Edit("Import points", p => { p.Points.AddRange(pts); var nw = pts.Select(q => q.Id).ToHashSet(); Survey.ApplyKeys(p, q => q.On == null && nw.Contains(q.Id)); }); plan.ZoomAll(); Report($"{pts.Count} points imported. Next: Home > Surfaces > Build from survey points.", bad);
        });
        cmd.Add("IMPORTDXF", "", async () => { if (await Open("Import DXF", T("DXF drawing", "*.dxf")) is { } f) await AddDrawing(f, false); });
        cmd.Add("IMPORTDWG", "DWG", async () => { if (await Open("Import DWG", T("AutoCAD drawing", "*.dwg")) is { } f) await AddDrawing(f, false); });
        cmd.Add("IMPORTXML", "", async () => { if (await Open("Import LandXML", T("LandXML", "*.xml", "*.landxml")) is not { } f) return; var text = Doc.ReadText(f); var (pts, m, n) = LandXml.Read(text); var (roads, notes) = LandXml.ReadRoads(text); var (lots, lotNotes) = LandXml.ReadParcels(text); notes.AddRange(lotNotes); var (nets, netNotes) = LandXml.ReadPipes(text); notes.AddRange(netNotes); Need(pts.Count + roads.Count + lots.Count + nets.Count > 0 || m != null, "The file has no points, TIN surface or alignment that can be read." + (notes.Count > 0 ? " " + string.Join(" ", notes) : "")); roads = roads.Select((r, i) => r with { Name = roads.Take(i).Any(q => q.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) ? FreeRoad($"{r.Name} ({i + 1})") : FreeRoad(r.Name) }).ToList(); int had = doc.P.Roads.Count; doc.Edit("Import LandXML", p => { foreach (var q in nets) { var nm = q.Name; for (int i = 2; p.Networks.Any(x => x.Name.Equals(nm, StringComparison.OrdinalIgnoreCase)); i++) nm = $"{q.Name} {i}"; p.Networks.Add(q with { Name = nm }); } p.Points.AddRange(pts); p.Roads.AddRange(roads); if (lots.Count > 0) { SiteTools.Layer(p, PcLayer, PcColor); p.Entities.AddRange(lots.Select(x => x with { Layer = PcLayer, H = LotH, Paper = LotMm })); } if (m != null) { p.Imported = m; p.SurfaceOn = true; p.Edits.Clear(); } }); if (roads.Count > 0) doc.Activate(had); plan.ZoomAll(); if (roads.Count > 0) Say($"{roads.Count} alignment(s): {string.Join(", ", roads.Select(r => $"{r.Name}{(r.Pvis.Length > 1 ? " with profile" : "")}"))}."); if (lots.Count > 0) Say($"{lots.Count} parcel(s)."); if (nets.Count > 0) Say($"{nets.Count} pipe network(s) with {nets.Sum(n => n.P.Length)} pipe(s)."); Report($"Imported {pts.Count} points" + (m == null ? "." : $" and surface \"{n}\" with {m.T.Length / 3} triangles."), notes); });
        async Task Out(string title, string name, string ext, string kind, Func<string> make, bool bom = false) { var s = make(); if (await SaveTo(title, name, ext, kind, ext == "csv" ? new[] { TxtFile } : Array.Empty<FilePickerFileType>()) is not { } f) return; if (ext == "csv" && IsTxt(f)) s = s.Replace(',', '\t'); await File.WriteAllTextAsync(f, s, new System.Text.UTF8Encoding(bom)); Say("Exported " + f); }
        cmd.Add("EXPORTDXF", "", () => Out("Export plan", Base + "-plan", "dxf", "DXF drawing", () => Export.Plan(doc.P, doc.Surf, doc.P.Roads.Select(r => (r, doc.Of(r).Cor)), plan.ShowTin, doc.JunctionLines())));
        cmd.Add("EXPORTDWG", "SAVEDWG", async () => { if (await SaveTo("Save as DWG", Base + "-plan", "dwg", "AutoCAD 2013 drawing") is { } f) await SaveDwg(f); });
        cmd.Add("FONTS", "", async () =>
        {
            var used = doc.P.Entities.OfType<TextEnt>().GroupBy(t => t.Font).OrderByDescending(g => g.Count()).ToList(); string Row(string? n, int c) => $"{n?.TrimStart('*').Replace("|b", " bold").Replace("|i", " italic") ?? "(program font)"}: {c} text(s), " + (Fonts.Missing(new[] { n }).ToList() is { Count: > 0 } m ? "NOT FOUND: " + string.Join(", ", m) : "found");
            if (await Dlg.Ask(this, "Fonts", (used.Count == 0 ? "The drawing has no texts." : string.Join("\n", used.Select(g => Row(g.Key, g.Count())))) + "\n\nMasar looks in Windows, AutoCAD / Civil 3D, the drawing's folder, and the fonts you add here (.shx, .ttf, .otf, .ttc).", "Add font files...", "Close") != 0) return;
            var pick = await StorageProvider.OpenFilePickerAsync(new() { Title = Ar.T("Add fonts"), AllowMultiple = true, FileTypeFilter = new[] { T("Fonts", "*.shx", "*.ttf", "*.otf", "*.ttc", "*.SHX", "*.TTF", "*.OTF", "*.TTC") } }); var bad = new List<string>(); int n = 0;
            foreach (var f in pick.Select(x => x.TryGetLocalPath()).OfType<string>())
            {
                if (!Fonts.Usable(f)) { bad.Add($"{Path.GetFileName(f)}: not a font file"); continue; } if (f.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)) try { ShxFont.Read(File.ReadAllBytes(f)); } catch (InvalidDataException e) { bad.Add($"{Path.GetFileName(f)}: {e.Message}"); continue; }
                Directory.CreateDirectory(Fonts.Own); var to = Path.Combine(Fonts.Own, Path.GetFileName(f)); if (Path.GetFullPath(f) != Path.GetFullPath(to)) File.Copy(f, to, true); n++;
            }
            if (n > 0) { Fonts.Reset(); plan.InvalidateVisual(); } if (n > 0 || bad.Count > 0) Say($"{n} font(s) added." + (bad.Count > 0 ? " Not added: " + string.Join("; ", bad) : ""));
        });
        cmd.Add("TEXTFONT", "STYLE", async () =>
        {
            const string own = "(program font)"; var sel = doc.Sel.OfType<TextEnt>().ToList(); var now = (sel.Count > 0 ? sel[0].Font : doc.Font) ?? own; var names = doc.P.Entities.OfType<TextEnt>().Select(t => t.Font).OfType<string>().Append(now).Where(x => x != own).Distinct().OrderBy(x => x).ToList();
            var all = names.Prepend(own).Concat(Fonts.Index().Keys.OrderBy(x => x).Where(x => !names.Contains(x, StringComparer.OrdinalIgnoreCase))).ToArray();
            var a = await Dlg.Form(this, "Text font", sel.Count > 0 ? $"For the {sel.Count} selected text(s)." : "For new texts. Select texts first to change them instead.", new Dlg.F("Font", now, all)); if (a == null || a[0] == "") return; var font = a[0] == own ? null : a[0]; doc.Font = font; if (sel.Count == 0 && font == null && TextLooks.Of(doc.P, TextLooks.Text).Font != null) doc.Edit("Text font", p => p.Texts.RemoveAll(t => t.Kind == TextLooks.Text));
            if (sel.Count > 0) { var set = sel.ToHashSet<Entity>(ReferenceEqualityComparer.Instance); doc.Edit("Text font", p => { for (int i = 0; i < p.Entities.Count; i++) if (set.Contains(p.Entities[i])) p.Entities[i] = ((TextEnt)p.Entities[i]) with { Font = font }; }); } Say($"Text font: {a[0]}" + (sel.Count > 0 ? $", {sel.Count} text(s) changed." : " for new texts."));
        });
        cmd.Add("EXPORTSHEETS", "", () => Out("Export profile and sections", Base + "-sheets", "dxf", "DXF drawing", () => { Need(doc.Road != null, "Create an alignment first."); return Export.Sheets(doc.Road!, doc.Surf, doc.Calc!.Cor); }));
        cmd.Add("EXPORTXML", "", () => Out("Export LandXML", Base, "xml", "LandXML", () => LandXml.Write(doc.P, doc.Surf, doc.P.Roads.Where(r => doc.Of(r).Cor != null).Select(r => { var (v, t) = doc.Of(r).Cor!.Terrain(false); return (r.Name + " FG", v, t); }))));
        cmd.Add("EXPORTVOLUMES", "", () => Out("Export volumes", Base + "-volumes", "csv", "CSV", () => { Need(doc.Calc?.Cor != null, doc.Calc?.CorridorError ?? "Create an alignment first."); return PointFile.VolumeCsv(doc.Calc!.Cor!); }, true));
        cmd.Add("LEVELVOL", "", async () => { Need(doc.Surf != null, "Build a ground surface first."); var r = await Dlg.Form(this, "Volume to elevation", null, new Dlg.F("Elevation", Ui.N(doc.Surf!.Stats().MinZ, 2))); if (r == null) return; Ui.Num(r[0], out var z); var (c, f) = doc.Surf.VolumeToLevel(z); Say(FormattableString.Invariant($"Elevation {z:0.00}: above (cut) {c:#,0.0} m³, below (fill) {f:#,0.0} m³.")); });
        cmd.Add("SUGGEST", "", async () =>
        {
            Need(doc.Calc != null, "Create an alignment first."); Need(doc.Surf != null, "Build a ground surface first."); var r = await Dlg.Form(this, "Suggest profile", "Creates PVIs at a regular spacing from averaged ground levels. It is a starting point to edit, not an optimised design." + (doc.Road!.Pvis.Length > 0 ? " The current PVIs will be replaced." : ""), new Dlg.F("PVI spacing (m)", "200")); if (r == null) return; Ui.Num(r[0], out var d); Need(d >= 10, "Spacing must be at least 10 m.");
            var v = Export.SuggestProfile(doc.Calc!.Al, doc.Surf!, d, doc.Road!.Speed); doc.SetRoad("Suggest profile", q => q with { Pvis = v }); prof.Fit(); views.SelectedIndex = 2; Say("Profile created. Drag the PVIs in the Profile tab.");
        });
        cmd.Add("DELROAD", "", () => { Need(doc.Road != null, "There is no road to delete."); var n = doc.Road!.Name; int i = doc.Active; doc.Edit("Delete road", p => p.Roads.RemoveAt(i)); Say($"{n} deleted (UNDO restores it)."); return Task.CompletedTask; });
    }
}
