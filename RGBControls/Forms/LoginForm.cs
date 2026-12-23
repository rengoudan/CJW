using System.Drawing.Drawing2D;
using JwServices;
using JwSharedConfig.Config;
using RGBControls.Classes;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年12月24日 ログイン画面（SQL Server に接続しているときだけ。LoginStartup から開く）。
    /// アカウントを持たない人もローカルに戻せるように、データベース設定をここから開ける。
    /// 左：製品名（主画面の左メニューと同じ濃紺）、右：会社ロゴと入力欄。寸法は 96 DPI 基準（表示スケールへの拡大は AntdUI.Window が開くときに行う）。
    /// </summary>
    public class LoginForm : AntdUI.Window
    {
        private const string FontName = WorkbenchTheme.FontName; // UiFont が日本語の画面フォントに置き換える
        private static readonly Color BrandTop = Color.FromArgb(52, 66, 90);
        private static readonly Color BrandBottom = Color.FromArgb(27, 35, 50);
        private static readonly Color BrandSub = Color.FromArgb(176, 188, 206);

        private readonly AntdUI.Input _account = new() { MaxLength = 50, PrefixSvg = "UserOutlined", PlaceholderText = "ユーザー名を入力" };
        private readonly AntdUI.Input _password = new() { UseSystemPasswordChar = true, MaxLength = 100, PrefixSvg = "LockOutlined", PlaceholderText = "パスワードを入力" };
        private readonly WLabel _status = new() { ForeColor = Color.FromArgb(207, 19, 34), AutoEllipsis = true };
        private readonly AntdUI.Button _btnLogin = new() { Text = "ログイン", Type = AntdUI.TTypeMini.Primary, Radius = 6 };
        private readonly AntdUI.Button _btnExit = new() { Text = "終了", Ghost = true };
        private readonly AntdUI.Button _btnDatabase = new() { Text = "データベース設定", IconSvg = "DatabaseOutlined", Ghost = true };
        private readonly AntdUI.Button _btnClose = new() { IconSvg = "CloseOutlined", Ghost = true };
        private bool _busy;

        /// <summary>ログインした利用者（DialogResult.OK のとき）。</summary>
        public LoginUser? User { get; private set; }

        public LoginForm()
        {
            UiFont.Install(); // MainForm より前に開くので、ここでも画面フォントをそろえる（二度呼んでも問題ない）
            SuspendLayout();
            Text = "ログイン";
            AutoScaleMode = AutoScaleMode.None;
            Resizable = false;
            KeyPreview = true;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true; // MainForm がまだないため
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = new Font(FontName, 10F);
            ClientSize = new Size(780, 470);

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            BuildForm(body);
            var brand = new BrandPanel(DeviceDpi / 96f) { Dock = DockStyle.Left, Width = 320 };
            Controls.Add(body);
            Controls.Add(brand);
            // 枠の無い窓なので、余白をつかんで動かせるようにする
            foreach (var c in new Control[] { body, brand })
                c.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DraggableMouseDown(); };

            _btnLogin.Click += async (_, _) => await LoginAsync();
            _btnExit.Click += (_, _) => Close();
            _btnClose.Click += (_, _) => Close();
            _btnDatabase.Click += (_, _) => ChangeDatabase();
            Shown += (_, _) => (_account.Text.Length == 0 ? _account : _password).Focus();
            ResumeLayout(false);
        }

        private void BuildForm(Panel body)
        {
            const int x = 56, w = 348;
            void Put(Control c, int left, int top, int width, int height)
            {
                c.SetBounds(left, top, width, height);
                body.Controls.Add(c);
            }
            WLabel Text(string text, float size, Color color, FontStyle style = FontStyle.Regular) => new()
            {
                Text = text, ForeColor = color, Font = new Font(FontName, size, style), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            };

            using (var stream = typeof(LoginForm).Assembly.GetManifestResourceStream("RGBControls.CompanyLogo.png")!)
            using (var source = Image.FromStream(stream))
            {
                var logo = new PictureBox { Image = new Bitmap(source), SizeMode = PictureBoxSizeMode.Zoom };
                logo.Disposed += (_, _) => logo.Image?.Dispose();
                Put(logo, x, 44, 196, 40);
            }
            Put(Text("ログイン", 17F, WorkbenchTheme.Ink, FontStyle.Bold), x - 3, 104, w, 36);
            Put(Text(DatabaseStartup.Description, 9F, WorkbenchTheme.Muted), x - 1, 140, w, 22);

            Put(Text("ユーザー名", 9.5F, WorkbenchTheme.Ink), x - 1, 174, w, 22);
            _account.Text = AppConfigManager.Current.Ui.LastLoginAccount;
            _account.Font = _password.Font = new Font(FontName, 10.5F);
            // 入力欄・ボタンは枠の外側に影の余白を持つので、その分だけ広げて左端をそろえる
            Put(_account, x - 4, 196, w + 8, 46);
            Put(Text("パスワード", 9.5F, WorkbenchTheme.Ink), x - 1, 248, w, 22);
            Put(_password, x - 4, 270, w + 8, 46);

            _status.Font = new Font(FontName, 9F);
            _status.TextAlign = ContentAlignment.MiddleLeft;
            Put(_status, x - 1, 318, w, 38);
            _btnLogin.Font = new Font(FontName, 11F, FontStyle.Bold);
            Put(_btnLogin, x - 4, 358, w + 8, 50);

            _btnDatabase.Font = _btnExit.Font = new Font(FontName, 9F);
            _btnDatabase.AutoSizeMode = AntdUI.TAutoSize.Width; // 文字幅に合わせ、左端を入力欄にそろえる
            _btnExit.TextAlign = ContentAlignment.MiddleRight;
            _btnDatabase.ForeColor = _btnExit.ForeColor = WorkbenchTheme.Muted;
            Put(_btnDatabase, x - 8, 416, 160, 34);
            Put(_btnExit, x + w - 62, 416, 70, 34);
            _btnClose.ForeColor = WorkbenchTheme.Muted;
            Put(_btnClose, 460 - 44, 6, 38, 38);

            // Tab の順番：入力 → ログイン → その他
            int tab = 0;
            foreach (var c in new Control[] { _account, _password, _btnLogin, _btnDatabase, _btnExit }) c.TabIndex = tab++;
            _btnClose.TabStop = false;
        }

        /// <summary>左側：製品名と、鉄骨の骨組みを描いた背景。</summary>
        private sealed class BrandPanel : Panel
        {
            private readonly float _k;
            private readonly string _version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "";

            public BrandPanel(float scale)
            {
                _k = scale;
                DoubleBuffered = true;
                ResizeRedraw = true;
                Font = new Font(FontName, 10.5F);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (Width == 0 || Height == 0) return;
                var g = e.Graphics;
                using (var back = new LinearGradientBrush(ClientRectangle, BrandTop, BrandBottom, 65F))
                    g.FillRectangle(back, ClientRectangle);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                PaintFrame(g);

                float x = 36 * _k;
                using (var accent = new SolidBrush(WorkbenchTheme.Blue))
                    g.FillRectangle(accent, x, 72 * _k, 36 * _k, 4 * _k);
                // Font は UiFont が画面フォントに置き換えているので、同じ書体で大きさだけ変える
                using var title = new Font(Font.FontFamily, 18F, FontStyle.Bold);
                using var small = new Font(Font.FontFamily, 9F);
                void Draw(string text, Font font, Color color, float y) =>
                    TextRenderer.DrawText(g, text, font, new Point((int)x, (int)(y * _k)), color, TextFormatFlags.NoPadding);
                Draw("JW設計図の", title, Color.White, 94);
                Draw("自動認識", title, Color.White, 130);
                Draw("予算を自動生成", Font, BrandSub, 178);
                if (_version.Length > 0) Draw("Version " + _version, small, BrandSub, 428);
            }

            /// <summary>柱・梁・筋かい（下半分に薄く）。</summary>
            private void PaintFrame(Graphics g)
            {
                using var beam = new Pen(Color.FromArgb(34, 255, 255, 255), 5 * _k);
                using var brace = new Pen(Color.FromArgb(20, 255, 255, 255), 1.5F * _k);
                float left = 60 * _k, bay = 110 * _k, top = 236 * _k, floor = 82 * _k;
                for (int i = 0; i < 3; i++)
                    g.DrawLine(beam, left + i * bay, top + (i == 0 ? floor : 0), left + i * bay, Height);
                for (int f = 0; f < 3; f++)
                {
                    float y = top + f * floor;
                    g.DrawLine(beam, f == 0 ? left + bay : 0, y, Width, y);
                }
                g.DrawLine(brace, left + bay, top, left + 2 * bay, top + floor);
                g.DrawLine(brace, left + 2 * bay, top, left + bay, top + floor);
                g.DrawLine(brace, left, top + floor, left + bay, top + 2 * floor);
                g.DrawLine(brace, left + bay, top + floor, left, top + 2 * floor);
            }
        }

        /// <summary>Enter でログイン、Esc で閉じる。AntdUI の入力欄は ProcessCmdKey を親へ渡さないので KeyPreview で受ける。</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == Keys.Enter && !_btnExit.Focused && !_btnDatabase.Focused && !_btnClose.Focused)
            {
                e.Handled = e.SuppressKeyPress = true;
                _ = LoginAsync();
            }
            else if (e.KeyData == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                Close();
            }
            base.OnKeyDown(e);
        }

        private async Task LoginAsync()
        {
            if (_busy) return;
            string account = _account.Text.Trim(), password = _password.Text;
            if (account.Length == 0 || password.Length == 0)
            {
                _status.Text = "ユーザー名とパスワードを入力してください。";
                return;
            }

            SetBusy(true);
            _status.Text = "";
            string error;
            try
            {
                var (status, user) = await Task.Run(() =>
                {
                    using var context = ServiceFactory.GetInstance().CreateContext();
                    return UserLoginService.Login(context, account, password);
                });
                if (status == UserLoginStatus.Success)
                {
                    User = user;
                    RememberAccount(user!.Account);
                    _busy = false;
                    DialogResult = DialogResult.OK; // モーダルなのでこれで閉じる
                    return;
                }
                JwLogging.AppLog.Warn("Login failed: {Account} {Status}", account, status);
                error = status switch
                {
                    UserLoginStatus.Disabled => "このユーザーは利用を停止されています。管理者に連絡してください。",
                    UserLoginStatus.NoUsers => "ユーザーがまだ登録されていません。管理者に連絡してください。",
                    _ => "ユーザー名またはパスワードが正しくありません。",
                };
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Login error");
                error = "データベースに接続できません：" + ex.Message;
            }
            SetBusy(false);
            _status.Text = error;
            _password.Text = "";
            _password.Focus();
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _btnLogin.Loading = busy;
            _account.Enabled = _password.Enabled = _btnExit.Enabled = _btnClose.Enabled = _btnDatabase.Enabled = !busy;
        }

        private static void RememberAccount(string account)
        {
            if (AppConfigManager.Current.Ui.LastLoginAccount == account) return;
            AppConfigManager.Current.Ui.LastLoginAccount = account;
            try { AppConfigManager.Save(); }
            catch (Exception ex) { JwLogging.AppLog.Warn(ex, "Last login account not saved"); }
        }

        /// <summary>接続先は起動時に決まるので、変えたら再起動する。</summary>
        private void ChangeDatabase()
        {
            using (var form = new DatabaseSettingsForm())
                if (form.ShowDialog(this) != DialogResult.OK) return;
            if (AppConfigManager.Current.Database.SameTarget(DatabaseStartup.Active)) return;
            MessageBox.Show(this, "データベースの設定を保存しました。再起動します。", "データベース設定", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Application.Restart();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy) e.Cancel = true; // 照合中は閉じない
            base.OnFormClosing(e);
        }
    }
}
