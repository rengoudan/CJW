using System.Text.Json;
using JwSharedConfig;
using JwSharedConfig.Config;
using JwSharedConfig.Models;
using RGBControls.Classes;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月15日 「設定」画面の「メンテナンス」：
    ///   ・設定のバックアップ（appconfig.json をそのまま書き出す）
    ///   ・設定の取り込み（解析・出力の設定だけ：CSV 出力・穴・連結・試験機能。データベースの接続先・出力フォルダ・工事の作業フォルダ・画面の記憶はこの PC のまま）
    ///   ・画面の記憶の消去（ダイアログの前回のフォルダ・図の表示モード・3D 表示の並びと位置）
    /// 取り込む前の設定は backup フォルダに残す。
    /// </summary>
    public partial class SettingsPage
    {
        private Control BuildMaintenance()
        {
            var backup = FixedCard(S(720), S(196));
            backup.Controls.Add(WorkbenchTheme.SectionTitle("設定のバックアップ・取り込み", _k));
            backup.Controls.Add(Note(S(44), S(84),
                "「バックアップ」：この PC の設定をファイルに保存します（別の PC へ移すとき・入れ直す前に）。\n" +
                "「取り込み」：バックアップから解析・出力の設定（CSV 出力・穴・連結・試験機能）を読み込みます。\n" +
                "データベースの接続先・出力フォルダ・工事の作業フォルダはこの PC のままです。取り込む前の設定は backup フォルダに残します。"));
            var backupButtons = Buttons(S(136),
                WorkbenchTheme.ActionButton("バックアップ…", AntdUI.TTypeMini.Primary, ExportConfig, _k),
                WorkbenchTheme.ActionButton("取り込み…", AntdUI.TTypeMini.Default, ImportConfig, _k, ghost: true));
            backup.Controls.Add(backupButtons);

            var memory = FixedCard(S(720), S(170));
            memory.Controls.Add(WorkbenchTheme.SectionTitle("画面の記憶", _k));
            memory.Controls.Add(Note(S(44), S(60),
                "保存ダイアログの前回のフォルダ、図の表示モード・レイヤー、建物全体 3D の階の並び・位置・階高を消去して既定に戻します。\n" +
                "解析の結果・出力の内容・工事の作業フォルダには影響しません。"));
            memory.Controls.Add(Buttons(S(110),
                WorkbenchTheme.ActionButton("画面の記憶を消去…", AntdUI.TTypeMini.Default, ClearUiMemory, _k, ghost: true)));

            var folder = FixedCard(S(720), S(150));
            folder.Controls.Add(WorkbenchTheme.SectionTitle("データフォルダ", _k));
            folder.Controls.Add(Note(S(44), S(44),
                "設定・ローカルのデータベース・バックアップを保存しているフォルダです。\n" + AppDataPaths.DataDirectory));
            folder.Controls.Add(Buttons(S(94),
                WorkbenchTheme.ActionButton("フォルダを開く", AntdUI.TTypeMini.Default, () => ProjectWorkFolder.OpenFolder(AppDataPaths.DataDirectory), _k, ghost: true)));

            return Stack(backup, BuildVerify(), memory, folder); // 2026年12月19日 検証データ（SettingsPage.Support.cs）
        }

        private WLabel Note(int y, int height, string text) => new()
        {
            Text = text, AutoSize = false, Location = new Point(S(14), y), Size = new Size(S(690), height),
            Font = new Font(FontName, 9.5f), ForeColor = Muted,
        };

        private FlowLayoutPanel Buttons(int y, params Control[] buttons)
        {
            var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Location = new Point(S(8), y), BackColor = Color.Transparent };
            flow.Controls.AddRange(buttons);
            return flow;
        }

        private void ExportConfig()
        {
            using var d = new SaveFileDialog
            {
                Title = "設定のバックアップ",
                Filter = "設定ファイル (*.json)|*.json",
                FileName = $"RGBJW-設定-{DateTime.Now:yyyyMMdd}.json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };
            if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
            try
            {
                _ = AppConfigManager.Current; // 未読込なら読み込む（Save はキャッシュがあるときだけ書く）
                AppConfigManager.Save();
                File.Copy(AppDataPaths.ConfigFile, d.FileName, overwrite: true);
                ShowSuccessTip("設定をバックアップしました：" + Path.GetFileName(d.FileName));
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "設定のバックアップに失敗 {File}", d.FileName);
                ShowErrorTip("バックアップできませんでした：" + ex.Message);
            }
        }

        private void ImportConfig()
        {
            using var d = new OpenFileDialog
            {
                Title = "設定の取り込み",
                Filter = "設定ファイル (*.json)|*.json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };
            if (d.ShowDialog(FindForm()) != DialogResult.OK) return;

            AppConfig? source;
            try
            {
                source = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(d.FileName));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                ShowErrorTip("設定ファイルを読めませんでした：" + ex.Message);
                return;
            }
            if (source == null)
            {
                ShowErrorTip("設定ファイルの内容が正しくありません。");
                return;
            }

            if (!ShowAskDialog($"「{Path.GetFileName(d.FileName)}」から解析・出力の設定（CSV 出力・穴・連結・試験機能）を取り込みます。\n" +
                               "今の設定は backup フォルダに残します。よろしいですか？"))
                return;

            try
            {
                var cfg = AppConfigManager.Current;
                AppConfigManager.Save(); // 今の内容をファイルにそろえてから控えを取る
                Directory.CreateDirectory(AppDataPaths.BackupDirectory);
                string kept = Path.Combine(AppDataPaths.BackupDirectory, $"appconfig-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.Copy(AppDataPaths.ConfigFile, kept, overwrite: false);

                cfg.Csv = source.Csv ?? new JwSharedConfig.Models.CsvSettings();
                cfg.Parse = source.Parse ?? new ParseSettings();
                cfg.HoleRules = source.HoleRules ?? new HoleRuleSettings();
                cfg.LianjieOffsets = source.LianjieOffsets ?? new LianjieOffsetSettings();
                AppConfigManager.Save();
                SettingsApplier.ApplyAll();
                JwLogging.AppLog.Info("設定を取り込み {File}（控え {Backup}）", d.FileName, kept);
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "設定の取り込みに失敗 {File}", d.FileName);
                ShowErrorTip("取り込めませんでした：" + ex.Message);
                return;
            }
            ResetOtherSections(); // 他の分類は新しい値で作り直す
            SuccessModal("設定を取り込みました。\nCSV 出力の設定は次の出力から、穴・連結・試験機能は再解析したデータから反映されます。");
        }

        private void ClearUiMemory()
        {
            if (!ShowAskDialog("画面の記憶（保存ダイアログの前回のフォルダ、図の表示モード・レイヤー、建物全体 3D の並び・位置・階高）を消去します。よろしいですか？"))
                return;
            try
            {
                var ui = AppConfigManager.Current.Ui;
                ui.ExportFolders.Clear();
                ui.CanvasViews.Clear();
                ui.Building3D = new Building3DSettings();
                AppConfigManager.Save();
                ShowSuccessTip("画面の記憶を消去しました（開いている画面は、開き直すと既定の表示になります）。");
            }
            catch (Exception ex)
            {
                ShowErrorTip("消去できませんでした：" + ex.Message);
            }
        }

        /// <summary>表示中以外の分類を破棄する（次に開くとき、保存済みの値で作り直す）。</summary>
        private void ResetOtherSections()
        {
            foreach (var (section, view) in _sections.ToList())
            {
                if (section == _shown) continue;
                _sections.Remove(section);
                view.Dispose();
            }
            foreach (var key in _reloaders.Keys.Where(c => c.IsDisposed).ToList())
                _reloaders.Remove(key);
        }
    }
}
