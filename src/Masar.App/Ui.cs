using Avalonia.Interactivity;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Masar.Core;
namespace Masar.App;

public static class Ui
{
    public static readonly IBrush Bg = Brush.Parse("#15191F"), Panel = Brush.Parse("#20262E"), Line = Brush.Parse("#343C47"), Dim = Brush.Parse("#9AA5B1"), Accent = Brush.Parse("#4DA3FF"), Warn = Brush.Parse("#FFB454"), Good = Brush.Parse("#5BD18B");
    public static readonly Typeface Face = new(Ar.On ? Ar.Font : "Inter, Segoe UI, DejaVu Sans");
    public static string N(double v, int d = 3) => v.ToString("0." + new string('#', d), Geo.Inv);
    /// <summary>A typed number, also with Arabic digits. A comma is refused: 2,5 is a point everywhere else, and 1,500 may mean either 1.5 or 1500.</summary>
    public static bool Num(string? s, out double v) => double.TryParse(Geo.Digits(Ar.In(s ?? "").Trim()), System.Globalization.NumberStyles.Float, Geo.Inv, out v) && double.IsFinite(v);
    /// <summary>What to say about a text that is not a number.</summary>
    public static string NotNum(string? s) => s?.Contains(',') == true ? "write decimals with a point (2.5) and thousands without a comma (1500)." : "enter a number.";

    public static FormattedText Ft(string s, double size, IBrush b) => Own(Ar.Show(s, false), size, b);
    /// <summary>Text of the drawing itself, the same in every edition.</summary>
    public static FormattedText Own(string s, double size, IBrush b) => new(s, Geo.Inv, Ar.Rtl(s) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Face, size, b);
    public static TextBlock Txt(string s, IBrush? b = null, double size = 12, bool bold = false) => new() { Text = s, Foreground = b ?? Brushes.White, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static Button Btn(string s, Action a, string? tip = null) { var b = new Button { Content = s, FontSize = 12, Padding = new(10, 4) }; b.Click += (_, _) => a(); if (tip != null) ToolTip.SetTip(b, tip); return b; }
    public static StackPanel Col(params Control[] c) { var p = new StackPanel { Spacing = 6 }; p.Children.AddRange(c); return p; }
    public static WrapPanel Row(params Control[] c) { var p = new WrapPanel(); foreach (var x in c) { x.Margin = new(0, 0, 6, 4); p.Children.Add(x); } return p; }
    public static TextBlock Head(string s) => new() { Text = s, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Accent, Margin = new(0, 10, 0, 0) };

    public static Control Field(string label, Control c)
    {
        var g = new Grid { ColumnDefinitions = new("150,*") }; var t = Txt(label, Dim); g.Children.Add(t); Grid.SetColumn(c, 1); g.Children.Add(c); return g;
    }
}

/// <summary>Small editable numeric grid. Values refresh in place so keyboard focus survives an edit.</summary>
public sealed class NumTable : Grid
{
    readonly int cols; readonly Action<List<double[]>> commit; readonly int[] dec; List<double[]> rows = new(); readonly List<TextBox[]> cells = new();
    public NumTable(string[] heads, int[] decimals, Action<List<double[]>> onCommit)
    {
        cols = heads.Length; commit = onCommit; dec = decimals; ColumnDefinitions = new("26," + string.Join(",", heads.Select(_ => "*")) + ",24"); RowDefinitions.Add(new(GridLength.Auto));
        for (int i = 0; i < cols; i++) { var t = Ui.Txt(heads[i], Ui.Dim, 11); SetColumn(t, i + 1); Children.Add(t); }
    }
    public void Set(List<double[]> r)
    {
        rows = r;
        if (cells.Count != r.Count)
        {
            Children.RemoveRange(cols, Children.Count - cols); cells.Clear(); RowDefinitions.RemoveRange(1, RowDefinitions.Count - 1);
            for (int i = 0; i < r.Count; i++)
            {
                RowDefinitions.Add(new(GridLength.Auto)); var id = Ui.Txt((i + 1).ToString(), Ui.Dim, 11); SetRow(id, i + 1); Children.Add(id); var row = new TextBox[cols]; int ri = i;
                for (int c = 0; c < cols; c++)
                {
                    int ci = c; var b = new TextBox { FontSize = 11, MinHeight = 22, MinWidth = 0, Padding = new(3, 2), Margin = new(0, 0, 2, 2) }; row[c] = b; SetRow(b, i + 1); SetColumn(b, c + 1); Children.Add(b);
                    void Go() { if (ri >= rows.Count || b.Text == Ui.N(rows[ri][ci], dec[ci])) return; if (!Ui.Num(b.Text, out var v)) { b.Text = Ui.N(rows[ri][ci], dec[ci]); return; } var n = rows.Select(x => (double[])x.Clone()).ToList(); n[ri][ci] = v; commit(n); Show(); }
                    b.LostFocus += (_, _) => Go(); b.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } };
                }
                cells.Add(row); var x = new Button { Content = "×", Padding = new(5, 0), FontSize = 12, Background = Brushes.Transparent }; ToolTip.SetTip(x, "Delete row"); SetRow(x, i + 1); SetColumn(x, cols + 1); Children.Add(x);
                x.Click += (_, _) => { var n = rows.Where((_, k) => k != ri).ToList(); commit(n); };
            }
        }
        Show();
    }
    void Show() { for (int i = 0; i < cells.Count && i < rows.Count; i++) for (int c = 0; c < cols; c++) { var s = Ui.N(rows[i][c], dec[c]); if (cells[i][c].Text != s) cells[i][c].Text = s; } }
}

