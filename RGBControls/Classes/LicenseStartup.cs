using JwLicense;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月8日 起動時の利用確認（MainForm・データベースの準備より前に呼ぶ）。
    /// この PC の機器コードをサーバー（JwLicenseServer）に送り、利用できるか・どの機能が使えるかを受け取る。
    /// ・初めての PC はサーバーが自動で登録する（キーの入力は無い）。
    /// ・サーバーで停止された／承認待ち／接続できず前回の確認結果も期限切れ → 説明を出して終了（再試行できる）。
    /// ・起動後も定期的に再確認し、停止されたらその場で知らせて終了する。
    /// </summary>
    public static class LicenseStartup
    {
        private const string Title = "ライセンスの確認";
        private static SynchronizationContext? _ui;
        private static bool _exiting;

        /// <summary>
        /// 2026年12月8日 授权检查的总开关。false = 暂时屏蔽：启动时不联网确认、不弹「ライセンスの確認」，
        /// 所有功能（解析・CSV・一括出力・3D・色推定）都放行。
        /// ★ 发给客户之前必须改回 true。
        /// </summary>
        public static readonly bool Enabled = false;

        /// <returns>false = 利用できない（プログラムを終了する）。</returns>
        public static bool Initialize()
        {
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            string version = typeof(LicenseStartup).Assembly.GetName().Version?.ToString() ?? "";
            LicenseManager.Configure(LicenseDefaults.CreateOptions(version));
            // 2026年12月13日 异常上报：本地待发队列 → 服务器（与授权检查开关无关，一直开启）
            ErrorUploader.Start(LicenseDefaults.ResolveServerUrl(), () => LicenseManager.MachineCode);
            // 2026年12月19日 在线记录（心跳）・业务数据的抓取和推送。断网不影响启动和使用
            SupportAgent.Start(version);

            if (!Enabled)
            {
                JwLogging.AppLog.Warn("License check is DISABLED (LicenseStartup.Enabled = false)");
                RegisterInBackground();
                return true;
            }

            while (true)
            {
                var result = CheckWithWait();
                JwLogging.AppLog.Info("License check: {State} online={Online} level={Level} ({Detail})",
                    result.State, result.Online, result.Payload?.Level, result.Detail);

                if (result.State == LicenseState.Allowed)
                {
                    LicenseManager.Blocked += OnBlocked;
                    LicenseManager.StartBackgroundRefresh();
                    return true;
                }
                if (!ShowBlocked(result, canRetry: true))
                    return false;
            }
        }

        /// <summary>
        /// 2026年12月13日 授权检查关闭时：只在后台向服务器 checkin 一次，让设备出现在管理页面「设备」里（版本・最后在线・更新渠道），
        /// 结果不影响使用（不弹窗、不拦截、断网也无所谓）。打开授权检查（Enabled = true）后不走这里。
        /// </summary>
        private static void RegisterInBackground()
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await LicenseManager.CheckAsync().ConfigureAwait(false);
                    JwLogging.AppLog.Info("Device registration (license check disabled): {State} online={Online} ({Detail})",
                        result.State, result.Online, result.Detail);
                }
                catch (Exception ex)
                {
                    JwLogging.AppLog.Debug("Device registration failed: {Error}", ex.Message);
                }
            });
        }

        /// <summary>利用者に見せる説明。</summary>
        public static string Describe(LicenseResult result) => result.State switch
        {
            LicenseState.Revoked => "この PC でのご利用は停止されています。\nご不明な点は販売元へお問い合わせください。",
            LicenseState.Pending => "この PC は登録済みで、販売元の承認待ちです。\n承認後にもう一度起動してください。",
            LicenseState.Unreachable => "ライセンスサーバーに接続できませんでした。\nインターネットに接続してから、もう一度お試しください。\n（一定期間ごとにオンラインでの確認が必要です）",
            _ => "",
        };

        private static LicenseResult CheckWithWait()
        {
            using var wait = new Form
            {
                Text = Title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                ControlBox = false,
                StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new Size(380, 90),
                Font = new Font("Meiryo UI", 10F),
            };
            wait.Controls.Add(new Label { Text = "ライセンスを確認しています…", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });

            LicenseResult? result = null;
            wait.Shown += async (_, _) =>
            {
                try
                {
                    // 機器コードの取得（WMI）も含めて別スレッドで行う
                    result = await Task.Run(() => LicenseManager.CheckAsync());
                }
                catch (Exception ex)
                {
                    JwLogging.AppLog.Warn(ex, "License check failed");
                    result = new LicenseResult { State = LicenseState.Unreachable, Detail = ex.Message };
                }
                wait.Close();
            };
            wait.ShowDialog();
            return result ?? new LicenseResult { State = LicenseState.Unreachable, Detail = "cancelled" };
        }

        /// <summary>利用できないときの画面。機器コードを表示し、コピーできる。</summary>
        /// <returns>true = 再試行。</returns>
        private static bool ShowBlocked(LicenseResult result, bool canRetry)
        {
            string code = LicenseManager.MachineCode;
            using var form = new Form
            {
                Text = Title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = true,
                StartPosition = FormStartPosition.CenterScreen,
                Font = new Font("Meiryo UI", 10F),
                AutoScaleDimensions = new SizeF(96F, 96F),
                AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = new Size(500, 250),
            };
            var message = new Label { Text = Describe(result), Location = new Point(20, 18), Size = new Size(460, 96) };
            var codeLabel = new Label { Text = "機器コード（お問い合わせの際にお伝えください）", Location = new Point(20, 122), AutoSize = true, ForeColor = Color.DimGray };
            var codeBox = new TextBox { Text = code, ReadOnly = true, Location = new Point(20, 148), Size = new Size(340, 27), Font = new Font("Consolas", 12F) };
            var copy = new Button { Text = "コピー", Location = new Point(370, 146), Size = new Size(110, 32) };
            copy.Click += (_, _) =>
            {
                try { Clipboard.SetText(code); copy.Text = "コピーしました"; }
                catch (System.Runtime.InteropServices.ExternalException) { /* クリップボードが他で使用中 */ }
            };
            var retry = new Button { Text = "再試行", Location = new Point(250, 200), Size = new Size(110, 34), DialogResult = DialogResult.Retry, Visible = canRetry };
            var exit = new Button { Text = "終了", Location = new Point(370, 200), Size = new Size(110, 34), DialogResult = DialogResult.Cancel };
            form.Controls.AddRange(new Control[] { message, codeLabel, codeBox, copy, retry, exit });
            form.AcceptButton = canRetry ? retry : exit;
            form.CancelButton = exit;
            return form.ShowDialog() == DialogResult.Retry;
        }

        /// <summary>起動後の再確認で利用できなくなった（別スレッドから呼ばれる）。</summary>
        private static void OnBlocked(LicenseResult result)
        {
            JwLogging.AppLog.Warn("License blocked while running: {State} ({Detail})", result.State, result.Detail);
            _ui?.Post(_ =>
            {
                if (_exiting) return;
                _exiting = true;
                ShowBlocked(result, canRetry: false);
                Application.Exit();
                // 終了を取り消す画面があっても、利用できない状態では続行させない
                if (Application.OpenForms.Count > 0) Environment.Exit(0);
            }, null);
        }
    }

    /// <summary>
    /// 2026年12月8日 機能ごとの利用可否（サーバーの級別で決まる）。各機能の入口で Require を呼ぶ。
    /// </summary>
    public static class LicenseGate
    {
        /// <summary>使えるか（案内は出さない）。</summary>
        public static bool Has(string feature) => !LicenseStartup.Enabled || LicenseManager.Has(feature);

        /// <summary>使えなければ案内を出して false。</summary>
        public static bool Require(string feature)
        {
            if (!LicenseStartup.Enabled) return true; // 授权检查屏蔽中
            if (LicenseManager.Has(feature)) return true;
            string level = LicenseManager.Current?.Payload?.Level ?? "";
            UiMsg.ShowWarning($"「{Features.DisplayName(feature)}」は、現在のライセンス"
                + (level.Length > 0 ? $"（{level}）" : "") + "ではご利用いただけません。\n販売元へお問い合わせください。");
            return false;
        }
    }
}
