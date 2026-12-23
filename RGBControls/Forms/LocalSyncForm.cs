using JwData;
using RGBControls.Classes;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Forms
{
    /// <summary>2026年12月24日 初回ログイン時の「ローカルデータの同期」。同期できたら OK で閉じる。寸法は 96 DPI 基準（AntdUI.Window が拡大する）。</summary>
    internal sealed class LocalSyncForm : AntdUI.Window
    {
        private readonly Func<IProgress<(int Done, int Total)>, LocalDataSync.Result?> _run;
        private readonly WLabel _status = new() { AutoEllipsis = true };
        private readonly AntdUI.Progress _progress = new() { Visible = false, Radius = 4 };
        private readonly AntdUI.Button _start = new() { Text = "同期開始", Type = AntdUI.TTypeMini.Primary, Radius = 6 };
        private readonly AntdUI.Button _exit = new() { Text = "終了", BorderWidth = 1, Radius = 6 };
        private bool _busy, _done;

        public LocalSyncForm(LocalDataSync.Counts counts, AuditUser user, Func<IProgress<(int, int)>, LocalDataSync.Result?> run)
        {
            _run = run;
            UiFont.Install();
            SuspendLayout();
            Text = "ローカルデータの同期";
            AutoScaleMode = AutoScaleMode.None;
            Resizable = false;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = new Font(WorkbenchTheme.FontName, 10F);
            ClientSize = new Size(560, 400);

            Add(Label("ローカルデータの同期", 15F, WorkbenchTheme.Ink, FontStyle.Bold), 32, 24, 496, 36);
            Add(Label($"この PC に保存されているデータを、{DatabaseStartup.Description} へ同期します。\n作成者は「{user.Name}」として登録されます。", 9.5F, WorkbenchTheme.Muted), 32, 62, 496, 44);
            var rows = new[] { ("工事", counts.Projects), ("図面", counts.Floors), ("顧客", counts.Customers), ("材料", counts.Materials), ("予算", counts.Budgets) };
            for (int i = 0; i < rows.Length; i++)
            {
                var value = Label(rows[i].Item2.ToString("#,0"), 16F, WorkbenchTheme.Ink, FontStyle.Bold);
                var name = Label(rows[i].Item1, 9F, WorkbenchTheme.Muted);
                value.TextAlign = name.TextAlign = ContentAlignment.MiddleCenter;
                value.BackColor = name.BackColor = WorkbenchTheme.PageBack;
                Add(value, 32 + i * 100, 120, 96, 40);
                Add(name, 32 + i * 100, 160, 96, 26);
            }
            Add(Label("・会社名が同じ顧客、名前と仕様が同じ材料は、サーバーのものを使います。\n・この PC のデータは変更・削除しません。同期はこの PC で 1 回だけです。", 9F, WorkbenchTheme.Muted), 32, 198, 496, 44);
            Add(_progress, 32, 246, 496, 22);
            _status.Font = new Font(WorkbenchTheme.FontName, 9F);
            _status.ForeColor = WorkbenchTheme.Muted;
            Add(_status, 32, 268, 496, 58);
            Add(_exit, 288, 338, 110, 44);
            Add(_start, 402, 338, 130, 44);
            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DraggableMouseDown(); };
            _exit.Click += (_, _) => Close();
            _start.Click += async (_, _) => await StartAsync();
            ResumeLayout(false);
        }

        private static WLabel Label(string text, float size, Color color, FontStyle style = FontStyle.Regular) => new()
        {
            Text = text, ForeColor = color, Font = new Font(WorkbenchTheme.FontName, size, style), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        };

        private void Add(Control c, int x, int y, int w, int h)
        {
            c.SetBounds(x, y, w, h);
            Controls.Add(c);
        }

        private async Task StartAsync()
        {
            if (_done)
            {
                DialogResult = DialogResult.OK;
                return;
            }
            if (_busy) return;
            _busy = true;
            _exit.Enabled = false;
            _start.Loading = true;
            _progress.Value = 0;
            _progress.Visible = true;
            _status.ForeColor = WorkbenchTheme.Muted;
            _status.Text = "同期しています…";
            try
            {
                var progress = new Progress<(int Done, int Total)>(p =>
                {
                    if (!_busy || p.Total == 0) return;
                    _progress.Value = Math.Min(1F, (float)p.Done / p.Total);
                    _status.Text = $"同期しています… {p.Done:#,0} / {p.Total:#,0}";
                });
                var result = await Task.Run(() => _run(progress));
                _busy = false;
                _done = true;
                _progress.Value = 1F;
                _status.Text = result == null
                    ? "この PC のデータは同期済みです。"
                    : "同期しました。" + result.Summary
                      + (result.SkippedProjects.Count > 0 ? "\n省略した工事：" + string.Join("、", result.SkippedProjects) : "");
                _start.Text = "開始する";
                _exit.Visible = false;
            }
            catch (Exception ex)
            {
                _busy = false;
                JwLogging.AppLog.Error(ex, "Local data sync failed");
                _progress.Visible = false;
                _status.ForeColor = WorkbenchTheme.Red;
                _status.Text = "同期できませんでした（サーバーには何も登録されていません）：" + ex.Message;
                _start.Text = "再試行";
                _exit.Enabled = true;
            }
            _start.Loading = false;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy) e.Cancel = true; // 同期中は閉じない
            else if (_done) DialogResult = DialogResult.OK;
            base.OnFormClosing(e);
        }
    }
}