public static class Dlg
{
    static Window Make(string title, Control body, double w = 420) => new() { Title = title, Width = w, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new Border { Padding = new(18), Child = body }, Background = Ui.Panel };

    /// <summary>Returns the index of the pressed button, or -1 when closed.</summary>
    public static async Task<int> Ask(Window owner, string title, string text, params string[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
        var w = Make(title, Ui.Col(new ScrollViewer { MaxHeight = 380, Content = Ui.Txt(text, null, 13) }, row), 460); int r = -1;
        // a destructive first button is never the one Enter presses: the safe last button is
        bool danger = buttons.Length > 1 && new[] { "Delete", "Remove", "Replace", "Purge", "Erase", "Overwrite", "Discard" }.Any(x => buttons[0].StartsWith(x, StringComparison.OrdinalIgnoreCase));
        for (int i = 0; i < buttons.Length; i++) { int k = i; var b = Ui.Btn(buttons[i], () => { r = k; w.Close(); }); b.IsDefault = danger ? i == buttons.Length - 1 : i == 0; b.IsCancel = i == buttons.Length - 1; row.Children.Add(b); }
        w.Opened += (_, _) => row.Children[danger ? buttons.Length - 1 : 0].Focus(); await w.ShowDialog(owner); return r;
    }

    /// <summary>A long text to read, that can be copied, under a short one. Returns the button, or -1 when closed.</summary>
    public static async Task<int> Read(Window owner, string title, string head, string text, params string[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 10, 0, 0) }; var b = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxHeight = 300, FontSize = 13 }; var w = Make(title, Ui.Col(Ui.Txt(head, null, 13), b, row), 620); int r = -1;
        for (int i = 0; i < buttons.Length; i++) { int k = i; var x = Ui.Btn(buttons[i], () => { r = k; w.Close(); }); x.IsCancel = i == buttons.Length - 1; row.Children.Add(x); } w.Opened += (_, _) => row.Children[0].Focus(); await w.ShowDialog(owner); return r;
    }
    /// <summary>Runs long work beside a window that tells what happens and can stop it; null when stopped.</summary>
    public static async Task<string?> Work(Window owner, string title, Func<Action<string>, CancellationToken, Task<string>> work)
    {
        using var end = new CancellationTokenSource(); var log = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 220, FontSize = 12 }; var bar = new ProgressBar { IsIndeterminate = true, Height = 4 }; var no = Ui.Btn("Stop", () => { }); no.HorizontalAlignment = HorizontalAlignment.Right; no.IsCancel = true; var w = Make(title, Ui.Col(log, bar, no), 560); bool done = false; Task<string>? t = null;
        void Halt() { no.IsEnabled = false; end.Cancel(); } no.Click += (_, _) => Halt(); void Tell(string s) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { log.Text = (log.Text is { Length: > 0 } x ? x + "\n" : "") + s; log.CaretIndex = log.Text.Length; });
        w.Closing += (_, e) => { if (!done) { e.Cancel = true; Halt(); } }; w.Opened += async (_, _) => { t = work(Tell, end.Token); try { await t; } catch { /* told by the caller */ } done = true; w.Close(); }; await w.ShowDialog(owner); try { return await t!; } catch (OperationCanceledException) when (end.IsCancellationRequested) { return null; }
    }

    /// <summary>Text of several lines; null when cancelled.</summary>
    public static async Task<string?> Memo(Window owner, string title, string text)
    {
        var b = new TextBox { Text = text, AcceptsReturn = true, Height = 180, TextWrapping = TextWrapping.Wrap, FontSize = 13 }; string? r = null; var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 10, 0, 0) }; var w = Make(title, Ui.Col(b, row), 460); var no = Ui.Btn("Cancel", w.Close); no.IsCancel = true;
        row.Children.Add(Ui.Btn("OK", () => { r = b.Text ?? ""; w.Close(); })); row.Children.Add(no); w.Opened += (_, _) => b.Focus(); await w.ShowDialog(owner); return r?.Replace("\r", "");
    }
    public sealed record F(string Label, string Value, string[]? Options = null, bool Number = true) { /// <summary>A secret: the letters are not shown.</summary>
        public bool Hidden { get; init; } }
    /// <summary>Simple form; null when cancelled. Numbers are validated before the form can close.</summary>
    public static async Task<string[]?> Form(Window owner, string title, string? note, params F[] fields)
    {
        var col = Ui.Col(); if (note != null) col.Children.Add(Ui.Txt(note, Ui.Dim)); var ctl = new List<Control>();
        foreach (var f in fields) { Control c = f.Options is { } o ? new ComboBox { ItemsSource = o, SelectedItem = f.Value, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 } : new TextBox { Text = f.Value, FontSize = 12, PasswordChar = f.Hidden ? '\u2022' : default }; ctl.Add(c); col.Children.Add(Ui.Field(f.Label, c)); }
        var err = Ui.Txt("", Ui.Warn); col.Children.Add(err); var w = Make(title, col); string[]? r = null;
        string V(int i) => ctl[i] is ComboBox c ? (string?)c.SelectedItem ?? "" : ((TextBox)ctl[i]).Text ?? "";
        var ok = Ui.Btn("OK", () => { for (int i = 0; i < fields.Length; i++) if (fields[i].Options == null && fields[i].Number && !Ui.Num(V(i), out _)) { err.Text = $"{fields[i].Label}: {Ui.NotNum(V(i))}"; return; } r = fields.Select((_, i) => V(i)).ToArray(); w.Close(); }); ok.IsDefault = true;
        var no = Ui.Btn("Cancel", w.Close); no.IsCancel = true; col.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, no } });
        // Enter on a closed list accepts the form instead of opening the list
        w.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (e.Key == Key.Enter && ctl.Any(c => c is ComboBox { IsDropDownOpen: false, IsKeyboardFocusWithin: true })) { e.Handled = true; ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } }, RoutingStrategies.Tunnel);
        w.Opened += (_, _) => { if (ctl[0] is TextBox t) { t.Focus(); t.SelectAll(); } else ctl[0].Focus(); }; await w.ShowDialog(owner); return r;
    }
}
