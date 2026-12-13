using System.Net.Http;
using System.Text.Json;
using Velopack;

namespace RGBJWMain
{
    /// <summary>
    /// 2026年12月13日 起動時の自動更新（Velopack）。更新は JwLicenseServer から配信する：
    /// &lt;サーバー&gt;/updates/m/&lt;機器コード&gt;/ … 機器ごとの更新チャンネル（stable／beta）の版だけが見える。
    /// 旧 AutoUpdater.NET（zupdate.xml ＋ zip 展開）は廃止。
    /// </summary>
    internal static class AppUpdater
    {
        /// <summary>サーバーが応答しないときに起動を待たせる上限。</summary>
        private const int CheckTimeoutMs = 6000;

        private static string UpdateUrl =>
            JwLicense.LicenseDefaults.ResolveServerUrl().TrimEnd('/') + "/updates/m/" + JwLicense.MachineId.Get() + "/";

        /// <summary>旧バージョンのデータ（プログラムフォルダの jwdata.db・appconfig.json）を利用者フォルダへ引き継ぐ。</summary>
        public static void MigrateLegacyData()
        {
            try
            {
                var copied = JwSharedConfig.AppDataPaths.MigrateLegacyData();
                if (copied.Count > 0)
                    JwLogging.AppLog.Info("Legacy data copied to {Dir}: {Files}", JwSharedConfig.AppDataPaths.DataDirectory, string.Join(", ", copied));
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Legacy data migration failed");
            }
        }

