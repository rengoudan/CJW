using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JwSteel.App.Controls;
using JwSteel.Core;
using JwSteel.Core.Geometry;
using JwSteel.Core.Model;
using JwSteel.Core.Output;
using JwSteel.Data;

namespace JwSteel.App.Pages;

public sealed class BeamRow : Observable
{
    public Beam Beam { get; }
    public BeamRow(Beam beam) => Beam = beam;

    public string Code
    {
        get => Beam.Code;
        set
        {
            value = (value ?? "").Trim();
            if (value.Length == 0 || value == Beam.Code) return;
            Beam.Code = value;
            Raise();
            Ui.Run(() => Services.Store.SetBeamCodeAsync(Beam.Id, value));
        }
    }

    public string Zone
    {
        get => Beam.Zone;
        set
        {
            value = (value ?? "").Trim();
            if (value == Beam.Zone) return;
            Beam.Zone = value;
            Raise();
            Ui.Run(() => Services.Store.SetBeamsZoneAsync(new[] { Beam.Id }, value));
        }
    }

    public bool ExportCsv
    {
        get => Beam.ExportCsv;
        set
        {
            if (value == Beam.ExportCsv) return;
            Beam.ExportCsv = value;
            Raise();
            Ui.Run(() => Services.Store.SetBeamExportCsvAsync(Beam.Id, value));
        }
    }

    public double Length => Math.Round(Beam.Length, 1);
    public string Direction => Labels.Of(Beam.Direction);
    public string Ends => $"{Beam.StartKind}-{Beam.EndKind}";
    public int Columns => Beam.Columns.Count;

    public bool NeedsCheck => !Beam.IsAxisAligned || Beam.Columns.Count == 0 || Beam.HasDroppedGExtra || Beam.MissingEndHole;

    public string State
    {
        get
        {
            var parts = new List<string>();
            if (!Beam.IsAxisAligned) parts.Add("斜めの梁");
            else if (Beam.Columns.Count == 0) parts.Add("穴なし");
            if (Beam.MissingEndHole) parts.Add("終点の穴なし");
            if (Beam.HasDroppedGExtra) parts.Add("G 端の追加列を削除");
            if (Beam.HasManualHole) parts.Add("手動の穴あり");
            if (Beam.HasAdjustment) parts.Add("調整あり");
            return string.Join("・", parts);
        }
    }

    public void RaiseAll() { Raise(nameof(Zone)); Raise(nameof(Code)); Raise(nameof(State)); Raise(nameof(Columns)); }
}

public partial class FloorPage : UserControl, IRefreshable
{
    private readonly Project _project;
    private readonly string _floorId;
    private FloorModel? _model;
    private List<BeamRow> _rows = new();
    private bool _syncing;

    public FloorPage(Project project, string floorId, bool onlyCheck)
    {
        InitializeComponent();
        _project = project;
        _floorId = floorId;
        OnlyCheck.IsChecked = onlyCheck;
        SheetBox.ItemsSource = new[]
        {
            new Choice<FloorSheet>(FloorSheet.Overview, "全体（画面表示）"), new Choice<FloorSheet>(FloorSheet.TopHoles, "上フランジ孔伏図"),
            new Choice<FloorSheet>(FloorSheet.BottomHoles, "下フランジ孔伏図"), new Choice<FloorSheet>(FloorSheet.Braces, "ブレース施工図"),
        };
        SheetBox.SelectedIndex = 0;
        Canvas.WorldMouseDown += Canvas_MouseDown;
        Canvas.Overlay = DrawSelection;
        Loaded += (_, _) => { if (_model == null) Ui.Run(RefreshAsync); };
    }

    private FloorSheet Sheet => (SheetBox.SelectedItem as Choice<FloorSheet>)?.Value ?? FloorSheet.Overview;

