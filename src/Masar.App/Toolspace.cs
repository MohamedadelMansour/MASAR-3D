using System.Text;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Masar.Core;
using Path = System.IO.Path;
namespace Masar.App;

/// <summary>Toolspace: the project as a tree, the design object in hand, its ribbon tab, and the start page.</summary>
public sealed partial class MainWindow
{
    const string KPt = "Points", KSurf = "Surface", KLot = "Parcel", KLine = "Feature line", KGrade = "Grading", KAl = "Alignment", KProf = "Profile", KCor = "Corridor", KIx = "Intersection", KNet = "Pipe network", KSheet = "Sheets";
    static bool OfRoad(string k) => k is KAl or KProf or KCor;
    /// <summary>The design object in hand. Tools that need one of this kind take it without asking.</summary>
    sealed record Ctx(string Kind, string Name); Ctx? ctx;
    bool Has(string kind, out string name) { name = ctx?.Name ?? ""; return ctx?.Kind == kind && name != ""; }
    readonly record struct CtxKind(string Kind, string Face); static readonly CtxKind[] Ctxs = { new(KPt, "ADDPOINT"), new(KSurf, "SURFACE"), new(KLot, "PARCELCREATE"), new(KLine, "FEATURELINE"), new(KGrade, "GRADING"), new(KAl, "ALIGNMENT"), new(KProf, "PROFILEFIT"), new(KCor, "CORRIDOR"), new(KIx, "INTERSECTION"), new(KNet, "PIPENETWORK"), new(KSheet, "PLANSHEETS") };
    string NowOf(string kind) => ctx?.Kind == kind ? ctx.Name : OfRoad(kind) ? doc.Road?.Name ?? "" : kind switch { KSurf => doc.P.SurfaceOn ? doc.P.SurfaceName ?? "Ground" : "", KNet => (doc.P.Networks.FirstOrDefault(n => n.Name == lastNet) ?? doc.P.Networks.LastOrDefault())?.Name ?? "", KIx => doc.P.Junctions.LastOrDefault()?.Name ?? "", KGrade => doc.P.Gradings.LastOrDefault()?.Name ?? "", _ => "" };

    void Focus_(Ctx? c)
    {
        ctx = c; if (c != null && OfRoad(c.Kind) && doc.P.Roads.FindIndex(r => r.Name == c.Name) is >= 0 and var i) doc.Activate(i); if (c?.Kind == KNet) lastNet = c.Name; Glow(); ShowObjTab(true);
        if (c != null && sideOn) { int s = OfRoad(c.Kind) ? 0 : c.Kind == KSurf ? 1 : c.Kind == KPt ? 4 : c.Kind is KLot or KLine ? 3 : -1; if (s >= 0 && side.SelectedIndex != s) side.SelectedIndex = s; }
        if (c == null || (tree.SelectedItem as TreeViewItem)?.Tag is not Node { C: { } at } || at != c) Reveal(c);
    }
    /// <summary>Objects picked in the drawing decide the tab as well.</summary>
    void PickedKind()
    {
        if (cmd.Busy) return; int n = doc.Sel.Count + doc.SelPts.Count; if (n == 0) return; string Many(string one) => n == 1 ? one : $"{n} selected"; string? k = null, name = "";
        if (doc.Sel.Count == 0) (k, name) = (KPt, ctx is { Kind: KPt } c ? c.Name : ""); else if (doc.SelPts.Count == 0) { var f = doc.Sel.First(); if (doc.Sel.All(e => e is ParcelEnt)) (k, name) = (KLot, Many(((ParcelEnt)f).Title())); else if (doc.Sel.All(e => e is PolyEnt { Name: not null })) (k, name) = (KLine, Many(((PolyEnt)f).Name!)); else if (doc.Sel.All(e => e is PolyEnt { Role: PolyRole.Breakline or PolyRole.Boundary or PolyRole.Hole })) (k, name) = (KSurf, NowOf(KSurf)); }
        if (k == null) { if (ctx != null) Focus_(null); } else if (ctx != new Ctx(k, name)) Focus_(new(k, name));
    }
    /// <summary>After any change: follows a new name or road, and lets go of what is gone.</summary>
    void KeepCtx()
    {
        if (ctx is { } c)
        {
            if (OfRoad(c.Kind) && doc.P.Roads.Count < roadsWere && doc.P.Roads.All(r => r.Name != c.Name)) { Focus_(null); FillTree(); roadsWere = doc.P.Roads.Count; return; } // deleted: do not slide to the next road, or a second Delete would take it
            if (OfRoad(c.Kind)) ctx = c with { Name = doc.Road?.Name ?? "" }; else if (c.Name != "" && c.Kind switch { KNet => doc.P.Networks.All(n => n.Name != c.Name), KIx => doc.P.Junctions.All(n => n.Name != c.Name), KGrade => doc.P.Gradings.All(n => n.Name != c.Name), KLot => !c.Name.EndsWith(" selected") && !doc.P.Entities.Any(e => e is ParcelEnt q && q.Title() == c.Name), KLine => !c.Name.EndsWith(" selected") && !doc.P.Entities.Any(e => e is PolyEnt q && q.Name == c.Name), KPaper => doc.P.Layouts.All(l => l.Name != c.Name), KPt => c.Name != PointGroup.All && doc.P.Group(c.Name) == null, _ => false }) { Focus_(null); FillTree(); return; } else if (c.Kind == KSurf) ctx = c with { Name = NowOf_Surface() };
            Glow(); ShowObjTab(false);
        }
        roadsWere = doc.P.Roads.Count; FillTree();
    }
    int roadsWere; string NowOf_Surface() => doc.P.SurfaceOn ? doc.P.SurfaceName ?? "Ground" : "";

