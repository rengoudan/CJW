using JwCore;
using JwServices;
using RGBControls.Classes;

namespace RGBControls.Forms
{
    /// <summary>2026年12月24日 操作履歴（SQL Server のときだけ。誰が・いつ・何を変えたか）。参照のみ。</summary>
    internal sealed class OperationLogForm : Form
    {
        private const int MaxRows = 1000;
        private readonly long _projectId;
        private readonly AntdUI.Table _table = new() { Dock = DockStyle.Fill, Bordered = true };
        private readonly TextBox _detail = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White };
        private readonly Label _summary = new() { Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft };

        public OperationLogForm(JwProjectMainData project)
        {
            _projectId = project.Id;
            float k = DeviceDpi / 96f;
            Text = $"操作履歴　{project.ProjectName}";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size((int)(1000 * k), (int)(640 * k));
            MinimumSize = new Size((int)(700 * k), (int)(420 * k));
            ShowInTaskbar = false;
            MinimizeBox = false;
            BackColor = Color.White;
            Font = new Font(WorkbenchTheme.FontName, 10F);

            _table.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("Time", "日時") { Width = "150", Render = (v, r, i) => v is DateTime t ? t.ToString("yyyy/MM/dd HH:mm") : "" },
                new AntdUI.Column("UserName", "操作者") { Width = "130" },
                new AntdUI.Column("Action", "操作") { Width = "90" },
                new AntdUI.Column("FloorName", "階") { Width = "80" },
                new AntdUI.Column("Target", "対象") { Width = "200", Ellipsis = true },
                new AntdUI.Column("Detail", "内容") { Ellipsis = true, Render = (v, r, i) => Brief(v as string) },
            };
            _table.SelectIndexChanged += (_, _) =>
                _detail.Text = _table.SelectedIndex > 0 && _table[_table.SelectedIndex - 1]?.record is JwOperationLog l
                    ? $"{l.Target}（{l.UserName}・{l.MachineName}）\r\n{l.Detail.Replace("\n", "\r\n")}" : "";
            _summary.Height = (int)(34 * k);
            _summary.Padding = new Padding((int)(10 * k), 0, 0, 0);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = (int)(150 * k), Padding = new Padding((int)(12 * k)) };
            bottom.Controls.Add(_detail);
            Controls.Add(_table);
            Controls.Add(bottom);
            Controls.Add(_summary);
        }

        /// <summary>一覧では 1 行目だけ（全文は下の欄）。</summary>
        private static string Brief(string? detail)
        {
            if (string.IsNullOrEmpty(detail)) return "";
            int end = detail.IndexOf((char)10);
            string line = end < 0 ? detail : detail[..end] + " …";
            return line.Length <= 40 ? line : line[..39] + "…";
        }

        /// <summary>最初の読み込みの終わり（失敗しても完了になる）。待ち表示（DrillWaitCard）を消す合図。</summary>
        internal Task DataLoaded => _dataLoaded.Task;
        private readonly TaskCompletionSource _dataLoaded = new();

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FormLayoutHelper.FitToWorkingArea(this);
            try
            {
                var logs = await OperationLogService.GetLogsAsync(_projectId, MaxRows);
                if (IsDisposed) return;
                _table.DataSource = logs;
                _summary.Text = logs.Count < MaxRows ? $"{logs.Count} 件（新しい順）" : $"新しい順に {MaxRows} 件を表示";
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Error(ex, "Operation log load failed");
                if (!IsDisposed) _summary.Text = "読み込めませんでした：" + ex.Message;
            }
            finally { _dataLoaded.TrySetResult(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
            Close();
            return true;
        }
    }
}
