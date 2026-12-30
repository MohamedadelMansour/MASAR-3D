#if KIDS
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

/// <summary>The edition for children of 8 to 12, made on request with -p:Kids=true: a few large buttons and one short instruction at a time. "All tools" shows the whole program, on the same drawing.</summary>
public sealed partial class MainWindow
{
    const string KDraw = "#2F6FDE", KChange = "#B8561A", KWorld = "#23803F", KMore = "#465468", KHot = "#FFD54A"; const double LandW = 200, LandH = 120;
    static readonly (string Name, string Hex)[] Paints = { ("White", "#FFFFFF"), ("Yellow", "#FFD54A"), ("Orange", "#FF9A3C"), ("Red", "#FF5A5A"), ("Pink", "#FF8AD1"), ("Purple", "#A98BFF"), ("Blue", "#4DA3FF"), ("Green", "#5BD16A"), ("Brown", "#B07B4F"), ("Grey", "#9AA5B1") };
    readonly TextBlock kidAsk = Ui.Txt("", Brushes.White, 20, true), kidTold = Ui.Txt("", PlanView.Br(KHot), 15); readonly Dictionary<string, Button> kidTools = new(); readonly List<Button> kidInks = new();
    bool kid = true; string kidInk = Paints[0].Hex; string? kidTool; Action kidShow = () => { }; Button kidDone = null!, kid3 = null!;