    public async Task RefreshAsync()
    {
        var selected = Beams.SelectedItems.Cast<BeamRow>().Select(r => r.Beam.Id).ToHashSet();
        bool first = _model == null;
        _model = await ExportService.LoadModelAsync(_project, _floorId);
        if (_model == null) { Ui.Warn("階が見つかりません。"); Services.Shell.Pop(); return; }
        _rows = _model.Beams.Select(b => new BeamRow(b)).ToList();
        ApplyFilter(selected);
        var d = FloorDrawing.Build(_model, Sheet);
        if (first) Canvas.Source = d; else Canvas.Replace(d);
        var m = _model;
        Summary.Text = $"縮尺 1/{m.Scale:0.#}　梁 {m.Beams.Count}　単柱 {m.SinglePillarCount}　K柱 {m.KPillarCount}　B {m.LinkParts.Count(p => p.Kind == LinkPartKind.B)}　BG {m.LinkParts.Count(p => p.Kind == LinkPartKind.BG)}" +
                       $"　連結 {m.Braces.Count}（{m.Options.BraceKind}）　穴あけ方式 {(m.Options.MinimalStrategy ? "最小" : "標準")}　要確認 {_rows.Count(r => r.NeedsCheck)}";
    }

    private void ApplyFilter(HashSet<string>? select = null)
    {
        select ??= Beams.SelectedItems.Cast<BeamRow>().Select(r => r.Beam.Id).ToHashSet();
        IEnumerable<BeamRow> rows = _rows;
        if (OnlyCheck.IsChecked == true) rows = rows.Where(r => r.NeedsCheck);
        if (OnlyEdited.IsChecked == true) rows = rows.Where(r => r.Beam.HasAdjustment || r.Beam.HasManualHole);
        var list = rows.ToList();
        _syncing = true;
        Beams.ItemsSource = list;
        Beams.SelectedItems.Clear();
        foreach (var r in list.Where(r => select.Contains(r.Beam.Id))) Beams.SelectedItems.Add(r);
        _syncing = false;
        Canvas.InvalidateVisual();
    }

    private void OnlyCheck_Click(object sender, RoutedEventArgs e) => ApplyFilter();