    static Pt Middle(Box b) => new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2);
    static double Near(Pt q, IReadOnlyList<Pt> l) { double d = double.MaxValue; for (int i = 0; i + 1 < l.Count; i++) d = Math.Min(d, Geo.SegDist(q, l[i], l[i + 1])); return d; }
    /// <summary>A click where there is no drawing object: takes the pipe, alignment, intersection, corridor or surface under it.</summary>
    bool ClickCivil(Pt q)
    {
        if (cmd.Busy) return false; double tol = 7 / plan.Scale; Ctx? c = null; if (plan.ShowPipes && PartAt(q) is { } part) c = new(KNet, part.N.Name);
        if (c == null && plan.ShowRoads) c = doc.P.Roads.Select(r => (r, D: Near(q, doc.Of(r).Path))).Where(x => x.D <= tol).OrderBy(x => x.D).Select(x => new Ctx(KAl, x.r.Name)).FirstOrDefault() ?? doc.P.Junctions.Where(j => doc.Joined(j).R is { } r && r.Lines.Any(l => Near(q, l.Select(p => p.P()).ToList()) <= tol)).Select(j => new Ctx(KIx, j.Name)).FirstOrDefault() ?? doc.P.Roads.Where(r => doc.Of(r).Cor is { } k && (k.Footprints().Any(f => Near(q, f) <= tol) || k.Lines().Any(l => Near(q, l.P.Select(p => p.P.P()).ToList()) <= tol))).Select(r => new Ctx(KCor, r.Name)).FirstOrDefault();
        if (c == null && plan.ShowContours && doc.Contours.Any(k => Box.Of(k.Path).Grow(tol).Has(q) && Near(q, k.Path) <= tol / 2)) c = new(KSurf, NowOf_Surface()); if (c == null) return false; if (doc.Sel.Count + doc.SelPts.Count > 0) doc.Select(Array.Empty<Entity>(), false); Focus_(c); return true;
    }
    void Glow()
    {
        var l = new List<IReadOnlyList<Pt>>(); switch (ctx?.Kind)
        {
            case KAl or KProf or KCor: if (doc.Calc is { } k) { if (k.Path.Count > 1) l.Add(k.Path); if (ctx.Kind == KCor && k.Cor is { } cor) l.AddRange(cor.Footprints().Select(f => f.Append(f[0]).ToList())); } break;
            case KNet: if (doc.P.Networks.FirstOrDefault(n => n.Name == ctx.Name) is { } net) l.AddRange(net.P.Select(p => new[] { net.Struct(p.From)!.P(), net.Struct(p.To)!.P() })); break;
            case KIx: if (doc.P.Junctions.FirstOrDefault(j => j.Name == ctx.Name) is { } ix && doc.Joined(ix).R is { } r) l.AddRange(r.Lines.Select(x => x.Select(p => p.P()).ToList())); break;
            case KGrade: if (doc.P.Gradings.FirstOrDefault(g => g.Name == ctx.Name) is { } gr && doc.Graded(gr).R is { } gm) l.AddRange(gm.Ends.Select(x => x.Item1.Select(p => p.P()).ToList())); break;
        }
        plan.Glow = l.Count > 0 ? l : null; plan.Refresh();
    }
    void ZoomTo_(Ctx c)
    {
        var b = c.Kind switch { KSurf => doc.Surf?.Bounds ?? default, KPt => Box.Of((c.Name == "" ? doc.P.Points : MembersOf(c.Name)).Select(p => p.P())), KLot or KLine => Box.Of(doc.Sel.SelectMany(e => e.Path(1))), _ => Box.Of((plan.Glow ?? new()).SelectMany(x => x)) }; if (b.IsEmpty() || c.Kind == KSurf && doc.Surf == null) { Say("There is nothing to zoom to."); return; }
        ShowLayout(null); plan.ZoomTo(b.Grow(Math.Max(2, .05 * Math.Max(b.X1 - b.X0, b.Y1 - b.Y0))));
    }

    // ---- ribbon tab of the object in hand ----
    readonly AvaloniaList<TabItem> ribbonTabs = new(); string objKind = "";
    void ShowObjTab(bool jump)
    {
        if (ribbon == null) return; bool was = objTab != null; if (ctx is not { } c) { if (objTab == null) return; bool on = ribbon.SelectedItem == objTab; if (on) ribbon.SelectedIndex = Math.Min(cameFrom, fixedTabs.Count - 1); ribbonTabs.Remove(objTab); objTab = null; objKind = ""; return; }
        var head = c.Kind + (c.Name == "" ? "" : ": " + (c.Name.Length > 22 ? c.Name[..21] + "…" : c.Name)); var body = objKind != c.Kind ? Strip_(ObjParts(c.Kind)) : null; if (objTab == null) { cameFrom = Math.Max(0, ribbon.SelectedIndex); objTab = Tab("", body!); ribbonTabs.Add(objTab); }
        if (body != null) { objKind = c.Kind; objTab.Content = body; } objTab.Header = new TextBlock { Text = head, Foreground = PlanView.Br("#8FE388") }; if (jump && ribbon.SelectedItem != objTab) { if (was) cameFrom = Math.Min(Math.Max(0, ribbon.SelectedIndex), fixedTabs.Count - 1); ribbon.SelectedItem = objTab; }
    }
    Control[] ObjParts(string kind)
    {
        Func<string, string, string, string, Button> B = FaceButton; Control G(string n, params Button[] b) => Panel_(n, b); Func<string, Button[], Control> g = (n, b) => G(n, b); Control Next(params string[] c) => Panel_("Next steps", Smalls(c)); var ds = Panel_("This object", Tile("M10,3 A7,7 0 1 1 9.9,3 M15,15 L21,21", TDraw, "Zoom to", () => { if (ctx != null) ZoomTo_(ctx); }, "Show the whole object in the plan"), Tile("M5,5 L19,19 M19,5 L5,19", TDraw, "Close tab", () => { doc.Select(Array.Empty<Entity>(), false); Focus_(null); }, "Let go of the object  (Esc)"));
        return (kind switch
        {
            KPt => SurveyRibbon(B, G).Take(1).Append(Panel_("Point groups", Smalls("Properties|PGEDIT", "POINTSTYLE", "POINTLABELSTYLE", "Add points|PGADD", "Remove points|PGREMOVE", "Select points|PGSELECT", "By elevation|PGELEV", "Export|EXPORTPOINTS"))).Append(Next("Build the surface|SURFACE")), KSurf => SurveyRibbon(B, G).Skip(1).Concat(SurfaceRibbonParts(B, g)), KLot => ParcelRibbon(B, g), KLine => GradingRibbon(B, g).Take(2).Append(Next("Slopes from it|GRADING", "Breakline|BREAKLINE")), KGrade => GradingRibbon(B, g).Skip(2),
            KAl => RoadRibbon(B, g).Take(2).Append(Next("Design profile|PROFILEFIT", "Profile view|PROFILEVIEW", "Corridor|CORRIDOR", "Intersection|INTERSECTION", "Sheets|PLANSHEETS")), KProf => RoadRibbon(B, g).Skip(2).Append(Next("Corridor|CORRIDOR", "Superelevation|SUPERELEVATION", "Sheets|PLANSHEETS")), KCor => CorridorRibbon(B, g).Append(Next("Section sheets|SECTIONSHEETS", "Intersection|INTERSECTION")),
            KIx => PipeRibbon(B, g).Skip(4).Append(Panel_("Labels", Smalls("Label|INTERSECTIONLABEL"))), KNet => PipeRibbon(B, g).Take(3), KPaper => SheetRibbon(), _ => PlanRibbon(B, g)
        }).Concat(kind == KPaper ? Array.Empty<Control>() : new[] { ds }).ToArray();
    }

    // ---- tree ----
    sealed record Node(string Key, string Text, string Face, Ctx? C = null, string? Note = null, bool Bold = false) { public List<Node> Kids { get; init; } = new(); public string? List_ { get; init; } public string? Menu { get; init; } public Action? Open { get; init; } }
    readonly TreeView tree = new() { Background = Brushes.Transparent, SelectionMode = SelectionMode.Single }; readonly ListBox detail = new() { FontFamily = new(Ar.Mono), FontSize = 11, Background = Ui.Bg }; readonly TextBlock detailHead = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Ui.Dim, Margin = new(8, 3), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly HashSet<string> open_ = new() { "p", "surf", "al", "net", "ix", "cor" }; string treeFor = "\0"; bool treeBusy; string? treeAt; Grid mid = null!; bool sideOn = true, toolOn = true;
    Control ToolPane()
    {
        tree.Styles.Add(new Style(x => x.OfType<TreeViewItem>()) { Setters = { new Setter(MinHeightProperty, 21.0), new Setter(FontSizeProperty, 12.0) } }); detail.Styles.Add(new Style(x => x.OfType<ListBoxItem>()) { Setters = { new Setter(MinHeightProperty, 0.0), new Setter(PaddingProperty, new Avalonia.Thickness(8, 1)) } });
        tree.SelectionChanged += (_, _) => { if (treeBusy || tree.SelectedItem is not TreeViewItem { Tag: Node n }) return; if (cmd.Busy) { Dispatcher.UIThread.Post(() => Reveal(ctx)); return; } treeAt = n.Key; if (n.C != null) { if (doc.Sel.Count + doc.SelPts.Count > 0) doc.Select(Array.Empty<Entity>(), false); PickIn(n.C); } ShowDetail(n); };
        detail.DoubleTapped += (_, _) => { if (detail.SelectedItem is ListBoxItem { Tag: Pt p }) { ShowLayout(null); plan.ZoomTo(new Box(p.X, p.Y, p.X, p.Y).Grow(15)); } };
        var x = Flat(Ui.Txt("×", Ui.Dim, 14), () => ShowTool(false), "Hide (TOOLSPACE shows it again)"); x.Padding = new(8, 0); var t = Ui.Txt("Toolspace", null, 12, true); t.Margin = new(10, 5); var head = new DockPanel { Background = Ui.Panel }; DockPanel.SetDock(x, Dock.Right); head.Children.Add(x); head.Children.Add(t);
        var sp = new GridSplitter { Background = Ui.Line, ResizeDirection = GridResizeDirection.Rows }; var g = new Grid { RowDefinitions = new("Auto,3*,4,Auto,*"), Background = Ui.Panel }; int i = 0; foreach (var c in new Control[] { head, tree, sp, detailHead, detail }) { Grid.SetRow(c, i++); g.Children.Add(c); } return g;
    }
    /// <summary>A parcel or feature line from the tree is selected in the drawing, so that the tools act on it.</summary>
    void PickIn(Ctx c) { var e = c.Kind == KLot ? doc.P.Entities.FirstOrDefault(x => x is ParcelEnt p && p.Title() == c.Name) : c.Kind == KLine ? doc.P.Entities.FirstOrDefault(x => x is PolyEnt p && p.Name == c.Name) : null; if (e != null) doc.Select(new[] { e }, false); else Focus_(c); }
    void ShowTool(bool on) { toolOn = on; Prefs.Set("TOOLSPACE", on ? "On" : "Off"); mid.ColumnDefinitions[0].Width = new(on ? 245 : 0); mid.ColumnDefinitions[1].Width = new(on ? 4 : 0); if (on) FillTree(); }
    void ShowSide(bool on) { if (sideOn == on) return; sideOn = on; Prefs.Set("SIDEPANEL", on ? "On" : "Off"); mid.ColumnDefinitions[3].Width = new(on ? 4 : 0); mid.ColumnDefinitions[4].Width = new(on ? 355 : 0); if (on) FillObject(); }

    Node Tree_()
    {
        var p = doc.P; Node N(string key, string text, string face, IEnumerable<Node> kids, string kind, string? list = null, Ctx? c = null) => new(key, text, face, c) { Kids = kids.ToList(), Menu = kind, List_ = list }; string C(string t, int n) => n == 0 ? t : $"{t} ({n})"; IEnumerable<Node> Cap(IEnumerable<Node> l, string key) { var a = l.Take(301).ToList(); return a.Count <= 300 ? a : a.Take(300).Append(new(key + "/more", "... more, use the list or QSELECT", "LIST")); }
        int Parts(PolyRole r) => p.Entities.Count(e => e is PolyEnt q && q.Role == r); var here = NowOf_Surface();
        var surf = p.Surfaces.Where(s => s.Name != here || !p.SurfaceOn).Select(s => new Node("surf/" + s.Name, s.Name, "SURFACE") { Menu = "surface2", List_ = "surface2:" + s.Name, Open = () => MakeCurrent(s) }).ToList();
        if (p.SurfaceOn || doc.Surf != null) surf.Insert(0, new("surf/@", here == "" ? "Ground" : here, "SURFACE", new(KSurf, here), doc.SurfError, true) { Menu = "surface", List_ = "surface", Kids = { new("surf/@/pts", "Survey points: " + (p.SurfaceGroup ?? "all ground points"), "ADDPOINT"), new("surf/@/br", C("Breaklines", Parts(PolyRole.Breakline)), "BREAKLINE") { Menu = "breaks" }, new("surf/@/bd", C("Boundaries and holes", Parts(PolyRole.Boundary) + Parts(PolyRole.Hole)), "BOUNDARY") { Menu = "bounds" }, new("surf/@/ed", C("Edits", p.Edits.Count), "ADDSURFACEPOINT") { Menu = "surface" } } });
        Node Road_(Road r)
        {
            var k = "al/" + r.Name; var kids = new List<Node> { new(k + "/pr", r.Pvis.Length > 1 ? "Profile: " + (r.ProfileName ?? "design") : "No design profile yet", "PROFILEFIT", new(KProf, r.Name)) { Menu = KProf, List_ = "pvis", Open = () => views.SelectedIndex = 2 } }; if (r.Others.Length > 0) kids.Add(new(k + "/op", C("Other profiles", r.Others.Length), "PROFILES", new(KProf, r.Name)) { Menu = KProf });
            if (r.Offsets.Length > 0) kids.Add(new(k + "/of", C("Offset lines", r.Offsets.Length), "OFFSETALIGN", new(KAl, r.Name)) { Menu = KAl }); if (r.Samples != null) kids.Add(new(k + "/sl", "Sample lines", "SAMPLELINES", new(KCor, r.Name)) { Menu = KCor, Open = () => views.SelectedIndex = 3 }); var bad = ReferenceEquals(r, doc.Road) ? string.Join("\n", doc.Calc!.Al.Errors) : ""; return new(k, r.Name, "ALIGNMENT", new(KAl, r.Name), bad == "" ? null : bad, ReferenceEquals(r, doc.Road)) { Kids = kids, Menu = KAl, List_ = "pis", Open = () => ZoomTo_(new(KAl, r.Name)) };
        }
        var cor = p.Roads.Where(r => r.Pvis.Length > 1).Select(r => { var act = ReferenceEquals(r, doc.Road); return new Node("cor/" + r.Name, r.Name, "CORRIDOR", new(KCor, r.Name), act ? doc.Calc!.CorridorError : null, act) { Menu = KCor, List_ = "volumes", Open = () => views.SelectedIndex = 3, Kids = { new("cor/" + r.Name + "/as", C("Typical sections", r.Assemblies.Length + 1), "ASSEMBLY", new(KCor, r.Name)) { Menu = KCor, Open = () => Go("ASSEMBLY") }, new("cor/" + r.Name + "/rg", C("Regions", r.Regions.Length), "REGION", new(KCor, r.Name)) { Menu = KCor, Open = () => Go("REGION") } } }; });
        var fl = p.Entities.OfType<PolyEnt>().Where(e => e.Name != null).ToList(); var lots = p.Entities.OfType<ParcelEnt>().OrderBy(e => e.Number).ToList();
        return new("p", NameOf(files[at]), "NEW", Bold: true)
        {
            Kids = new()
            {
                N("pts", C("Points", p.Points.Count), "ADDPOINT", Array.Empty<Node>(), KPt, "points", new(KPt, "")), N("grp", C("Point groups", p.Groups.Count), "POINTGROUP", p.Groups.Select(g => new Node("grp/" + g.Name, g.Name + (g.Hidden ? "  (hidden)" : ""), "POINTGROUP", new(KPt, g.Name)) { Menu = "group", List_ = "group", Open = () => Go("PGEDIT") }), "groups"),
                N("surf", C("Surfaces", surf.Count), "SURFACE", surf, KSurf), N("al", C("Alignments", p.Roads.Count), "ALIGNMENT", Cap(p.Roads.Select(Road_), "al"), "aligns"), N("cor", C("Corridors", p.Roads.Count(r => r.Pvis.Length > 1)), "CORRIDOR", Cap(cor, "cor"), "cors"),
                N("ix", C("Intersections", p.Junctions.Count), "INTERSECTION", p.Junctions.Select(j => new Node("ix/" + j.Name, j.Name, "INTERSECTION", new(KIx, j.Name), doc.Joined(j) is var q && q.Error != null ? q.Error : q.R!.Notes.Count > 0 ? string.Join("\n", q.R.Notes) : null) { Menu = KIx, List_ = "ix", Open = () => ZoomTo_(new(KIx, j.Name)) }), "ixs"),
                N("net", C("Pipe networks", p.Networks.Count), "PIPENETWORK", p.Networks.Select(n => new Node("net/" + n.Name, n.Name, "PIPENETWORK", new(KNet, n.Name)) { Menu = KNet, List_ = "pipes", Open = () => ZoomTo_(new(KNet, n.Name)), Kids = { new("net/" + n.Name + "/p", C("Pipes", n.P.Length), "PIPENETWORK", new(KNet, n.Name)) { Menu = KNet, List_ = "pipes" }, new("net/" + n.Name + "/s", C("Structures", n.S.Length), "NETPART", new(KNet, n.Name)) { Menu = KNet, List_ = "structs" } } }), "nets"),
                N("fl", C("Feature lines", fl.Count), "FEATURELINE", Cap(fl.Select(e => e.Name!).Distinct().Select(n => new Node("fl/" + n, n, "FEATURELINE", new(KLine, n)) { Menu = KLine, Open = () => ZoomTo_(new(KLine, n)) }), "fl"), "flines"), N("gr", C("Gradings", p.Gradings.Count), "GRADING", p.Gradings.Select(g => new Node("gr/" + g.Name, g.Name, "GRADING", new(KGrade, g.Name), doc.Graded(g).Error) { Menu = KGrade, Open = () => Go("GRADINGEDIT") }), "grades"),
                N("lot", C("Parcels", lots.Count), "PARCELCREATE", Cap(lots.Select(e => e.Title()).Distinct().Select(n => new Node("lot/" + n, n, "PARCELCREATE", new(KLot, n)) { Menu = KLot, Open = () => ZoomTo_(new(KLot, n)) }), "lot"), "lots", "lots"), N("sh", C("Layouts", p.Layouts.Count), "LAYOUT", Cap(p.Layouts.Select(l => new Node("sh/" + l.Name, l.Name, "LAYOUT") { Menu = "sheet", Open = () => ShowLayout(l.Name) }), "sh"), "sheets")
            }
        };
    }
    void FillTree()
    {
        if (!toolOn || mid == null) return; var root = Tree_(); var b = new StringBuilder(); void Sign(Node n) { b.Append(n.Key).Append('\t').Append(n.Text).Append('\t').Append(n.Note).Append(n.Bold ? "*\n" : "\n"); foreach (var k in n.Kids) Sign(k); } Sign(root); TreeViewItem? sel = null; var all = new Dictionary<string, Node>(); void Map(Node n) { all[n.Key] = n; foreach (var k in n.Kids) Map(k); } Map(root);
        if (b.ToString() is var now && now != treeFor)
        {
            treeFor = now; treeBusy = true; try { tree.Items.Clear(); tree.Items.Add(Item_(root)); if (sel != null) tree.SelectedItem = sel; } finally { treeBusy = false; }
        }
        else { void Again(TreeViewItem t) { if (t.Tag is Node n && all.TryGetValue(n.Key, out var m)) t.Tag = m; foreach (var k in t.Items.OfType<TreeViewItem>()) Again(k); } foreach (var t in tree.Items.OfType<TreeViewItem>()) Again(t); }
        if (treeAt != null && all.TryGetValue(treeAt, out var at)) ShowDetail(at); else NoDetail();

        TreeViewItem Item_(Node n)
        {
            var f = Face(n.Face); var t = new TextBlock { Text = n.Text, FontWeight = n.Bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center, Foreground = n.Note != null ? Ui.Warn : Brushes.White }; var h = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Background = Brushes.Transparent, Children = { Icon_(f.Icon, f.Tint, 13), t } }; if (n.Note != null) { t.Text += "  !"; ToolTip.SetTip(h, n.Note); }
            var i = new TreeViewItem { Header = h, Tag = n, IsExpanded = open_.Contains(n.Key) }; foreach (var k in n.Kids) i.Items.Add(Item_(k)); if (n.Key == treeAt) sel = i;
            i.PropertyChanged += (_, e) => { if (e.Property == TreeViewItem.IsExpandedProperty && !treeBusy) { if (i.IsExpanded) open_.Add(n.Key); else open_.Remove(n.Key); } };
            h.Tapped += (_, _) => { if (tree.SelectedItem == i && !cmd.Busy && doc.Sel.Count == 0 && (i.Tag as Node)?.C is { Kind: KLot or KLine } c) PickIn(c); }; // a command let go of it
            h.DoubleTapped += (_, e) => { if ((i.Tag as Node)?.Open is { } o && !cmd.Busy) { e.Handled = true; Dispatcher.UIThread.Post(o); } }; h.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(h).Properties.IsRightButtonPressed) return; e.Handled = true; tree.SelectedItem = i; if (cmd.Busy) return; var m = NodeMenu((Node)i.Tag!); if (m.Count > 0) new ContextMenu { ItemsSource = m }.Open(h); }; return i;
        }
    }
    /// <summary>Marks in the tree what was clicked in the plan.</summary>
    void Reveal(Ctx? c)
    {
        if (c != null && toolOn) foreach (var root in tree.Items.OfType<TreeViewItem>()) foreach (var g in root.Items.OfType<TreeViewItem>()) foreach (var i in g.Items.OfType<TreeViewItem>()) if (i.Tag is Node n && n.C == c) { g.IsExpanded = true; treeBusy = true; try { tree.SelectedItem = i; } finally { treeBusy = false; } treeAt = n.Key; ShowDetail(n); i.BringIntoView(); return; }
        treeBusy = true; try { tree.SelectedItem = null; } finally { treeBusy = false; } treeAt = null; NoDetail();
    }
    static readonly FontFamily detail_ = new(Ar.On ? Ar.Font : "Inter");
    void NoDetail() { detailHead.Text = "Click something in the tree to see its data"; detailHead.FontFamily = (Ar.On ? detail_ : FontFamily.Default); detail.ItemsSource = null; }
    void ShowDetail(Node n)
    {
        const int cap = 1000; string F(double? v, string f = "0.00") => v is { } x ? x.ToString(f, Geo.Inv) : "-"; string R(params (string T, int W)[] c) => Ar.Row(string.Concat(c.Select(x => Ar.Pad(x.T, x.W, false) + " "))); string H(params (string T, int W)[] c) => Ar.Row(string.Concat(c.Select(x => Ar.Pad(x.T, x.W) + " "))); var rows = new List<(string T, Pt? At)>(); string head = ""; var p = doc.P; Road? road = n.C != null && OfRoad(n.C.Kind) ? p.Roads.FirstOrDefault(r => r.Name == n.C.Name) : null;
        switch (n.List_?.Split(':')[0])
        {
            case "points" or "group": { var l = n.List_ == "group" ? MembersOf(n.C!.Name) : p.Points; head = H((Ar.No, -6), ("Z", 8), ("Description", -14), ("E", 11), ("N", 12)); rows.AddRange(l.Take(cap).Select(q => (R((q.Id, -6), (q.NoZ ? "-" : F(q.Z), 8), (q.Desc, -14), (F(q.E), 11), (F(q.N), 12)), (Pt?)q.P()))); if (l.Count > cap) rows.Add(($"... {l.Count - cap} more (EDITPOINTS)", null)); break; }
            case "surface" when doc.Surf is { } s: { var t = s.Stats(); head = "Surface"; rows.AddRange(new[] { $"Points      {t.Points:#,0}", $"Triangles   {t.Triangles:#,0}", $"Lowest      {F(t.MinZ)}", $"Highest     {F(t.MaxZ)}", $"Plan area   {F(t.Area2D, "#,0")} m²", $"3D area     {F(t.Area3D, "#,0")} m²" }.Select(x => (x, (Pt?)null))); break; }
            case "surface2" when p.Surfaces.FirstOrDefault(s => "surface2:" + s.Name == n.List_) is { } o: head = "Other surface"; rows.Add(($"Triangles   {o.Mesh.T.Length / 3:#,0}", null)); rows.Add(("Double-click its name to make it current.", null)); break;
            case "pis" when road != null: head = H(("PI", -3), ("E", 11), ("N", 12), ("R", 7)); rows.AddRange(road.Pis.Select((q, i) => (R(($"{i + 1}", -3), (F(q.X), 11), (F(q.Y), 12), (F(q.R, "0.#"), 7)), (Pt?)q.P()))); break;
            case "pvis" when road != null: { var al = doc.Of(road).Al; head = H(("Station", 10), ("Level", 9), ("Curve L", 8)); rows.AddRange(road.Pvis.Select(q => (R((al.Sta(q.S), 10), (F(q.Z, "0.000"), 9), (F(q.L, "0.#"), 8)), al.Elems.Count > 0 && q.S >= al.Start && q.S <= al.End ? (Pt?)al.At(q.S).P : null))); break; }
            case "volumes" when road != null: if (doc.Of(road).Cor is { } c) { head = "Corridor"; rows.Add(($"Cut   {F(c.Cut, "#,0")} m³", null)); rows.Add(($"Fill  {F(c.Fill, "#,0")} m³", null)); rows.Add(($"Sections  {c.Sections.Count}", null)); foreach (var w in c.Warnings) rows.Add((w, null)); } else { head = "No corridor"; rows.Add((doc.Of(road).CorridorError ?? "", null)); } break;
            case "ix" when p.Junctions.FirstOrDefault(j => j.Name == n.C!.Name) is { } j: { var (r, e) = doc.Joined(j); head = "Intersection"; rows.Add(($"Main  {j.Main}" + (r == null ? "" : "  " + doc.Of(doc.P.Roads.First(x => x.Name == j.Main)).Al.Sta(r.SMain)), null)); rows.Add(($"Side  {j.Side}" + (r == null ? "" : "  " + doc.Of(doc.P.Roads.First(x => x.Name == j.Side)).Al.Sta(r.SSide)), null)); if (r != null) foreach (var q in r.Returns) rows.Add(($"{q.Name}  R {F(q.R, "0.##")}", q.Centre)); foreach (var w in e != null ? new() { e } : r!.Notes) rows.Add((w, null)); break; }
            case "pipes" when p.Networks.FirstOrDefault(x => x.Name == n.C!.Name) is { } net: head = H(("Pipe", -7), ("mm", 5), ("L", 7), ("%", 6), ("From", -6), ("To", -6)); rows.AddRange(net.P.Take(cap).Select(q => { double L = Drainage.Len(net, q); return (R((q.Name, -7), (F(q.D * 1000, "0"), 5), (F(L, "0.0"), 7), (F((q.Z0 - q.Z1) / L * 100), 6), (q.From, -6), (q.To, -6)), (Pt?)((net.Struct(q.From)!.P() + net.Struct(q.To)!.P()) * .5)); })); break;
            case "structs" when p.Networks.FirstOrDefault(x => x.Name == n.C!.Name) is { } nt: head = H(("Name", -7), ("Kind", -8), ("Rim", 8), ("Depth", 6)); rows.AddRange(nt.S.Take(cap).Select(q => (R((q.Name, -7), (Ar.T(q.Kind.ToString()), -8), (F(q.Rim), 8), (F(q.Rim - Drainage.Bottom(nt, q)), 6)), (Pt?)q.P()))); break;
            case "lots": head = H(("Parcel", -12), ("Area m²", 12)); rows.AddRange(p.Entities.OfType<ParcelEnt>().OrderBy(q => q.Number).Take(cap).Select(q => (R((q.Title(), -12), (F(q.Area(), "#,0.00"), 12)), (Pt?)Middle(Box.Of(q.Path(1)))))); break;
        }
        Ar.Ltr(detail, Ar.Table(head)); Ar.Ltr(detailHead, Ar.Table(head)); detailHead.Text = head == "" ? n.Text : head; detailHead.FontFamily = head == "" ? (Ar.On ? detail_ : FontFamily.Default) : detail.FontFamily; detail.ItemsSource = rows.Select(x => new ListBoxItem { Content = x.T, Tag = x.At }).ToList();
    }
    List<object> NodeMenu(Node n)
    {
        var m = new List<object>(); void A(params string[] l) => m.AddRange(Menu_(l)); void X(string t, Action a) => m.Add(Item(t, a)); if (n.C is { Name: not "" } c && n.Menu != KSurf) { m.AddRange(ObjMenu(c)); return m; }
        switch (n.Menu)
        {
            case KPt: A(New_[KPt]); A("-", "Export points...|EXPORTPOINTS"); if (doc.P.Points.Count > 0) X("Zoom to", () => ZoomTo_(new(KPt, ""))); break;
            case "groups": A("New point group...|POINTGROUP", "Point group by elevation...|PGELEV", "Export points...|EXPORTPOINTS", "-", "Point styles...|POINTSTYLE", "Point label styles...|POINTLABELSTYLE", "Label properties...|LABELPROPS", "Label styles...|LABELSTYLES"); break; case KSurf: A(New_[KSurf]); A("-", "Make another surface current...|SETSURFACE", "Paste a surface into this one...|PASTESURFACE"); break;
            case "surface2": { var name = n.List_![9..]; if (doc.P.Surfaces.FirstOrDefault(s => s.Name == name) is not { } s) break; X("Make current", () => MakeCurrent(s)); X("Delete", () => { doc.Edit("Delete surface", p => p.Surfaces.Remove(s)); Say($"Surface \"{name}\" deleted. UNDO restores it."); }); break; }
            case "breaks": A("Add breaklines|BREAKLINE", "Check lines that cross|BREAKCHECK", "Take lines out of the surface|UNROLE"); break; case "bounds": A("Add boundary|BOUNDARY", "Add a hole|SURFACEHOLE", "Take lines out of the surface|UNROLE"); break;
            case "aligns": A(New_[KAl]); break; case "cors": A(New_[KCor]); break; case "ixs": A(New_[KIx]); break; case "nets": A(New_[KNet]); break; case "flines": A(New_[KLine]); break; case "grades": A(New_[KGrade]); break; case "lots": A(New_[KLot]); A("-", "Area table|PARCELTABLE"); break;
            case "sheets": A("New layout...|LAYOUT", "Plan and profile sheets...|PLANSHEETS", "Cross-section sheets...|SECTIONSHEETS", "-", "List of sheets|SHEETLIST", "Plot...|PLOTLAYOUT"); break; case "sheet": { var name = n.Key[3..]; X("Open", () => ShowLayout(name)); foreach (var (t, a) in new[] { ("Rename...", "Rename"), ("Copy...", "Copy"), ("Delete", "Delete") }) X(t, () => { ShowLayout(name); layoutAct = a; Go("LAYOUT"); }); m.Add(new Separator()); X("Plot...", () => { ShowLayout(name); Go("PLOTLAYOUT"); }); break; }
        }
        if (n.Key == "p") A("Open...|OPEN", "Save|SAVE", "Save as...|SAVEAS", "-", "Import a drawing...|IMPORTDWG", "Import LandXML...|IMPORTXML", "-", "Drawing units...|UNITS", "Zoom extents|ZOOMEXTENTS"); return m;
    }
    /// <summary>What can be done with one design object; also the top of the right-click menu in the plan.</summary>
    List<object> ObjMenu(Ctx c)
    {
        var m = new List<object>(); void X(string t, Action a) => m.Add(Item(t, a)); if (c.Kind != KSheet) X("Zoom to", () => ZoomTo_(c)); void A(params string[] l) { m.AddRange(Menu_(l)); }
        void Names(int i) => X("Edit in the side panel", () => { ShowSide(true); side.SelectedIndex = i; });
        switch (c.Kind)
        {
            case KPt when c.Name == "": A("Edit points...|EDITPOINTS", "New point group...|POINTGROUP", "-", "Point styles...|POINTSTYLE", "Point label styles...|POINTLABELSTYLE", "Label properties...|LABELPROPS", "Label styles...|LABELSTYLES"); break;
            case KPt: X("Properties...", () => GroupRun("PGEDIT", c.Name)); X("Add points by selection", () => GroupRun("PGADD", c.Name)); X("Remove points by selection", () => GroupRun("PGREMOVE", c.Name)); A("Select its points|PGSELECT"); X("Export its points...", () => GroupRun("EXPORTPOINTS", c.Name)); X("Build the surface from it", () => SurfaceFrom(c.Name)); X("Show or hide", () => EditGroup(c.Name, "Show or hide group", g => g with { Hidden = !g.Hidden })); m.Add(new Separator()); X("Delete", () => DeleteGroup(c.Name)); break;
            case KSurf: Names(1); A("Colour by level or slope...|SURFACESTYLE", "-", "Add breaklines|BREAKLINE", "Add boundary|BOUNDARY", "Add a hole|SURFACEHOLE", "Label contours|CONTOURLABELLINE", "Label properties...|LABELPROPS", "Label styles...|LABELSTYLES", "-", "Volume between two surfaces...|SURFVOL", "Raise or lower...|RAISESURFACE", "Keep a copy...|SURFSAVE"); break;
            case KAl: Names(0); X("Rename...", async () => { if (doc.Road is { } r && await Dlg.Form(this, "Rename alignment", null, Tx("Name", r.Name)) is { } f && f[0].Trim() is { Length: > 0 } nm) { if (nm != r.Name && doc.P.Roads.Any(q => q.Name.Equals(nm, StringComparison.OrdinalIgnoreCase))) Say($"There is already a road \"{nm}\"."); else doc.SetRoad("Rename road", q => q with { Name = nm }); } }); A("Edit PIs...|PIEDIT", "Elements table|ALIGNTABLE", "Station equations...|STATIONEQ", "Labels...|ALIGNLABELS", "Reverse|ALIGNREVERSE", "-"); X("Show its profile", () => views.SelectedIndex = 2); A("Offset line...|OFFSETALIGN", "Intersection...|INTERSECTION", "Sheets along it...|PLANSHEETS", "-", "Delete|DELROAD"); break;
            case KProf: X("Show", () => views.SelectedIndex = 2); Names(0); A("Best fit to the ground...|PROFILEFIT", "Add a PVI|PVIADD", "Raise or lower...|PROFILERAISE", "Curves to the minimum K...|PROFILECURVES", "PVI table|PROFILETABLE", "-", "Design profiles...|PROFILES", "Draw it in the plan...|PROFILEVIEW"); break;
            case KCor: X("Show sections", () => views.SelectedIndex = 3); X("Show volumes", () => views.SelectedIndex = 4); A("Settings...|CORRIDOR", "Typical section...|ASSEMBLY", "Regions...|REGION", "Superelevation...|SUPERELEVATION", "-", "Surface...|CORRIDORSURFACE", "Quantities|QUANTITIES", "Section sheets...|SECTIONSHEETS"); break;
            case KIx: A("Properties...|INTERSECTIONEDIT", "Fit the side road's profile...|INTERSECTIONPROFILE", "Curb returns|INTERSECTIONTABLE", "Surface...|INTERSECTIONSURFACE", "Label|INTERSECTIONLABEL", "-", "Delete|INTERSECTIONDELETE"); break;
            case KNet: A("Rules and sizes...|NETSETTINGS", "Edit a pipe or structure|NETPART", "Draw more pipes|PIPENETWORK", "Apply rules|APPLYRULES", "-", "Catchments from the surface...|CATCHMENTS", "Flow and pipe sizes...|ANALYZENETWORK", "Return periods|STORMCHECK", "Parts table|NETTABLE", "Catchment table|CATCHMENTTABLE", "Trench quantities...|NETTRENCH", "Show in the profile|NETPROFILE", "Export to SWMM...|SWMMOUT", "-", "Delete...|NETDELETE"); break;
            case KGrade: A("Properties...|GRADINGEDIT", "Volumes...|GRADINGVOLUME", "Surface...|GRADINGSURFACE", "Edge lines|GRADINGLINES", "-", "Delete|GRADINGDELETE"); break;
            case KLine: Names(3); A("Levels...|FLELEV", "Set grade|FLGRADE", "Levels from a surface|FLSURF", "Labels|FLLABEL", "-", "Slopes from it...|GRADING", "Breakline of the surface|BREAKLINE", "-", "Erase|ERASE"); break;
            case KLot: A("Properties...|PARCELEDIT", "Divide|PARCELSPLIT", "Side labels|PARCELLABEL", "Report|PARCELREPORT", "-", "Erase|ERASE"); break;
        }
        return m;
    }

    // ---- start page and recent files ----
    readonly Border start = new() { Background = Ui.Bg, IsVisible = false }; string? lastPath;
    static List<string> Recents() => Prefs.Get("RECENT", "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
    static void Remember(string f) { f = Path.GetFullPath(f); Prefs.Set("RECENT", string.Join('\n', Recents().Where(x => !x.Equals(f, StringComparison.OrdinalIgnoreCase)).Prepend(f).Take(12))); }
    void OpenRecent(string f)
    {
        try { if (!File.Exists(f)) { Say($"{f} is not there any more."); Prefs.Set("RECENT", string.Join('\n', Recents().Where(x => x != f))); if (start.IsVisible) StartPage(); return; } OpenPath(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Say("Error: " + e.Message); }
    }
    void StartPage()
    {
        Control Line(string icon, string color, string head, string? sub, Action a) { var t = new StackPanel { Children = { Ui.Txt(head, null, 13) } }; if (sub != null) t.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = Ui.Dim, TextTrimming = TextTrimming.PrefixCharacterEllipsis, MaxWidth = 380 }); var b = Flat(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Icon_(icon, color, 22), t } }, a); b.Padding = new(10, 6); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Left; return b; }
        string I(string c) => Face(c).Icon; Control Run(string c, string t, string s) => Line(I(c), Face(c).Tint, t, s, () => Go(c)); var rec = Recents(); var r = Ui.Col(Ui.Txt("Recent", null, 15, true)); r.Spacing = 2; foreach (var f in rec) r.Children.Add(Line(I("OPEN"), TSurf, Path.GetFileName(f), Path.GetDirectoryName(f), () => OpenRecent(f))); if (rec.Count == 0) r.Children.Add(Ui.Txt("Projects that you open or save are listed here.", Ui.Dim));
        var left = Ui.Col(Ui.Txt("Start", null, 15, true), Line(I("NEW"), TRoad, "New project", "Empty, in metres", () => { start.IsVisible = false; Go("NEW"); }), Run("OPEN", "Open...", "Masar project, DWG or DXF"), Run("DEMO", "Demo project", "Made-up ground with a road, to try the tools"), Ui.Txt("A road from start to end", null, 15, true), Run("IMPORTPOINTS", "1. Survey points", "From a CSV or TXT file"), Run("SURFACE", "2. Ground surface", "Triangles and contours from the points"), Run("ALIGNMENT", "3. Alignment", "Click the PIs, then set the radii on the right"), Run("PROFILEFIT", "4. Design profile", "Fit a line to the ground, then drag its PVIs"), Run("CORRIDOR", "5. Corridor", "Typical section, slopes and volumes"), Run("PLANSHEETS", "6. Sheets", "Plan and profile, ready for PDF")); left.Spacing = 2; left.Children[4].Margin = new(0, 14, 0, 0);
        var g = new Grid { ColumnDefinitions = new("*,*"), MaxWidth = 960, Margin = new(30, 24), VerticalAlignment = VerticalAlignment.Top }; g.Children.Add(left); Grid.SetColumn(r, 1); r.Margin = new(30, 0, 0, 0); g.Children.Add(r); start.Child = new ScrollViewer { Content = g }; start.IsVisible = true;
    }
    void RegisterShell()
    {
        cmd.Add("TOOLSPACE", "SHOWTS TOOLSPACECLOSE PROSPECTOR", () => { ShowTool(!toolOn); return Task.CompletedTask; }); cmd.Add("STARTPAGE", "GOTOSTART", () => { StartPage(); return Task.CompletedTask; }); cmd.Tips["TOOLSPACE"] = "Show or hide the tree of the project"; cmd.Tips["STARTPAGE"] = "New, open and recent projects";
        cmd.Started += c => { if (start.IsVisible) start.IsVisible = false; }; plan.Civil = ClickCivil; doc.Changed += KeepCtx; doc.SelChanged += PickedKind;
    }
}
