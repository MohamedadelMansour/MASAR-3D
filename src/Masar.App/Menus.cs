using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Masar.Core;
namespace Masar.App;

/// <summary>Right-click menus, clipboard, selection cycling, closing a drawing and the cursor settings.</summary>
public sealed partial class MainWindow
{
    static Clip? clip;
    static MenuItem Item(string text, Action a, string? key = null, bool on = true) { var m = new MenuItem { Header = text, IsEnabled = on, FontSize = 12 }; if (key != null) m.InputGesture = KeyGesture.Parse(key); m.Click += (_, _) => Dispatcher.UIThread.Post(a); return m; }
    MenuItem Mi(string text, string command, string? key = null, bool on = true) => Item(text, () => cmd.Run(command), key, on);
    static MenuItem Sub(string text, params object[] items) => new() { Header = text, ItemsSource = items, FontSize = 12, IsEnabled = items.Length > 0 };
    ContextMenu? menu;
    void Show(List<object> items) { menu?.Close(); var m = menu = new ContextMenu { ItemsSource = items }; m.Closed += (_, _) => { if (menu == m) menu = null; input.Focus(); plan.Retrack(); }; m.Open(plan); }
    static readonly (string Kind, string Name)[] Once = PlanView.SnapKinds.Append(("none", "None")).ToArray();
    object[] SnapItems() => Once.Select(k => (object)Item(k.Name, () => { plan.SnapOnly = k.Kind; plan.Retrack(); Say($"Next point: {k.Name} only."); })).Append(new Separator()).Append(Item("Object snap settings...", () => cmd.Run("OSNAP"), null, !cmd.Busy)).ToArray();

    void RightClick(bool shift)
    {
        if (plan.DropArea()) return; if (plan.CancelGrip()) return; bool enter = Prefs.Get("RIGHTCLICK", "Menu") == "Enter";
        if (cmd.Busy)
        {
            if (cmd.PointAsked && shift) { Show(SnapItems().ToList()); return; } if (!cmd.Waiting && !cmd.WantsText) return; if (enter || cmd.Keys.Count == 0) { cmd.Submit(""); return; }
            var c = new List<object> { Item("Enter", () => cmd.Submit(""), "Enter"), Item("Cancel", () => cmd.Cancel(), "Escape"), new Separator() }; c.AddRange(cmd.Keys.Select(k => Item(k, () => cmd.Submit(k)))); if (cmd.PointAsked) { c.Add(new Separator()); c.Add(Sub("Snap overrides", SnapItems())); } c.Add(new Separator()); c.Add(Item("Zoom extents", () => plan.ZoomAll())); Show(c); return;
        }
        if (enter) { cmd.Submit(""); return; }
        int n = doc.Sel.Count + doc.SelPts.Count; var r = cmd.Recent; var m = new List<object>(); if (r.Count > 0) { m.Add(Mi($"Repeat {r[0]}", r[0], "Enter")); m.Add(Sub("Recent commands", r.Select(x => (object)Mi(x, x)).ToArray())); m.Add(new Separator()); }
        if (n == 0 && ctx is { } on) { m.AddRange(ObjMenu(on)); m.Add(new Separator()); } m.Add(Sub("Clipboard", Mi("Cut", "CUTCLIP", "Ctrl+X"), Mi("Copy", "COPYCLIP", "Ctrl+C"), Mi("Copy with base point", "COPYBASE", "Ctrl+Shift+C"), Mi("Paste", "PASTECLIP", "Ctrl+V", clip != null), Mi("Paste to original coordinates", "PASTEORIG", null, clip != null))); m.Add(new Separator());
        if (n > 0)
        {
            m.Add(Mi("Erase", "ERASE", "Delete")); if (doc.Sel.Count > 0) { foreach (var (t, x) in new[] { ("Move", "MOVE"), ("Copy selection", "COPY"), ("Scale", "SCALE"), ("Rotate", "ROTATE"), ("Mirror", "MIRROR") }) m.Add(Mi(t, x)); if (doc.Sel.Count == 1) { if (doc.Sel.First() is PolyEnt) m.Add(Mi("Edit polyline", "PEDIT")); if (doc.Sel.First() is Compound) m.Add(Mi("Explode", "EXPLODE")); } }
            if (doc.SelPts.Count > 0) { m.Add(new Separator()); m.Add(Mi("Edit points...", "EDITPOINTS")); m.Add(Mi("New point group...", "POINTGROUP")); if (doc.P.Groups.Count > 0) { m.Add(Mi("Add to a point group...", "PGADD")); m.Add(Mi("Remove from a point group...", "PGREMOVE")); } }
            m.Add(new Separator()); if (doc.Sel.Count > 0) m.Add(Mi("Select similar", "SELECTSIMILAR")); m.Add(Item("Deselect all", () => doc.Select(Array.Empty<Entity>(), false), "Escape"));
        }
        else { m.Add(Mi("Undo", "UNDO", "Ctrl+Z")); m.Add(Mi("Redo", "REDO", "Ctrl+Y")); m.Add(new Separator()); m.Add(Mi("Pan", "PAN")); m.Add(Mi("Zoom", "ZOOM")); m.Add(Mi("Zoom extents", "ZOOMEXTENTS")); m.Add(new Separator()); }
        m.Add(Mi("Quick select...", "QSELECT", null, doc.P.Entities.Count > 0)); m.Add(Mi("Properties", "PROPERTIES", "Ctrl+D1")); m.Add(Mi("Options...", "OPTIONS")); Show(m);
    }

