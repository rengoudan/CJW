using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JwSteel.App.Pages;
using JwSteel.Core;
using JwSteel.Core.Storage;
using JwSteel.Data;

namespace JwSteel.App;

/// <summary>
/// 動作確認用（JwSteel.exe --smoke 図面.jww 出力フォルダ）。一時的なデータで全画面を開き、画面の画像と出力ファイルを残して終了する。
/// 普段のデータ（%LocalAppData%\JwSteel）には触れない。
/// </summary>
public static class SmokeTest
{
    public static bool TryPrepare(string[] args, out string jww, out string outDir)
    {
        jww = outDir = "";
        int i = Array.IndexOf(args, "--smoke");
        if (i < 0 || args.Length < i + 3) return false;
        jww = args[i + 1];
        outDir = Path.GetFullPath(args[i + 2]);
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        Directory.CreateDirectory(outDir);
        AppPaths.DataDirectory = Path.Combine(outDir, "data");
        return true;
    }

    private static async Task ShotAsync(Window w, string outDir, string name, int delay = 700)
    {
        await Task.Delay(delay);
        w.UpdateLayout();
        var root = (FrameworkElement)w.Content;
        var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(Path.Combine(outDir, name + ".png"));
        enc.Save(fs);
    }

    public static async Task RunAsync(MainWindow w, string jww, string outDir)
    {
        var log = new List<string>();
        try
        {
            var store = Services.Store;
            Services.Config.Ui.ExportRoot = Path.Combine(outDir, "out");
            var customer = new Customer { CompanyName = "テスト工務店", Contact = "山田" };
            await store.SaveCustomerAsync(customer);
            var project = new Project { ProjectName = "テスト邸", SiteAddress = "東京都", FloorQuantity = 2, CustomerId = customer.Id };
            await store.SaveProjectAsync(project);

            // 取り込みの画面（解析の過程の表示）で取り込む
            var import = new ImportWindow(project, new[] { jww }, null) { Owner = w };
            import.Show();
            var item = ((IEnumerable<ImportItem>)import.Files.ItemsSource).First();
            item.FloorName = "2F";
            import.StartButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await ShotAsync(import, outDir, "00-import-running", 1200);
            for (int i = 0; i < 6000 && item.State is "待機" or "解析中…"; i++) await Task.Delay(100);
            log.Add($"import state: {item.State}");
            await ShotAsync(import, outDir, "00-import-replay", 900);
            await ShotAsync(import, outDir, "00-import-done", 9000);
            if (import.ProcessHost.Content is Controls.ParseProcessView view)
                foreach (var line in view.LogLines) log.Add("  | " + line);
            import.Close();
            await Task.Delay(300);

            var projects = new ProjectsPage();
            w.Push(projects, "工事");
            await ShotAsync(w, outDir, "01-projects");

            var floor = (await store.GetFloorsAsync(project.Id)).First();
            var floorPage = new FloorPage(project, floor.Id, false);
            w.Push(floorPage, "階");
            await ShotAsync(w, outDir, "02-floor");

            var model = (await ExportService.LoadModelAsync(project, floor.Id))!;
            var beam = model.Beams.Where(b => b.IsAxisAligned && b.Columns.Count >= 4).OrderByDescending(b => b.Length).First();
            var beamPage = new BeamPage(project, model, model.Beams, beam);
            w.Push(beamPage, "梁");
            await ShotAsync(w, outDir, "03-beam");
            int before = beam.Columns.Count;
            var (min, max) = beam.ManualRange();
            beam.AddManualHole(Math.Round((min + max) / 2 + 31), true, true, false, true);
            var col = beam.Columns.OrderBy(c => c.FromStart).First(c => c.Origin != HoleOrigin.Manual);
            beamPage.Move(col, col.FromStart + 12);
            var col2 = beam.Columns.OrderBy(c => c.FromStart).Last(c => c.Origin != HoleOrigin.Manual);
            beamPage.SetFaces(col2, false, col2.Right, true);
            await ShotAsync(w, outDir, "04-beam-edited");
            await store.SaveBeamAsync(FloorMapper.ToRecord(beam));
            var again = (await ExportService.LoadModelAsync(project, floor.Id))!.Beams.First(b => b.Id == beam.Id);
            log.Add($"beam {beam.Code}: columns {before} -> {beam.Columns.Count}, reloaded {again.Columns.Count}, adjustments {again.Adjustments.Count}, manual {again.Holes.Count(h => h.Origin == HoleOrigin.Manual)}" +
                    $", csv same={again.ToProcessCsv(1, "2F") == beam.ToProcessCsv(1, "2F")}");

            w.Push(new BeamListPage(project), "梁統計");
            await ShotAsync(w, outDir, "05-beamlist");
            w.Push(new View3DPage(project), "3D");
            await ShotAsync(w, outDir, "06-3d");
            w.Push(new CustomersPage(), "顧客");
            await ShotAsync(w, outDir, "07-customers");
            w.Push(new MaterialsPage(), "基礎データ");
            await ShotAsync(w, outDir, "08-materials");
            w.Push(new BudgetPage(), "予算");
            await ShotAsync(w, outDir, "09-budget");
            w.Push(new SettingsPage(), "設定");
            await ShotAsync(w, outDir, "10-settings");
            w.Push(new LogPage(), "ログ");
            await ShotAsync(w, outDir, "11-log");

            var root = await ExportService.AllAsync(project);
            log.Add("export root: " + root);
            if (root != null)
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    log.Add($"  {Path.GetRelativePath(root, f)}  {new FileInfo(f).Length}");
            log.Add("OK");
        }
        catch (Exception ex)
        {
            log.Add("FAILED: " + ex);
        }
        File.WriteAllLines(Path.Combine(outDir, "smoke.log"), log);
        Application.Current.Shutdown();
    }
}