    partial void Kids(DockPanel root, Control ribbon, Control bottom, Control fileBar)
    {
        Button B(string word, string icon, string color, string tip, Action a, double w = 84)
        {
            var p = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(icon), Stroke = Brushes.White, StrokeThickness = 2, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round, Width = 28, MaxHeight = 28, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Button { Content = new StackPanel { Spacing = 3, Children = { new Panel { Height = 28, Children = { p } }, new TextBlock { Text = word, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center } } }, Width = w, Height = 62, Margin = new(3), Padding = new(2), CornerRadius = new(12), Background = PlanView.Br(color), BorderThickness = new(3), BorderBrush = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Focusable = false };
            ToolTip.SetTip(b, tip); b.Click += (_, _) => a(); return b;
        }
        Button Tool(string word, string icon, string color, string tip) { var n = "KID" + word.ToUpperInvariant(); var b = B(word, icon, color, tip, () => Outside(() => { cmd.Run(n); return Task.CompletedTask; })); kidTools[n] = b; return b; }
        Button Do(string word, string icon, string tip, string run) => B(word, icon, KMore, tip, () => Outside(() => { cmd.Run(run); return Task.CompletedTask; }));
        Control Group(string s, params Button[] b) { var w = new WrapPanel { Width = 180 }; w.Children.AddRange(b); return new StackPanel { Children = { new TextBlock { Text = s, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White, Margin = new(6, 6, 0, 0) }, w } }; }
        var left = new ScrollViewer { Width = 192, Content = new StackPanel { Margin = new(4, 0), Children = {
            Group("Draw", Tool("Line", "M3,19 L9,7 L15,15 L21,4", KDraw, "Straight lines, corner by corner"), Tool("Curve", "M2,16 C7,0 12,26 22,6", KDraw, "A smooth, bendy line"), Tool("Box", "M3,6 L21,6 L21,18 L3,18 Z", KDraw, "A box from corner to corner"), Tool("Circle", "M3,12 A9,9 0 1 1 21,12 A9,9 0 1 1 3,12", KDraw, "A circle from its middle"), Tool("Write", "M5,6 L5,4 L19,4 L19,6 M12,4 L12,20 M9,20 L15,20", KDraw, "Put words on the drawing"), Tool("Paint", "M4,12 L12,4 L20,12 L12,20 Z M8,2 L12,4 M21,15 L21,20", KDraw, "Fill a shape with colour")),
            Group("Change", Tool("Move", "M12,2 L12,22 M2,12 L22,12 M9,5 L12,2 L15,5 M9,19 L12,22 L15,19 M5,9 L2,12 L5,15 M19,9 L22,12 L19,15", KChange, "Move something"), Tool("Copy", "M8,8 L21,8 L21,21 L8,21 Z M16,8 L16,3 L3,3 L3,16 L8,16", KChange, "Make another one"), Tool("Turn", "M20,12 A8,8 0 1 1 15,4.6 M15,1 L15,5 L11,5", KChange, "Turn something round"), Tool("Erase", "M4,15 L13,5 L21,12 L13,20 L8,20 Z M9,10 L16,17", KChange, "Take something away")),
            Group("World", Tool("Land", "M2,14 L12,8 L22,14 L12,20 Z", KWorld, "A piece of ground to build on"), Tool("Hill", "M2,20 C8,20 8,5 12,5 C16,5 16,20 22,20 Z", KWorld, "Push the ground up"), Tool("Valley", "M2,6 C8,6 8,19 12,19 C16,19 16,6 22,6", KWorld, "Push the ground down"), Tool("Road", "M8,21 L11,3 M16,21 L13,3 M12,19 L12,15 M12,11 L12,8", KWorld, "A road that follows the ground")) } } };
        kid3 = B("3D", "M12,2 L21,7 L21,17 L12,22 L3,17 L3,7 Z M3,7 L12,12 L21,7 M12,12 L12,22", KWorld, "Look at your world from the air", Fly);
        var ink = new WrapPanel { Width = 170, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0) };
        foreach (var (n, h) in Paints) { var b = new Button { Width = 30, Height = 28, Margin = new(2), CornerRadius = new(14), Background = PlanView.Br(h), BorderThickness = new(0), Padding = new(0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Focusable = false }; ToolTip.SetTip(b, n); b.Click += (_, _) => { kidInk = h; Inks(); Recolour(h); }; b.Tag = h; kidInks.Add(b); ink.Children.Add(b); }
        void Inks() { foreach (var b in kidInks) { bool on = (string)b.Tag! == kidInk; b.Content = on ? Ui.Txt("✓", PlanView.Br("#101418"), 13, true) : null; } }
        Inks();
        var top = new WrapPanel { Margin = new(4, 2), Children = {
            Do("New", doco, "Start a new drawing", "NEW"), Do("Open", "M2,6 L9,6 L11,8 L21,8 L21,20 L2,20 Z", "Open a drawing you saved", "OPEN"), Do("Save", "M3,3 L18,3 L21,6 L21,21 L3,21 Z M7,3 L7,9 L16,9 L16,3 M7,21 L7,13 L17,13 L17,21", "Keep your drawing", "SAVE"), Do("Print", "M6,9 L6,3 L18,3 L18,9 M3,9 L21,9 L21,17 L3,17 Z M7,14 L17,14 L17,21 L7,21 Z", "Print it, or save it as a picture", "PLOT"),
            B("Undo", "M9,5 L4,10 L9,15 M4,10 L15,10 C22,10 22,20 15,20 L11,20", KMore, "Go back one step", Back_), B("Redo", "M15,5 L20,10 L15,15 M20,10 L9,10 C2,10 2,20 9,20 L13,20", KMore, "Do it again", () => Again("REDO")), B("See all", "M3,8 L3,3 L8,3 M16,3 L21,3 L21,8 M21,16 L21,21 L16,21 M8,21 L3,21 L3,16", KMore, "See the whole drawing", () => { if (views.SelectedIndex == 1) v3.Reset(); else SeeAll(); }), kid3, B("Example", "M12,2 L15,9 L22,9 L16,14 L18,21 L12,17 L6,21 L8,14 L2,9 L9,9 Z", KMore, "See a small town", () => Outside(() => { Loaded_(KidTown(), null); Told("A small town! Press 3D to fly over it."); return Task.CompletedTask; })), ink,
            B("All tools", "M4,4 L10,4 L10,10 L4,10 Z M14,4 L20,4 L20,10 L14,10 Z M4,14 L10,14 L10,20 L4,20 Z M14,14 L20,14 L20,20 L14,20 Z", KMore, "The whole Masar program, for grown-up work", () => Full(true), 92) } };
        kidDone = new Button { Content = "Done ✓", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.Black, Background = PlanView.Br("#7BE38B"), Padding = new(22, 8), CornerRadius = new(12), Focusable = false, IsVisible = false }; kidDone.Click += (_, _) => cmd.Submit("");
        var line = new DockPanel { Margin = new(14, 8), MinHeight = 44 }; DockPanel.SetDock(kidDone, Dock.Right); line.Children.Add(kidDone); line.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { kidAsk, kidTold } });
        var back = new Button { Content = "★  Back to the simple screen", FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brushes.Black, Background = PlanView.Br(KHot), Padding = new(14, 4), Margin = new(8, 4), CornerRadius = new(8), Focusable = false }; back.Click += (_, _) => Full(false);
        var bar = new Border { Background = PlanView.Br("#1B2433"), Child = top }; var foot = new Border { Background = PlanView.Br("#1B2433"), Child = line }; var tools = new Border { Background = PlanView.Br("#1B2433"), Child = left }; int i = 0;
        foreach (var (c, d) in new (Control, Dock)[] { (back, Dock.Top), (bar, Dock.Top), (foot, Dock.Bottom), (tools, Dock.Left) }) { DockPanel.SetDock(c, d); root.Children.Insert(i++, c); }
        kidShow = () =>
        {
            ribbon.IsVisible = bottom.IsVisible = back.IsVisible = !kid; bar.IsVisible = foot.IsVisible = tools.IsVisible = kid; fileBar.IsVisible = !kid || files.Count > 1; if (tabs.Parent?.Parent is Control { Parent: Control row }) row.IsVisible = !kid; else if (tabs.Parent is Control roll) roll.IsVisible = !kid; foreach (var t in views.Items.OfType<TabItem>()) t.IsVisible = !kid; if (kid) { start.IsVisible = false; ShowSuggest(false); }
            foreach (var (n, b) in kidTools) b.BorderBrush = n == kidTool ? PlanView.Br(KHot) : Brushes.Transparent; kid3.BorderBrush = views.SelectedIndex == 1 ? PlanView.Br(KHot) : Brushes.Transparent; kidDone.IsVisible = kid && cmd.Waiting;
        };
        RegisterKids(); PlanView.Painted = true;
        cmd.Started += n => { kidTool = n; Told(""); kidShow(); }; cmd.Prompt += s => { if (s == "Command:") { kidTool = null; kidAsk.Text = Idle_(); } else { int k = s.IndexOf(" ["); kidAsk.Text = k > 0 ? s[..k] : s.TrimEnd(':'); } kidShow(); };
        log.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty && kid && lines.Count > 0 && lines[^1] is var s && !s.StartsWith("Command: ") && s is not ("*Cancel*" or "Ready.")) kidTold.Text = s.StartsWith("Error: ") ? s[7..] : s; };
        start.PropertyChanged += (_, e) => { if (kid && e.Property == IsVisibleProperty && start.IsVisible) start.IsVisible = false; }; views.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, views)) { if (kid && !cmd.Busy) kidAsk.Text = Idle_(); kidShow(); } }; doc.Changed += () => Dispatcher.UIThread.Post(kidShow);
        var civil = plan.Civil; plan.Civil = p => kid || civil?.Invoke(p) == true; cmd.Tips["KIDLINE"] = "Lines of the simple screen";
        plan.AddHandler(PointerReleasedEvent, (_, e) => { if (!kid || e.InitialPressMouseButton != MouseButton.Right) return; e.Handled = true; if (cmd.Waiting) cmd.Submit(""); }, RoutingStrategies.Tunnel);
        // letters must not start commands that a child cannot see; Enter means Done
        AddHandler(TextInputEvent, (_, e) => { if (kid && FocusManager?.GetFocusedElement() is not TextBox { IsEffectivelyVisible: true }) e.Handled = true; }, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, e) => { if (!kid || FocusManager?.GetFocusedElement() is TextBox { IsEffectivelyVisible: true }) return; if (e.Key is Key.Enter or Key.Space) { if (cmd.Waiting) cmd.Submit(""); e.Handled = true; } else if (e.Key == Key.Z && e.KeyModifiers == KeyModifiers.Control) { Back_(); e.Handled = true; } else if (e.Key is Key.F3 or Key.F8 or Key.F12 or Key.Tab) e.Handled = true; }, RoutingStrategies.Tunnel);
        Opened += (_, _) => { Full(false); Dispatcher.UIThread.Post(() => { SeeAll(); kidAsk.Text = Idle_(); Told("Or press Example to see a small town."); }, DispatcherPriority.Background); };
    }
    string Idle_() => views.SelectedIndex == 1 ? doc.Surf == null ? "There is no land yet. Press Land first!" : "Drag to fly around. Roll the wheel to go closer." : "Pick a button on the left and start!"; void Told(string s) => kidTold.Text = s;
    void ShowSuggest(bool on) { if (!on) suggest.Hide(); }
    /// <summary>The whole program, or the simple screen, on the same drawing.</summary>
    void Full(bool all) => Outside(() =>
    {
        kid = !all; if (kid && sheet.IsVisible) ShowLayout(null); if (kid && views.SelectedIndex > 1) views.SelectedIndex = 0; ShowTool(all); ShowSide(all); cmd.Dyn = all && Prefs.Get("DYN", "On") == "On"; plan.GeoLabels = all && Prefs.Get("AL_PTS", "Yes") == "Yes"; plan.PiLabels = all && Prefs.Get("AL_PI", "Yes") == "Yes"; kidAsk.Text = Idle_(); kidShow(); plan.Redraw(); if (all) input.Focus(); return Task.CompletedTask;
    });
    void Fly() => Outside(() => { views.SelectedIndex = views.SelectedIndex == 1 ? 0 : 1; Told(views.SelectedIndex == 1 && doc.Surf != null ? "Land and roads show here. Press 3D again to go back." : ""); return Task.CompletedTask; });
    void SeeAll() { if (plan.Extents().IsEmpty()) plan.ZoomTo(new(0, 0, LandW, LandH)); else plan.ZoomAll(); }
    /// <summary>Undo of a line that is being drawn takes its last corner; otherwise the last change, and the tool goes on.</summary>
    void Back_() { if (cmd.AtPrompt && asked.Contains("[Undo]")) cmd.Submit("Undo"); else Again("UNDO"); }
    void Again(string what) { var t = kidTool; Outside(async () => { cmd.Run(what); for (int i = 0; i < 100 && cmd.Busy; i++) await Task.Delay(10); if (t != null && kidTools.ContainsKey(t) && t != "KIDLAND") { var s = kidTold.Text; cmd.Run(t); kidTold.Text = s; } }); }
    void Recolour(string hex) { if (doc.Sel.Count == 0 || cmd.Busy) return; var s = doc.P.Entities.Where(doc.Sel.Contains).ToHashSet<Entity>(ReferenceEqualityComparer.Instance); Change("Colour", s, e => e with { Color = hex }); }
    void Change(string name, ICollection<Entity> s, Func<Entity, Entity?> f) => doc.Edit(name, p => { var l = p.Entities.Select(e => s.Contains(e) ? f(e) : e).OfType<Entity>().ToList(); p.Entities.Clear(); p.Entities.AddRange(l); });
    static string Long(double m) => m < 10 ? FormattableString.Invariant($"{m:0.0} metres") : FormattableString.Invariant($"{m:0} metres");

    /// <summary>What a child means by a click: the thing under it, or the smallest closed shape around it, together with its paint.</summary>
    HashSet<Entity> Thing(Vtx at)
    {
        var r = new HashSet<Entity>(ReferenceEqualityComparer.Instance); var p = at.P(); static double Size(Entity e) { var b = e.Bounds(); return (b.X1 - b.X0) * (b.Y1 - b.Y0); }
        var e = plan.Hit(p) ?? Around(p); if (e == null) return r; var k = e.Bounds(); r.Add(e); double t = 1e-3 * Math.Max(1, Math.Sqrt(Size(e)));
        foreach (var q in doc.P.Entities) if (q is HatchEnt != e is HatchEnt && q.Bounds() is var b && Math.Abs(b.X0 - k.X0) + Math.Abs(b.X1 - k.X1) + Math.Abs(b.Y0 - k.Y0) + Math.Abs(b.Y1 - k.Y1) < t) r.Add(q); return r;
    }
    Entity? Around(Pt p) => doc.P.Entities.Where(e => SiteTools.IsClosed(e) && doc.Usable(e) && Geo.Inside(p, Shapes.Loop(e))).MinBy(e => { var b = e.Bounds(); return (b.X1 - b.X0) * (b.Y1 - b.Y0); });

    void RegisterKids()
    {
        void Put(string name, Entity e) => cmd.Put(name, e with { Color = kidInk });
        async Task Path_(string name, string first, Func<List<Vtx>, bool, Entity> make, bool curve)
        {
            while (true)
            {
                var v = new List<Vtx>(); bool shut = false; void Keep() { if (v.Count < 2) return; var e = make(v, shut); Put(name, e); var l = e.Path(.05); double L = 0; for (int i = 1; i < l.Count; i++) L += l[i].Dist(l[i - 1]); Told($"Nice! It is {Long(L)} long." + (shut ? " Try Paint on it." : "")); }
                try
                {
                    while (true)
                    {
                        var r = await cmd.Get(v.Count == 0 ? first : v.Count < 3 ? "Click the next place" : "Click the next place, the first one to close it, or press Done", v.Count == 0 ? null : v[^1], v.Count == 0 ? null : q => new[] { make(v.Append(q).ToList(), false) }, v.Count > 0 ? new[] { "Undo" } : null);
                        if (r.Key == "Undo") { v.RemoveAt(v.Count - 1); continue; } if (r.P is not { } p) break; if (v.Count > 2 && p.P().Dist(v[0].P()) * plan.Scale < 12) { shut = true; break; } if (v.Count == 0 || p.P().Dist(v[^1].P()) > 1e-6) v.Add(p);
                    }
                }
                catch (OperationCanceledException) { Keep(); throw; }
                if (v.Count == 0) return; Keep();
            }
        }
        cmd.Add("KIDLINE", "", () => Path_("Line", "Click where your line starts", (v, shut) => new PolyEnt(v.ToArray(), shut), false)); cmd.Add("KIDCURVE", "", () => Path_("Curve", "Click where your curve starts", (v, shut) => new SplineEnt(v.ToArray(), shut), true));
        cmd.Add("KIDBOX", "", async () =>
        {
            while (true)
            {
                if ((await cmd.Get("Click one corner of the box")).P is not { } a || (await cmd.Get("Click the corner across from it", a, q => new Entity[] { new PolyEnt(plan.UcsRect(a, q), true) { Color = kidInk } })).P is not { } b) return; double w = Math.Abs(b.X - a.X), h = Math.Abs(b.Y - a.Y); if (w < 1e-6 || h < 1e-6) { Told("That box is flat. Try again."); continue; }
                Put("Box", new PolyEnt(plan.UcsRect(a, b), true)); Told($"A box {Long(w)} wide and {Long(h)} high. Try Paint on it.");
            }
        });
        cmd.Add("KIDCIRCLE", "", async () =>
        {
            while (true)
            {
                if ((await cmd.Get("Click the middle of the circle")).P is not { } c || (await cmd.Get("Move the mouse to make it bigger, then click", c, q => new Entity[] { new CircleEnt(c, Math.Max(1e-9, c.P().Dist(q.P()))) { Color = kidInk } })).P is not { } p) return; double r = c.P().Dist(p.P()); if (r < 1e-6) continue;
                Put("Circle", new CircleEnt(c, r)); Told($"A circle {Long(2 * r)} across. Try Paint on it.");
            }
        });
        cmd.Add("KIDWRITE", "", async () =>
        {
            while (true)
            {
                if ((await cmd.Get("Click where the words go")).P is not { } p) return; if (await Words() is not { } r) continue; Put("Words", new TextEnt(p, 24 / plan.Scale, -plan.Twist, r));
            }
        });
        cmd.Add("KIDPAINT", "", async () =>
        {
            while (true)
            {
                if ((await cmd.Get("Pick a colour, then click inside a shape")).P is null) return; var p = plan.W(plan.PointerPos);
                if (Around(p) is { } e)
                {
                    var g = Thing(new(p.X, p.Y)); var b = e.Bounds(); var old = doc.P.Entities.OfType<HatchEnt>().Where(h => h.Gap <= 0 && h.Bounds() is var q && Math.Abs(q.X0 - b.X0) + Math.Abs(q.X1 - b.X1) + Math.Abs(q.Y0 - b.Y0) + Math.Abs(q.Y1 - b.Y1) < 1e-3 * Math.Max(1, b.X1 - b.X0)).ToHashSet<Entity>(ReferenceEqualityComparer.Instance); var fill = new HatchEnt(new[] { Shapes.Loop(e) }, 0) { Color = kidInk, Layer = e.Layer };
                    doc.Edit("Paint", q => { q.Entities.RemoveAll(old.Contains); q.Entities.Insert(q.Entities.FindIndex(x => ReferenceEquals(x, e)), fill); }); // under its own outline, above what was there before
                }
                else if (plan.Hit(p) is { } l) Change("Paint", new HashSet<Entity>(ReferenceEqualityComparer.Instance) { l }, x => x with { Color = kidInk }); else Told("Click inside a closed shape: a box, a circle or a closed line.");
            }
        });
        async Task Shift(string name, string ask, bool copy)
        {
            while (true)
            {
                if ((await cmd.Get(ask)).P is null) return; var w = plan.W(plan.PointerPos); var s = Thing(new(w.X, w.Y)); if (s.Count == 0) { Told("There is nothing there. Click on something you drew."); continue; }
                if ((await cmd.Get("Now click where it goes", null, q => s.Select(e => e.Apply(Xf.Move(q.P() - w))))).P is not { } to) return; var m = Xf.Move(to.P() - w); if (copy) doc.Edit(name, p => p.Entities.AddRange(p.Entities.Where(s.Contains).Select(e => e.Apply(m)).ToList())); else Change(name, s, e => e.Apply(m));
            }
        }
        cmd.Add("KIDMOVE", "", () => Shift("Move", "Click the thing you want to move", false)); cmd.Add("KIDCOPY", "", () => Shift("Copy", "Click the thing you want to copy", true));
        cmd.Add("KIDTURN", "", async () =>
        {
            while (true)
            {
                if ((await cmd.Get("Click the thing you want to turn")).P is null) return; var w = plan.W(plan.PointerPos); var s = Thing(new(w.X, w.Y)); if (s.Count == 0) { Told("There is nothing there. Click on something you drew."); continue; }
                var b = Core.Box.Of(s.Select(e => e.Bounds()).SelectMany(x => new Pt[] { new(x.X0, x.Y0), new(x.X1, x.Y1) })); var o = new Pt((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2); double size = Math.Max(b.X1 - b.X0, b.Y1 - b.Y0), a0 = w.Dist(o) < .15 * size ? 0 : (w - o).Angle(); double A(Vtx q) => q.P().Dist(o) < 1e-9 ? 0 : (q.P() - o).Angle() - a0;
                if ((await cmd.Get("Move the mouse around it to turn it, then click", Vtx.Of(o), q => s.Select(e => e.Apply(Xf.Rotate(o, A(q)))))).P is not { } to) return; Change("Turn", s, e => e.Apply(Xf.Rotate(o, A(to))));
            }
        });
        cmd.Add("KIDERASE", "", async () =>
        {
            while (true)
            {
                if ((await cmd.Get("Click the thing you want to take away")).P is null) return; var w = plan.W(plan.PointerPos); var s = Thing(new(w.X, w.Y)); if (s.Count > 0) { Change("Erase", s, _ => null); Told("Gone! Undo brings it back."); continue; }
                var r = doc.P.Roads.FirstOrDefault(x => doc.Of(x).Al is { Elems.Count: > 0 } al && al.At(al.Project(w).S).P.Dist(w) < 7); if (r != null) { doc.Edit("Erase road", p => p.Roads.Remove(r)); Told("The road is gone! Undo brings it back."); } else Told("There is nothing there. Click on something you drew.");
            }
        });
        cmd.Add("KIDLAND", "", () =>
        {
            bool had = doc.Surf != null; var x = plan.Extents(); var c = had ? new Pt((doc.Surf!.Bounds.X0 + doc.Surf.Bounds.X1) / 2, (doc.Surf.Bounds.Y0 + doc.Surf.Bounds.Y1) / 2) : x.IsEmpty() ? new(LandW / 2, LandH / 2) : new Pt((x.X0 + x.X1) / 2, (x.Y0 + x.Y1) / 2);
            doc.Edit("Land", p => { Ground(p, MakeLand(c, Random.Shared.Next())); Follow(p); }); SeeAll(); Told(had ? "New land! Undo brings the old one back." : $"Your land is {Long(LandW)} by {Long(LandH)}. Add a Hill, then press 3D."); return Task.CompletedTask;
        });
        async Task Bump(string name, string ask, int sign)
        {
            if (doc.Surf == null) { doc.Edit("Land", p => Ground(p, MakeLand(plan.Extents() is var x && x.IsEmpty() ? new(LandW / 2, LandH / 2) : new((x.X0 + x.X1) / 2, (x.Y0 + x.Y1) / 2), Random.Shared.Next()))); SeeAll(); Told("First, some land to work on!"); }
            while (true)
            {
                if ((await cmd.Get(ask)).P is not { } c) return; if (doc.Surf?.ElevationAt(c.P()) == null) { Told("Click on the land."); continue; }
                double R(Vtx q) => Math.Clamp(c.P().Dist(q.P()), 6, 80); if ((await cmd.Get("Move the mouse to make it wider, then click", c, q => new Entity[] { new CircleEnt(c, R(q)) })).P is not { } e) return; double r = R(e), h = sign * r * .4; var s = doc.Surf!;
                doc.Edit(name, p => { Ground(p, new(s.V.Select(v => { double d = v.P().Dist(c.P()); return d >= r ? v : v with { Z = v.Z + h * (1 + Math.Cos(Math.PI * d / r)) / 2 }; }).ToArray(), s.T)); }); Told($"{(sign > 0 ? "A hill" : "A valley")} {Long(Math.Abs(h))} {(sign > 0 ? "high" : "deep")}! Press 3D to see it.");
            }
        }
        cmd.Add("KIDHILL", "", () => Bump("Hill", "Click the top of the hill", 1)); cmd.Add("KIDVALLEY", "", () => Bump("Valley", "Click the bottom of the valley", -1));
        cmd.Add("KIDROAD", "", async () =>
        {
            if (doc.Surf == null) { doc.Edit("Land", p => Ground(p, MakeLand(plan.Extents() is var x && x.IsEmpty() ? new(LandW / 2, LandH / 2) : new((x.X0 + x.X1) / 2, (x.Y0 + x.Y1) / 2), Random.Shared.Next()))); SeeAll(); Told("First, some land to work on!"); }
            while (true)
            {
                var v = new List<Vtx>(); while (true)
                {
                    var r = await cmd.Get(v.Count == 0 ? "Click where the road starts" : v.Count == 1 ? "Click where the road goes next" : "Click where it goes next, or press Done", v.Count == 0 ? null : v[^1], v.Count == 0 ? null : q => new[] { new PolyEnt(v.Append(q).ToArray()) }, v.Count > 0 ? new[] { "Undo" } : null);
                    if (r.Key == "Undo") { v.RemoveAt(v.Count - 1); continue; } if (r.P is not { } p) break; if (doc.Surf?.ElevationAt(p.P()) == null) { Told("The road must stay on the land."); continue; } if (v.Count > 0 && p.P().Dist(v[^1].P()) < 10) { Told("Too close. Click a little further away."); continue; }
                    if (v.Count > 1 && Math.Abs(Geo.Wrap((p.P() - v[^1].P()).Angle() - (v[^1].P() - v[^2].P()).Angle())) > 2.3) { Told("That turn is too sharp for a car. Try a wider one."); continue; } v.Add(p);
                }
                if (v.Count < 2) return; int n = 1; while (doc.P.Roads.Any(x => x.Name == $"Road {n}")) n++; var road = MakeRoad($"Road {n}", v.Select(q => q.P()).ToArray()); doc.Edit("Road", p => { p.Roads.Add(road); Follow(p, road); }); doc.Activate(doc.P.Roads.Count - 1); Told($"Your road is {Long(doc.Of(doc.P.Roads[^1]).Al.End)} long. Press 3D to see it!");
            }
        });
    }
    async Task<string?> Words()
    {
        var t = new TextBox { FontSize = 22, MinHeight = 46, Width = 420, MaxLength = 80 }; string? got = null; var w = new Window { Title = "Write", SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = PlanView.Br("#1B2433") };
        Button B(string s, string c, Action a) { var b = new Button { Content = s, FontSize = 17, FontWeight = FontWeight.Bold, Foreground = Brushes.Black, Background = PlanView.Br(c), Padding = new(20, 8), CornerRadius = new(12) }; b.Click += (_, _) => a(); return b; }
        var ok = B("OK ✓", "#7BE38B", () => { got = t.Text?.Trim(); w.Close(); }); var no = B("No, thanks", "#9AA5B1", w.Close); ok.IsDefault = no.IsCancel = true; var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, ok } };
        w.Content = new StackPanel { Margin = new(20), Spacing = 14, Children = { Ui.Txt("What do you want to write?", null, 18, true), t, row } }; w.Opened += (_, _) => t.Focus(); await w.ShowDialog(this); return string.IsNullOrEmpty(got) ? null : got;
    }
    static void Ground(Project p, MeshData m) { p.SurfaceOn = true; p.SurfaceName ??= "Land"; p.Imported = m; p.Edits.Clear(); p.SurfaceLines = null; }
    /// <summary>Levels for the roads that cross the ground, or for one of them. A road that the ground no longer reaches keeps its own.</summary>
    static void Follow(Project p, Road? one = null)
    {
        var s = p.BuildSurface(); for (int i = 0; i < p.Roads.Count; i++) if (one == null || ReferenceEquals(p.Roads[i], one)) try { p.Roads[i] = p.Roads[i] with { Pvis = Export.SuggestProfile(Alignment.Of(p.Roads[i]), s, 50, p.Roads[i].Speed) }; } catch (InvalidDataException) { }
    }
    static MeshData MakeLand(Pt c, int seed)
    {
        const int nx = 50, ny = 30; var q = new Random(seed); double a = q.NextDouble() * 6, b = q.NextDouble() * 6; var v = new List<Pt3>(); var t = new List<int>();
        for (int j = 0; j <= ny; j++) for (int i = 0; i <= nx; i++) { double x = LandW * i / nx, y = LandH * j / ny; v.Add(new(c.X - LandW / 2 + x, c.Y - LandH / 2 + y, 20 + 2 * Math.Sin(x / 32 + a) * Math.Cos(y / 26 + b) + 1.2 * Math.Sin((x + y) / 21 + b))); }
        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { int o = j * (nx + 1) + i; t.AddRange(new[] { o, o + 1, o + nx + 2, o, o + nx + 2, o + nx + 1 }); } return new(v.ToArray(), t.ToArray());
    }
    /// <summary>A small road whose bends are as wide as the space between the corners allows.</summary>
    static Road MakeRoad(string name, Pt[] v)
    {
        double R(int i) { if (i == 0 || i == v.Length - 1) return 0; double a = Math.Abs(Geo.Wrap((v[i + 1] - v[i]).Angle() - (v[i] - v[i - 1]).Angle())); return a < .02 ? 0 : Math.Min(300, .45 * Math.Min(v[i].Dist(v[i - 1]), v[i].Dist(v[i + 1])) / Math.Tan(a / 2)); }
        return new Road(name, v.Select((p, i) => new Pi(p.X, p.Y, Math.Round(R(i), 2))).ToArray()) { Speed = 30, Interval = 5, Section = new Assembly { LaneWidth = 3, ShoulderWidth = 1, DitchDepth = 0, DitchWidth = 0, MaxReach = 25 } };
    }
    static Project KidTown()
    {
        var p = new Project(); var m = MakeLand(new(LandW / 2, LandH / 2), 5); double Hill(Pt3 v, double x, double y, double r, double h) { double d = v.P().Dist(new(x, y)); return d >= r ? 0 : h * (1 + Math.Cos(Math.PI * d / r)) / 2; }
        Ground(p, new(m.V.Select(v => v with { Z = v.Z + Hill(v, 150, 85, 42, 17) + Hill(v, 45, 95, 30, 10) - Hill(v, 60, 22, 26, 6) }).ToArray(), m.T)); var r = MakeRoad("Road 1", new Pt[] { new(8, 48), new(70, 62), new(120, 34), new(192, 40) }); p.Roads.Add(r); Follow(p);
        void Shape(string line, string fill, Entity e) { p.Entities.Add(new HatchEnt(new[] { Shapes.Loop(e) }, 0) { Color = fill }); p.Entities.Add(e with { Color = line }); } Entity Poly(params double[] q) => new PolyEnt(Enumerable.Range(0, q.Length / 2).Select(i => new Vtx(q[2 * i], q[2 * i + 1])).ToArray(), true);
        void House(double x, double y, string wall, string roof) { Shape("#FFFFFF", wall, Poly(x, y, x + 14, y, x + 14, y + 9, x, y + 9)); Shape("#FFFFFF", roof, Poly(x - 1.5, y + 9, x + 15.5, y + 9, x + 7, y + 16)); Shape("#FFFFFF", "#B07B4F", Poly(x + 5.5, y, x + 8.5, y, x + 8.5, y + 5, x + 5.5, y + 5)); }
        void Tree(double x, double y) { Shape("#B07B4F", "#B07B4F", Poly(x - .7, y, x + .7, y, x + .7, y + 5, x - .7, y + 5)); Shape("#5BD16A", "#23803F", new CircleEnt(new(x, y + 7.5), 3.5)); }
        House(24, 66, "#FFD54A", "#FF5A5A"); House(88, 72, "#4DA3FF", "#FF9A3C"); House(150, 10, "#FF8AD1", "#A98BFF"); foreach (var (x, y) in new[] { (48.0, 70.0), (56, 74), (112, 74), (140, 12), (175, 12), (182, 16) }) Tree(x, y); p.Entities.Add(new TextEnt(new(62, 104), 7, 0, "MY TOWN") { Color = "#FFFFFF" }); return p;
    }
}
#endif