    // ---- selection cycling ----
    static string Line(object o) => o switch { SurveyPoint p => $"Survey point {p.Id}   {p.Desc}".TrimEnd(), Entity e => $"{Kind(e)}   {e.Layer}" + (e switch { TextEnt t => "   " + Cut(t.Text), MTextEnt t => "   " + Cut(t.Text), InsertEnt i => "   " + i.Block, PolyEnt { Name: { } n } => "   " + n, ParcelEnt a => "   " + a.Title(), _ => "" }), _ => "" }; static string Cut(string s) { s = s.ReplaceLineEndings(" "); return s.Length > 24 ? s[..24] + "..." : s; }
    /// <summary>List of the objects under the pick box; null when it is left without a choice.</summary>
    Task<object?> Which(IReadOnlyList<object> c)
    {
        var done = new TaskCompletionSource<object?>(); object? got = null; var items = new List<object> { new MenuItem { Header = $"Selection: {c.Count} objects here", IsEnabled = false, FontSize = 11 } };
        foreach (var o in c.Take(20)) { var x = o; var sw = new Border { Width = 10, Height = 10, Background = PlanView.Br(x is Entity e ? e.Color ?? doc.P.Layers.FirstOrDefault(l => l.Name == e.Layer)?.Color ?? "#FFFFFF" : "#4FBF75") }; var i = new MenuItem { Header = Line(x), Icon = sw, FontSize = 12 }; i.GotFocus += (_, _) => plan.Light(x); i.PointerEntered += (_, _) => plan.Light(x); i.Click += (_, _) => got = x; items.Add(i); }
        items.Add(new Separator()); items.Add(new MenuItem { Header = "None", FontSize = 12 }); Show(items); menu!.Closed += (_, _) => Dispatcher.UIThread.Post(() => { plan.Light(null); done.TrySetResult(got); }); return done.Task;
    }
    async void CyclePick(IReadOnlyList<object> c, bool shift) { if (await Which(c) is { } o) plan.TakeOne(o, shift); }
    void SetCycling(bool on) { plan.Cycling = on; Prefs.Set("SELECTIONCYCLING", on ? "On" : "Off"); if (cycBtn != null && cycBtn.IsChecked != on) cycBtn.IsChecked = on; plan.Refresh(); }
    Avalonia.Controls.Primitives.ToggleButton? cycBtn;

