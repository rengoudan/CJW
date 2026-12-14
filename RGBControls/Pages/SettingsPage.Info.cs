using JwLicense;
using JwSharedConfig;
using JwSharedConfig.Config;
using RGBControls.Classes;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月15日 「設定」画面の表示のみの分類：データベース（接続先）、ライセンス・バージョン。
    /// データベースの接続先の変更は、リモート接続を一時的に止めているため画面には出さない（表示のみ）。
    /// ライセンス情報は顶部栏のボタン（旧 MainForm.License.cs）から移動。アップデートは顶部栏のボタンも残す。
    /// </summary>
    public partial class SettingsPage
    {
        #region データベース

        private Control BuildDatabase()
        {
            var s = AppConfigManager.Current.Database;
            bool remote = DatabaseStartup.IsRemote;
            var card = FixedCard(S(720), S(100));
            card.Controls.Add(WorkbenchTheme.SectionTitle("接続先", _k));
            int y = S(44);
            if (remote)
            {
                y = InfoRow(card, y, "保存先", "リモート（SQL Server）");
                y = InfoRow(card, y, "サーバー", s.Server);
                y = InfoRow(card, y, "データベース名", s.Database);
                y = InfoRow(card, y, "ユーザー名", s.UserName);
            }
            else
            {
                y = InfoRow(card, y, "保存先", "ローカル（本機の SQLite）");
                y = InfoRow(card, y, "ファイル", AppDataPaths.SqliteFile);
                y = InfoRow(card, y, "バックアップ", AppDataPaths.BackupDirectory);
                var open = WorkbenchTheme.ActionButton("フォルダを開く", AntdUI.TTypeMini.Default,
                    () => ProjectWorkFolder.OpenFolder(AppDataPaths.DataDirectory), _k, ghost: true);
                open.Location = new Point(S(8), y + S(6));
                card.Controls.Add(open);
                y = open.Bottom + S(6);
            }
            var note = new WLabel
            {
                Text = "接続先の変更は現在この画面では行えません。",
                AutoSize = true, Location = new Point(S(14), y + S(4)), Font = new Font(FontName, 9.5f), ForeColor = Muted,
            };
            card.Controls.Add(note);
            card.Height = note.Bottom + S(16);
            return Stack(card);
        }

        #endregion

        #region ライセンス・バージョン

        private Control BuildAbout()
        {
            var license = FixedCard(S(720), S(210));
            license.Controls.Add(WorkbenchTheme.SectionTitle("ライセンス", _k));
            var licenseBody = new Panel { Location = new Point(0, S(40)), Size = new Size(S(716), S(120)), BackColor = Color.White };
            license.Controls.Add(licenseBody);
            void FillLicense()
            {
                licenseBody.SuspendLayout();
                foreach (Control c in licenseBody.Controls.Cast<Control>().ToList()) c.Dispose();
                int y = S(4);
                y = InfoRow(licenseBody, y, "機器コード", LicenseManager.MachineCode);
                var current = LicenseManager.Current;
                var p = current?.Payload;
                if (p != null && current!.State == LicenseState.Allowed)
                {
                    y = InfoRow(licenseBody, y, "ライセンス", p.Level);
                    y = InfoRow(licenseBody, y, "利用できる機能", p.Features.Length == 0 ? "（なし）" : string.Join("、", p.Features.Select(Features.DisplayName)));
                    InfoRow(licenseBody, y, "確認", current.Online
                        ? "オンライン"
                        : $"オフライン（{p.ExpiresAtTime.ToLocalTime():yyyy/MM/dd HH:mm} までにオンラインでの確認が必要です）");
                }
                else
                {
                    InfoRow(licenseBody, y, "状態", current?.State switch
                    {
                        null => "確認中",
                        LicenseState.Revoked => "利用停止",
                        LicenseState.Pending => "承認待ち",
                        LicenseState.Unreachable => "ライセンスサーバーに接続できません",
                        var other => other.ToString(),
                    });
                }
                licenseBody.ResumeLayout();
            }
            FillLicense();
            void OnLicenseChanged()
            {
                if (licenseBody.IsDisposed) return;
                if (licenseBody.InvokeRequired) licenseBody.BeginInvoke((Action)FillLicense);
                else FillLicense();
            }
            LicenseManager.Changed += OnLicenseChanged;
            license.Disposed += (s, e) => LicenseManager.Changed -= OnLicenseChanged;
            // 表示のたびに最新の状態にする（Changed は権限が変わったときだけ通知される）
            VisibleChanged += (s, e) => { if (Visible && !licenseBody.IsDisposed) FillLicense(); };

            var copy = WorkbenchTheme.ActionButton("機器コードをコピー", AntdUI.TTypeMini.Default, () =>
            {
                try
                {
                    Clipboard.SetText(LicenseManager.MachineCode);
                    ShowSuccessTip("機器コードをコピーしました。");
                }
                catch (System.Runtime.InteropServices.ExternalException) { ShowWarningTip("クリップボードが使用中です。もう一度お試しください。"); }
            }, _k, ghost: true);
            copy.Location = new Point(S(8), license.Height - copy.Height - S(14));
            license.Controls.Add(copy);

            var version = FixedCard(S(720), S(170));
            version.Controls.Add(WorkbenchTheme.SectionTitle("バージョン", _k));
            string currentVersion = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "";
            int vy = InfoRow(version, S(44), "現在のバージョン", currentVersion);
            var available = new WLabel { AutoSize = true, Location = new Point(S(14), vy + S(2)), Font = new Font(FontName, 10f), ForeColor = WorkbenchTheme.Orange };
            void UpdateAvailable() => available.Text = AppUpdateHook.AvailableVersion is { } v ? $"新しいバージョン {v} があります。" : "";
            UpdateAvailable();
            void OnAvailable()
            {
                if (available.IsDisposed) return;
                if (available.InvokeRequired) available.BeginInvoke((Action)UpdateAvailable);
                else UpdateAvailable();
            }
            AppUpdateHook.AvailableVersionChanged += OnAvailable;
            version.Disposed += (s, e) => AppUpdateHook.AvailableVersionChanged -= OnAvailable;
            version.Controls.Add(available);

            var check = WorkbenchTheme.ActionButton("バージョン情報・アップデート…", AntdUI.TTypeMini.Primary,
                () => AppUpdateHook.ShowDialog?.Invoke(FindForm()!), _k);
            check.Enabled = AppUpdateHook.ShowDialog != null; // 更新処理が無い起動方法（テスト等）
            check.Location = new Point(S(8), version.Height - check.Height - S(14));
            version.Controls.Add(check);

            return Stack(license, version);
        }

        #endregion

        /// <summary>項目名と値の 1 行（値は選択・コピーできるよう読み取り専用の TextBox）。次の行の y を返す。</summary>
        private int InfoRow(Control parent, int y, string caption, string? value)
        {
            parent.Controls.Add(new WLabel
            {
                Text = caption, AutoSize = false, Location = new Point(S(14), y), Size = new Size(S(140), S(26)),
                Font = new Font(FontName, 10f), ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft,
            });
            parent.Controls.Add(new TextBox
            {
                Text = string.IsNullOrEmpty(value) ? "－" : value, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White,
                Location = new Point(S(160), y + S(4)), Width = S(540), Font = new Font(FontName, 10.5f), ForeColor = Ink, TabStop = false,
            });
            return y + S(28);
        }

        /// <summary>カードを縦に並べる（はみ出たらスクロール）。</summary>
        private Control Stack(params Control[] cards)
        {
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = PageBack };
            foreach (var c in cards) flow.Controls.Add(c);
            return flow;
        }
    }
}