        /// <summary>
        /// 新しい版があれば確認して更新する。
        /// </summary>
        /// <returns>true = 更新を適用して再起動するので、このプロセスは何もせず終了する。</returns>
        public static bool CheckAndApply()
        {
            UpdateManager mgr;
            UpdateInfo? update;
            Policy? policy;
            try
            {
                mgr = new UpdateManager(UpdateUrl);
                if (!mgr.IsInstalled) return false; // 開発中（インストーラーで入れていない）は更新しない

                var task = Task.Run(async () =>
                {
                    var u = await mgr.CheckForUpdatesAsync().ConfigureAwait(false);
                    var p = u == null ? null : await FetchPolicyAsync().ConfigureAwait(false);
                    return (u, p);
                });
                if (!task.Wait(CheckTimeoutMs))
                {
                    JwLogging.AppLog.Warn("Update check timed out: {Url}", UpdateUrl);
                    return false;
                }
                (update, policy) = task.Result;
            }
            catch (Exception ex)
            {
                // 更新が確認できなくても起動は続ける（オフライン等）
                JwLogging.AppLog.Warn(ex, "Update check failed");
                return false;
            }
            if (update == null) return false;

            string current = mgr.CurrentVersion?.ToString() ?? "";
            string target = update.TargetFullRelease.Version.ToString();
            string notes = (update.TargetFullRelease.NotesMarkdown ?? "").Trim();
            if (notes.Length > 1500) notes = notes[..1500] + " …";
            bool mandatory = policy != null && IsLower(current, policy.MinimumVersion);

            string text = $"新しいバージョン {target} があります（現在 {current}）。" + (notes.Length > 0 ? "\n\n" + notes : "");
            if (mandatory)
            {
                MessageBox.Show(text + "\n\nこの更新は必須です。更新してから起動します。", "アップデート",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (MessageBox.Show(text + "\n\n今すぐ更新しますか？\n（あとでヘッダーの「バージョン情報・アップデート」ボタンからも更新できます）", "アップデート",
                         MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return false;
            }

            return DownloadAndApply(mgr, update, null, "今のバージョンのまま起動します。");
        }

        /// <summary>ダウンロードして、更新を適用して再起動する。</summary>
        /// <returns>true = 再起動する（呼び出し側は何もしない）。false = 失敗（説明は表示済み）。</returns>
        private static bool DownloadAndApply(UpdateManager mgr, UpdateInfo update, IWin32Window? owner, string afterFailure)
        {
            string current = mgr.CurrentVersion?.ToString() ?? "";
            string target = update.TargetFullRelease.Version.ToString();
            Exception? error = null;
            using (var form = new UpdateProgressForm(target))
            {
                form.Shown += async (_, _) =>
                {
                    try
                    {
                        await mgr.DownloadUpdatesAsync(update, form.SetProgress);
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                    form.Close();
                };
                if (owner != null) form.ShowDialog(owner); else form.ShowDialog();
            }
            if (error != null)
            {
                JwLogging.AppLog.Warn(error, "Update download failed");
                MessageBox.Show(owner, "更新のダウンロードに失敗しました。" + afterFailure + "\n\n" + error.Message,
                    "アップデート", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            JwLogging.AppLog.Info("Applying update {From} -> {To}", current, target);
            mgr.ApplyUpdatesAndRestart(update);
            return true;
        }

        // ───────── 2026年12月13日 ヘッダーの「バージョン情報・アップデート」（RGBControls/MainForm.Update.cs から呼ぶ） ─────────

        /// <summary>RGBControls.Classes.AppUpdateHook に登録する（MainForm を作る前に呼ぶ）。</summary>
        public static void InstallHooks()
        {
            RGBControls.Classes.AppUpdateHook.ShowDialog = owner =>
            {
                using var form = new VersionForm();
                form.ShowDialog(owner);
            };
            RGBControls.Classes.AppUpdateHook.CheckAvailableAsync = async () =>
            {
                var r = await CheckAsync().ConfigureAwait(false);
                return r.Update?.TargetFullRelease.Version.ToString();
            };
        }

        private sealed class CheckResult
        {
            public UpdateManager? Manager { get; init; }
            public bool Installed { get; init; }
            public string Current { get; init; } = "";
            public UpdateInfo? Update { get; init; }
            public Policy? Policy { get; init; }
            /// <summary>サーバーに確認できなかった理由（確認できたら null）。</summary>
            public string? Error { get; init; }
        }

        /// <summary>現在のバージョンと、サーバーにある（この PC の更新チャンネルの）最新バージョンを調べる。例外は出さない。</summary>
        private static async Task<CheckResult> CheckAsync()
        {
            UpdateManager? mgr = null;
            bool installed = false;
            string current = AssemblyVersion();
            UpdateInfo? update = null;
            bool updateFailed = false;
            // サーバーの最新版（update-policy.json）は Velopack と関係なく取る（開発版でも表示できるように）
            var policy = await FetchPolicyAsync().ConfigureAwait(false);
            try
            {
                mgr = new UpdateManager(UpdateUrl);
                installed = mgr.IsInstalled;
                if (installed)
                {
                    current = mgr.CurrentVersion?.ToString() ?? current;
                    update = await mgr.CheckForUpdatesAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Update check failed");
                updateFailed = true;
            }
            return new CheckResult
            {
                Manager = mgr, Installed = installed, Current = current, Update = update, Policy = policy,
                Error = policy == null || (installed && updateFailed) ? "サーバーに接続できませんでした。" : null,
            };
        }

        private static string AssemblyVersion()
        {
            var v = typeof(AppUpdater).Assembly.GetName().Version;
            return v == null ? "" : v.ToString(3);
        }

        private sealed record Policy(string LatestVersion, string MinimumVersion, string? Notes);

        /// <summary>update-policy.json：minimumVersion より古ければ必須の更新。取れなければ null（＝任意の更新として扱う）。</summary>
        private static async Task<Policy?> FetchPolicyAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                string json = await http.GetStringAsync(UpdateUrl + "update-policy.json").ConfigureAwait(false);
                return JsonSerializer.Deserialize<Policy>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Update policy fetch failed");
                return null;
            }
        }

        private static bool IsLower(string current, string? minimum) =>
            Version.TryParse(current, out var c) && Version.TryParse(minimum, out var m) && c < m;

        /// <summary>2026年12月13日 バージョン情報：現在の版・サーバーの最新版・更新内容を表示し、任意の更新もここから行う。</summary>
        private sealed class VersionForm : Form
        {
            private readonly Label _current = new() { AutoSize = true, Margin = new Padding(12, 4, 0, 4) };
            private readonly Label _latest = new() { AutoSize = true, Margin = new Padding(12, 4, 0, 4) };
            private readonly Label _status = new() { AutoSize = false, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 6) };
            private readonly TextBox _notes = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window, Dock = DockStyle.Fill };
            private readonly Button _recheck = new() { Text = "再確認", AutoSize = true, MinimumSize = new Size(100, 34) };
            private readonly Button _update = new() { Text = "今すぐ更新", AutoSize = true, MinimumSize = new Size(120, 34), Enabled = false };
            private readonly Button _close = new() { Text = "閉じる", AutoSize = true, MinimumSize = new Size(100, 34), DialogResult = DialogResult.Cancel };
            private CheckResult? _result;

            public VersionForm()
            {
                Text = "バージョン情報";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.CenterParent;
                Font = new Font("Meiryo UI", 10F);
                AutoScaleDimensions = new SizeF(96F, 96F);
                AutoScaleMode = AutoScaleMode.Dpi;
                ClientSize = new Size(560, 420);

                // 表示スケールが変わっても重ならないよう、位置は TableLayoutPanel に任せる
                var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 14), ColumnCount = 2 };
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 4, 0, 4) };
                var title = new Label { Text = "JW設計図の自動認識-予算を自動生成", AutoSize = true, Font = new Font("Meiryo UI", 12F, FontStyle.Bold), Margin = new Padding(0, 0, 0, 10) };
                var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
                buttons.Controls.AddRange(new Control[] { _close, _update, _recheck });

                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // タイトル
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 現在
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 最新
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));   // 状態（2 行）
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 「更新内容」
                grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // 更新内容
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // ボタン
                grid.Controls.Add(title, 0, 0); grid.SetColumnSpan(title, 2);
                grid.Controls.Add(Caption("現在のバージョン"), 0, 1); grid.Controls.Add(_current, 1, 1);
                grid.Controls.Add(Caption("サーバーの最新バージョン"), 0, 2); grid.Controls.Add(_latest, 1, 2);
                grid.Controls.Add(_status, 0, 3); grid.SetColumnSpan(_status, 2);
                var notesCaption = Caption("更新内容");
                grid.Controls.Add(notesCaption, 0, 4); grid.SetColumnSpan(notesCaption, 2);
                grid.Controls.Add(_notes, 0, 5); grid.SetColumnSpan(_notes, 2);
                grid.Controls.Add(buttons, 0, 6); grid.SetColumnSpan(buttons, 2);
                Controls.Add(grid);
                CancelButton = _close;
                // 固定の行の高さは表示スケールで拡大されないので、実際の文字の高さから決める（状態は 2 行）
                Load += (_, _) => grid.RowStyles[3].Height = _status.Font.Height * 2 + _status.Margin.Vertical + LogicalToDeviceUnits(4);