    private void Sheet_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_model != null) Canvas.Replace(FloorDrawing.Build(_model, Sheet));
    }

    private void Fit_Click(object sender, RoutedEventArgs e) => Canvas.Fit();

    // ------------------------------------------------------------------ 図と表の選択

    private static bool Contains(Beam b, Point p)
    {
        var pts = new[] { b.TopLeft, b.TopRight, b.BottomRight, b.BottomLeft };
        bool inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            if ((pts[i].Y > p.Y) != (pts[j].Y > p.Y) &&
                p.X < (pts[j].X - pts[i].X) * (p.Y - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X)
                inside = !inside;
        }
        return inside;
    }

    private void Canvas_MouseDown(object? sender, WorldMouseEventArgs e)
    {
        if (_model == null || e.Button != MouseButton.Left) return;
        var hit = _rows.Where(r => Contains(r.Beam, e.World)).OrderBy(r => r.Beam.Width * r.Beam.Height).FirstOrDefault();
        if (hit == null) return;
        if (Beams.ItemsSource is List<BeamRow> shown && !shown.Contains(hit))
        {
            OnlyCheck.IsChecked = false;
            OnlyEdited.IsChecked = false;
            ApplyFilter();
        }
        bool add = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (!add) Beams.SelectedItems.Clear();
        if (add && Beams.SelectedItems.Contains(hit)) Beams.SelectedItems.Remove(hit); else Beams.SelectedItems.Add(hit);
        Beams.ScrollIntoView(hit);
        if (e.ClickCount == 2) OpenBeam(hit);
    }

    private static readonly Pen SelectionPen = MakePen();
    private static Pen MakePen() { var p = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x00)), 2.5); p.Freeze(); return p; }
    private static readonly Brush SelectionFill = MakeFill();
    private static Brush MakeFill() { var b = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0x7A, 0x00)); b.Freeze(); return b; }

    private void DrawSelection(DrawingContext dc, Func<double, double, Point> toScreen, double zoom)
    {
        foreach (var row in Beams.SelectedItems.Cast<BeamRow>())
        {
            var b = row.Beam;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(toScreen(b.TopLeft.X, b.TopLeft.Y), true, true);
                ctx.LineTo(toScreen(b.TopRight.X, b.TopRight.Y), true, false);
                ctx.LineTo(toScreen(b.BottomRight.X, b.BottomRight.Y), true, false);
                ctx.LineTo(toScreen(b.BottomLeft.X, b.BottomLeft.Y), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(SelectionFill, SelectionPen, g);
        }
    }

    private void Beams_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing) Canvas.InvalidateVisual();
    }

    private void Beams_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => Canvas.Replace(FloorDrawing.Build(_model!, Sheet))), System.Windows.Threading.DispatcherPriority.Background);

    // ------------------------------------------------------------------ 梁

    private void Beams_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && FindParent<DataGridCell>(d) is { IsEditing: true }) return;
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) == null) return;
        if (Beams.SelectedItem is BeamRow row && Beams.CurrentColumn?.DisplayIndex is not (0 or 5 or 6)) OpenBeam(row);
    }

    private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    private void OpenBeam_Click(object sender, RoutedEventArgs e)
    {
        if (Beams.SelectedItem is BeamRow row) OpenBeam(row);
        else Ui.Warn("梁を選択してください。");
    }

    private void OpenBeam(BeamRow row)
    {
        if (_model == null) return;
        var order = (Beams.ItemsSource as List<BeamRow> ?? _rows).Select(r => r.Beam).ToList();
        Services.Shell.Push(new BeamPage(_project, _model, order, row.Beam), BeamPage.TitleOf(_project, _model, row.Beam));
    }

    private void Zone_Click(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var rows = Beams.SelectedItems.Cast<BeamRow>().ToList();
        if (rows.Count == 0) { Ui.Warn("梁を選択してください（Ctrl / Shift で複数選択できます）。"); return; }
        var zone = Ui.Prompt("工区を設定", $"選択した {rows.Count} 本の梁の工区（空欄で解除）", rows[0].Beam.Zone);
        if (zone == null) return;
        await Services.Store.SetBeamsZoneAsync(rows.Select(r => r.Beam.Id), zone);
        foreach (var r in rows) { r.Beam.Zone = zone; r.RaiseAll(); }
        Ui.Status($"{rows.Count} 本の梁の工区を「{zone}」にしました。");
    });

    private void DeleteBeam_Click(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var rows = Beams.SelectedItems.Cast<BeamRow>().ToList();
        if (rows.Count == 0) { Ui.Warn("梁を選択してください。"); return; }
        if (!Ui.Confirm($"選択した {rows.Count} 本の梁（{string.Join(", ", rows.Take(5).Select(r => r.Code))}{(rows.Count > 5 ? " …" : "")}）を削除します。よろしいですか？", "梁の削除")) return;
        foreach (var r in rows) await Services.Store.DeleteBeamAsync(r.Beam.Id);
        await Services.Store.LogAsync("梁", $"{_project.ProjectName} / {_model?.FloorName}: 梁を {rows.Count} 本削除", _floorId);
        await RefreshAsync();
    });

    // ------------------------------------------------------------------ 出力

    private void BeamJww_Click(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_model == null) return;
        var dir = await ExportService.BeamSheetsAsync(_project, _model);
        if (dir != null) Ui.Open(dir);
    });

    private void SheetJww_Click(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_model == null) return;
        if (Sheet == FloorSheet.Braces && _model.Braces.Count == 0) { Ui.Warn("この階には連結（ブレース）がありません。"); return; }
        var path = await ExportService.FloorSheetAsync(_project, _model, Sheet);
        if (path != null) Ui.Reveal(path);
    });

    private void Csv_Click(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_model == null) return;
        var path = await ExportService.CsvAsync(_project, _model, _floorId);
        if (path != null) Ui.Reveal(path);
    });

    private void BraceExcel_Click(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var path = await ExportService.BraceExcelAsync(_project, _floorId);
        if (path != null) Ui.Reveal(path);
    });
}