    void RegisterMenus()
    {
        plan.RightClicked += RightClick; plan.Cycle += CyclePick;
        cmd.Add("PROPERTIES", "PR CH MO PROPS DDCHPROP DDMODIFY", () => { ShowSide(true); side.SelectedIndex = 3; if (doc.Sel.Count + doc.SelPts.Count == 0) Say("Select objects; their properties show on the right and can be changed there."); return Task.CompletedTask; });
        cmd.Add("CLOSE", "CLOSEALL", async () => { bool empty = doc.Path == null && !doc.Dirty && !doc.HasModel && doc.P.Entities.Count == 0; if (empty) { Say("No drawing is open. QUIT closes the program."); return; } var n = doc.Path == null ? "The drawing" : Path.GetFileName(doc.Path); if (!await Safe()) { Say("Still open."); return; } plan.Shade = null; Loaded_(new(), null); Say($"{n} is closed. OPEN opens another; QUIT closes the program."); StartPage(); });
        cmd.Add("DESELECT", "", () => { doc.Select(Array.Empty<Entity>(), false); return Task.CompletedTask; });

        // ---- clipboard ----
        async Task<Clip> Take(string what, bool ask) { var (e, p) = await cmd.Choose($"Select objects to {what}", _ => true, true); Need(e.Count + p.Count > 0, "Nothing selected."); Pt? at = ask ? (await cmd.Point("Specify base point")).P() : null; return Masar.Core.Clip.Of(doc.P, e, p, at); }
        cmd.Add("COPYCLIP", "", async () => { clip = await Take("copy", false); Say($"{clip.Count} object(s) copied."); }); cmd.Add("COPYBASE", "", async () => { clip = await Take("copy", true); Say($"{clip.Count} object(s) copied."); });
        cmd.Add("CUTCLIP", "CUT", async () => { var c = await Take("cut", false); clip = c; var k = new HashSet<Entity>(c.Entities, ReferenceEqualityComparer.Instance); var q = c.Points.ToHashSet(); doc.Edit("Cut", p => { p.Entities.RemoveAll(k.Contains); p.Points.RemoveAll(q.Contains); }); Say($"{c.Count} object(s) cut."); });
        void Paste(Pt by) { var c = clip!; int re = 0; doc.Edit("Paste", p => { int n = p.Entities.Count; re = c.Into(p, by).Renumbered; for (int i = n; i < p.Entities.Count; i++) p.Entities[i] = Annotation.Fit(p.Entities[i], p.Scale); }); Say($"{c.Count} object(s) pasted." + (re > 0 ? $" {re} survey point(s) got new numbers, because theirs are in use." : "")); }
        cmd.Add("PASTECLIP", "PASTE", async () => { Need(clip != null, "Nothing was copied yet (COPYCLIP or Ctrl+C)."); var c = clip!; var some = c.Entities.Take(300).ToList(); var q = await cmd.Point("Specify insertion point", null, v => some.Select(e => e.Apply(Xf.Move(v.P() - c.Base))).Concat(c.Points.Take(300).Select(s => new PointEnt(Vtx.Of(s.P() + v.P() - c.Base))))); Paste(q.P() - c.Base); });
        cmd.Add("PASTEORIG", "", () => { Need(clip != null, "Nothing was copied yet (COPYCLIP or Ctrl+C)."); Paste(new(0, 0)); return Task.CompletedTask; });

        // ---- cursor ----
        void Size(string name, string prompt, string what, int lo, int hi, Func<int> get, Action<int> set) { cmd.Tips[name] = what; cmd.Add(name, "", async () => { if ((await cmd.Get($"{prompt}, {lo} to {hi} <{get()}>", num: true)).Num is not { } v) return; Need(v >= lo && v <= hi && v == Math.Floor(v), $"Enter a whole number from {lo} to {hi}."); set((int)v); Prefs.Set(name, ((int)v).ToString(Geo.Inv)); plan.Refresh(); }); }
        Size("CURSORSIZE", "Cross-hair size in percent of the window", "Length of the cross-hairs", 1, 100, () => plan.CrossPct, v => plan.CrossPct = v); Size("PICKBOX", "Pick box size", "Size of the selection square", 1, 30, () => plan.PickBox, v => plan.PickBox = v); Size("APERTURE", "Object snap reach in pixels", "How close object snap catches", 4, 40, () => plan.Reach, v => plan.Reach = v); Size("GRIPSIZE", "Grip size", "Size of the blue grips", 2, 15, () => plan.GripSize, v => plan.GripSize = v);
        cmd.Add("SELECTIONCYCLING", "CYCLING", async () => { var r = await cmd.Get($"Selection cycling <{(plan.Cycling ? "ON" : "OFF")}>", keys: new[] { "ON", "OFF" }); if (r.Key != null) SetCycling(r.Key == "ON"); });
        cmd.Add("OPTIONS", "OP PREFERENCES", Options);
        foreach (var (k, t) in new[] { ("CLOSE", "Close this drawing, the program stays open"), ("COPYCLIP", "Copy to the clipboard"), ("CUTCLIP", "Cut to the clipboard"), ("PASTECLIP", "Paste from the clipboard"), ("PASTEORIG", "Paste at the same coordinates"), ("COPYBASE", "Copy with a base point"), ("SELECTIONCYCLING", "List of objects that lie on top of each other"), ("OPTIONS", "Cursor, pick box, right-click"), ("DESELECT", "Clear the selection") }) cmd.Tips[k] = t;
    }
    sealed class CursorSample : Control
    {
        public int Cross, Box, Grip; public string Color = "#FFFFFF"; public double Full;
        public override void Render(DrawingContext c)
        {
            c.FillRectangle(Ui.Bg, new(Bounds.Size)); using var _ = c.PushClip(new Rect(Bounds.Size)); var m = new Point(Bounds.Width / 2, Bounds.Height / 2); c.DrawLine(new Pen(PlanView.Br("#5BE07A")), new(m.X - 90, m.Y + 42), new(m.X + 90, m.Y + 42)); foreach (var x in new[] { -90, 0, 90 }) c.DrawRectangle(PlanView.Br("#3D8BFF"), new Pen(Brushes.White, .8), new Rect(m.X + x - Grip, m.Y + 42 - Grip, 2 * Grip, 2 * Grip));
            PlanView.DrawCross(c, m, 1, 0, Cross >= 100 ? 1e4 : Full * Cross / 200, Box, PlanView.Br(Color), PlanView.Br(Color));
        }
    }
    async Task Options()
    {
        var old = (plan.CrossPct, plan.PickBox, plan.Reach, plan.GripSize, plan.CrossColor); var see = new CursorSample { Height = 150, Full = Math.Max(plan.Bounds.Width, plan.Bounds.Height), Cross = old.CrossPct, Box = old.PickBox, Grip = old.GripSize, Color = old.CrossColor };
        Slider S(int lo, int hi, int v, out Control row, string label, string unit, Action<int> f) { var s = new Slider { Minimum = lo, Maximum = hi, Value = v, IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 5 }; var t = Ui.Txt($"{v}{unit}"); t.VerticalAlignment = VerticalAlignment.Center; var g = new Grid { ColumnDefinitions = new("*,48") }; g.Children.Add(s); Grid.SetColumn(t, 1); g.Children.Add(t); s.ValueChanged += (_, _) => { t.Text = $"{(int)s.Value}{unit}"; f((int)s.Value); see.InvalidateVisual(); }; row = Ui.Field(label, g); return s; }
        var a = S(1, 100, old.CrossPct, out var ra, "Cross-hair size", "%", v => see.Cross = v); var b = S(1, 30, old.PickBox, out var rb, "Pick box size", "", v => see.Box = v); var c = S(4, 40, old.Reach, out var rc, "Object snap reach", " px", _ => { }); var d = S(2, 15, old.GripSize, out var rd, "Grip size", "", v => see.Grip = v);
        var pal = Colours.Append(new("Grey", "#7C8898")).ToDictionary(x => x.Key, x => x.Value); ComboBox Cb(string[] o, string v) => new() { ItemsSource = o, SelectedItem = v, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch }; var col = Cb(pal.Keys.ToArray(), pal.FirstOrDefault(x => x.Value == old.CrossColor).Key ?? "White"); col.SelectionChanged += (_, _) => { see.Color = pal[(string)col.SelectedItem!]; see.InvalidateVisual(); };
        const string mn = "Shows a menu", en = "Acts as Enter"; var rc2 = Cb(new[] { mn, en }, Prefs.Get("RIGHTCLICK", "Menu") == "Enter" ? en : mn); var cy = new CheckBox { Content = "Selection cycling: list objects that lie on top of each other", IsChecked = plan.Cycling, FontSize = 12 }; bool ok = false;
        var w = new Window { Title = "Options", Width = 480, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Panel }; var y = Ui.Btn("OK", () => { ok = true; w.Close(); }); y.IsDefault = true; var no = Ui.Btn("Cancel", w.Close); no.IsCancel = true;
        w.Content = new Border { Padding = new(16), Child = Ui.Col(see, ra, rb, rc, rd, Ui.Field("Cursor colour", col), Ui.Field("Right click", rc2), cy, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { y, no } }) }; w.Opened += (_, _) => a.Focus(); await w.ShowDialog(this); if (!ok) return;
        plan.CrossPct = (int)a.Value; plan.PickBox = (int)b.Value; plan.Reach = (int)c.Value; plan.GripSize = (int)d.Value; plan.CrossColor = see.Color; foreach (var (k, v) in new[] { ("CURSORSIZE", plan.CrossPct), ("PICKBOX", plan.PickBox), ("APERTURE", plan.Reach), ("GRIPSIZE", plan.GripSize) }) Prefs.Set(k, v.ToString(Geo.Inv)); Prefs.Set("CURSORCOLOR", plan.CrossColor); Prefs.Set("RIGHTCLICK", (string)rc2.SelectedItem! == en ? "Enter" : "Menu"); SetCycling(cy.IsChecked == true); plan.Refresh();
    }
}
