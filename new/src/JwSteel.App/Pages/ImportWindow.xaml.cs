using System.ComponentModel;
using System.Windows;
using JwSteel.Core;
using JwSteel.Data;

namespace JwSteel.App.Pages;

public partial class ImportWindow : Window
{
    private readonly Project _project;
    private readonly List<ImportItem> _items;
    private CancellationTokenSource? _cts;
    private bool _running;

    public ImportWindow(Project project, string[] files, CustomerSettings? settings)
    {
        InitializeComponent();
        _project = project;
        Header.Text = $"{project.ProjectName} へ取り込む図面（{files.Length} 枚）";
        _items = files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => new ImportItem { Path = f, FloorName = Path.GetFileNameWithoutExtension(f) }).ToList();
        Files.ItemsSource = _items;

        StrategyBox.ItemsSource = new[] { new Choice<bool>(false, "標準（規則どおりに穴をあける）"), new Choice<bool>(true, "最小（必要な面だけ）") };
        StrategyBox.SelectedIndex = 0;
        BraceBox.ItemsSource = new[] { new Choice<BraceKind>(BraceKind.BR8, "BR8（関西）"), new Choice<BraceKind>(BraceKind.VPL, "VPL（関東）") };
        BraceBox.SelectedIndex = settings?.BraceKind == BraceKind.VPL ? 1 : 0;
        SpanBox.ItemsSource = new[]
        {
            new Choice<KPillarSpan?>(null, "自動で判定"), new Choice<KPillarSpan?>(KPillarSpan.A910, "910"), new Choice<KPillarSpan?>(KPillarSpan.A900, "900"),
        };
        SpanBox.SelectedIndex = 0;
        ModeText.Text = settings?.AutoParse == false ? "顧客の設計設定（線色）どおりに解析します" : "自動解析：線色を図面から確かめて解析します";
        Closing += OnClosing;
    }

    private void Log(string text)
    {
        LogBox.AppendText(text + Environment.NewLine);
        LogBox.ScrollToEnd();
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_running) { _cts?.Cancel(); return; }
        Files.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
        var pending = _items.Where(i => i.State != "完了").ToList();
        if (pending.Count == 0) { Close(); return; }
        if (pending.Any(i => string.IsNullOrWhiteSpace(i.FloorName))) { Ui.Warn("階の名前を入力してください。"); return; }
        if (_items.GroupBy(i => i.FloorName.Trim()).Any(g => g.Count() > 1)) { Ui.Warn("階の名前が重複しています。"); return; }
        var existing = (await Services.Store.GetFloorsAsync(_project.Id)).Select(f => f.FloorName).ToHashSet();
        var dup = pending.FirstOrDefault(i => existing.Contains(i.FloorName.Trim()));
        if (dup != null && !Ui.Confirm($"階「{dup.FloorName}」は既に取り込まれています。同じ名前でもう 1 つ追加しますか？")) return;
        foreach (var i in pending) i.FloorName = i.FloorName.Trim();

        var choices = new ImportChoices(((Choice<bool>)StrategyBox.SelectedItem).Value, ((Choice<BraceKind>)BraceBox.SelectedItem).Value,
            ((Choice<KPillarSpan?>)SpanBox.SelectedItem).Value);
        _running = true;
        _cts = new CancellationTokenSource();
        StartButton.Content = "中止";
        CloseButton.IsEnabled = false;
        Files.IsReadOnly = true;
        var progress = new Progress<string>(Log);
        try
        {
            int done = await ImportService.RunAsync(_project, pending, choices, progress, _cts.Token);
            Log($"―― {done}/{pending.Count} 枚を取り込みました ――");
            Ui.Status($"{_project.ProjectName}: {done} 枚の図面を取り込みました。");
        }
        catch (OperationCanceledException) { Log("―― 中止しました ――"); }
        catch (Exception ex) { Log("× " + ex.GetBaseException().Message); AppLog.Error("取り込みに失敗", ex); }
        finally
        {
            _running = false;
            _cts.Dispose();
            _cts = null;
            CloseButton.IsEnabled = true;
            Files.IsReadOnly = false;
            StartButton.Content = _items.All(i => i.State == "完了") ? "完了" : "残りを取り込む";
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_running) return;
        e.Cancel = true;
        Ui.Warn("解析中です。中止してから閉じてください。");
    }
}