                _recheck.Click += async (_, _) => await RefreshAsync();
                _update.Click += (_, _) => ApplyUpdate();
                Shown += async (_, _) => await RefreshAsync();
            }

            private async Task RefreshAsync()
            {
                _recheck.Enabled = _update.Enabled = false;
                _latest.Text = "確認しています…";
                _status.Text = "";
                _status.ForeColor = SystemColors.ControlText;
                _notes.Text = "";
                _current.Text = AssemblyVersion();

                var r = await Task.Run(CheckAsync);
                if (IsDisposed) return;
                _result = r;
                _current.Text = r.Current + (r.Installed ? "" : "（開発版）");

                string latest = r.Update?.TargetFullRelease.Version.ToString() ?? r.Policy?.LatestVersion ?? "";
                string notes = r.Update?.TargetFullRelease.NotesMarkdown ?? r.Policy?.Notes ?? "";
                _latest.Text = r.Error != null ? "確認できませんでした" : latest.Length > 0 ? latest : "（公開されている版はありません）";
                _notes.Text = notes.Trim().Replace("\r\n", "\n").Replace("\n", "\r\n");

                if (r.Error != null)
                {
                    SetStatus(r.Error + "\n接続を確認して「再確認」を押してください。", Color.Firebrick);
                }
                else if (r.Update != null)
                {
                    bool mandatory = r.Policy != null && IsLower(r.Current, r.Policy.MinimumVersion);
                    SetStatus($"新しいバージョン {latest} があります。" + (mandatory ? "（必須の更新です）" : "") +
                        "\n「今すぐ更新」で更新し、アプリを再起動します。", Color.FromArgb(22, 104, 220));
                    _update.Enabled = true;
                }
                else if (!r.Installed)
                {
                    SetStatus("インストーラーで入れたアプリではないため、ここからは更新できません。", Color.DimGray);
                }
                else
                {
                    SetStatus("最新のバージョンです。", Color.ForestGreen);
                }
                _recheck.Enabled = true;
            }

            private void SetStatus(string text, Color color)
            {
                _status.Text = text;
                _status.ForeColor = color;
            }

            private void ApplyUpdate()
            {
                if (_result?.Manager == null || _result.Update == null) return;
                string target = _result.Update.TargetFullRelease.Version.ToString();
                if (MessageBox.Show(this, $"バージョン {target} に更新します。\n更新後にアプリが再起動します。保存していない作業がある場合は、先に保存してください。\n\n更新しますか？",
                        "アップデート", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
                DownloadAndApply(_result.Manager, _result.Update, this, "");
            }
        }

        /// <summary>ダウンロード中の進捗（閉じるボタンなし）。</summary>
        private sealed class UpdateProgressForm : Form
        {
            private readonly ProgressBar _bar = new() { Dock = DockStyle.Top, Height = 22, Maximum = 100 };
            private readonly Label _label = new() { Dock = DockStyle.Top, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
            private readonly string _version;

            public UpdateProgressForm(string version)
            {
                _version = version;
                Text = "アップデート";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterScreen;
                ControlBox = false;
                ShowInTaskbar = true;
                ClientSize = new Size(420, 80);
                Padding = new Padding(14, 10, 14, 10);
                Controls.Add(_bar);
                Controls.Add(_label);
                SetProgress(0);
            }

            /// <summary>どのスレッドから呼んでもよい。</summary>
            public void SetProgress(int percent)
            {
                if (InvokeRequired)
                {
                    BeginInvoke(() => SetProgress(percent));
                    return;
                }
                _bar.Value = Math.Clamp(percent, 0, 100);
                _label.Text = $"バージョン {_version} をダウンロードしています… {_bar.Value}%";
            }
        }
    }
}
