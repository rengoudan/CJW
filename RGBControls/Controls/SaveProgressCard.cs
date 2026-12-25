using System.Diagnostics;
using JwServices;
using JwShapeCommon;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月26日 解析結果の保存中に画面領域へ重ねる進捗カード（見た目は解析の進捗カードに合わせる）。
    /// </summary>
    public sealed class SaveProgressCard : Panel
    {
        private static readonly Color RunningColor = Color.FromArgb(0x15, 0x65, 0xC0);
        private static readonly Color DoneColor = Color.FromArgb(0x2E, 0x7D, 0x32);

        private static readonly (ImportStep Step, string Name)[] Steps =
        {
            (ImportStep.Prepare, "データの準備"),
            (ImportStep.Beams, "梁の保存"),
            (ImportStep.Holes, "穴の保存"),
            (ImportStep.Others, "柱・継手・連結の保存"),
            (ImportStep.Totals, "工事の集計を更新"),
            (ImportStep.Settings, "解析設定の保存"),
        };

        private readonly Label _title, _elapsed;
        private readonly AntdUI.Progress _bar;
        private readonly ListView _list;
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 40 };
        private readonly SaveDrawingAnimation _drawing = new() { Dock = DockStyle.Fill };
        private readonly DrillAnimation _drill;
        private bool _completed;
        private int _current = -1;

        public SaveProgressCard(string floorName, int dpi)
        {
            int px(float v) => (int)Math.Round(v * dpi / 96f);
            var font = SystemFonts.MessageBoxFont ?? Font;
            Dock = DockStyle.Fill;
            BackColor = Color.White;

            _title = new Label { Dock = DockStyle.Fill, Font = new Font(font.FontFamily, 12f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Text = $"保存中　{floorName}" };
            _elapsed = new Label { Dock = DockStyle.Right, Width = px(130), Font = font, TextAlign = ContentAlignment.MiddleRight };
            var head = new Panel { Dock = DockStyle.Top, Height = px(40), Padding = new Padding(px(12), px(4), px(12), 0) };
            head.Controls.Add(_title);
            _drill = new DrillAnimation { Dock = DockStyle.Left, Width = px(76) };
            head.Controls.Add(_elapsed);
            head.Controls.Add(_drill);

            // Loading：値が進まない間（集計・確定など）も動いて見える
            _bar = new AntdUI.Progress { Dock = DockStyle.Fill, Font = font, Fill = RunningColor, Loading = true };
            var barPad = new Panel { Dock = DockStyle.Top, Height = px(34), Padding = new Padding(px(12), px(4), px(12), px(8)) };
            barPad.Controls.Add(_bar);

            _list = new ListView
            {
                Dock = DockStyle.Fill, Scrollable = false, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Font = font, BorderStyle = BorderStyle.None,
            };
            _list.Columns.Add("状態", px(90));
            _list.Columns.Add("処理", px(190));
            _list.Columns.Add("件数", px(120), HorizontalAlignment.Right);
            foreach (var (_, name) in Steps)
                _list.Items.Add(new ListViewItem(new[] { "・待機", name, "" }) { ForeColor = SystemColors.GrayText });
            var listPad = new Panel { Dock = DockStyle.Top, Height = px(170), Padding = new Padding(px(12), 0, px(12), 0) };
            // 行の高さは文字の大きさで決まる。全部の行が入る高さにし、残りを図に使う
            // （HandleCreated の時点では行がまだ入っていないので、作り終えてから測る）
            _list.HandleCreated += (s, e) => _list.BeginInvoke(() =>
            {
                if (!_list.IsDisposed && _list.Items.Count > 0) listPad.Height = _list.Items[_list.Items.Count - 1].Bounds.Bottom + px(10);
            });
            listPad.Controls.Add(_list);

            Controls.Add(_drawing);
            Controls.Add(listPad);
            Controls.Add(barPad);
            Controls.Add(head);

            _timer.Tick += (s, e) =>
            {
                if (!_completed) ShowElapsed();
                _drawing.Step();
                _drill.Step();
            };
            _timer.Start();
            ShowElapsed();
            Apply(new ImportProgress(ImportStep.Prepare, 0, 0, 0, 0));
        }

        /// <summary>保存する階の図を出す（CreateData の後に呼ぶ）。出せなくても保存は続ける。</summary>
        public void SetDrawing(JwFileHandle handle)
        {
            try { _drawing.SetDrawing(handle); }
            catch (Exception ex) { JwLogging.AppLog.Warn(ex, "保存中の図を表示できませんでした"); }
        }

        /// <summary>進み具合を表示する（画面のスレッドで呼ぶ）。前の段階は完了にする。</summary>
        public void Apply(ImportProgress p)
        {
            if (IsDisposed) return;
            int index = Array.FindIndex(Steps, s => s.Step == p.Step);
            if (index < _current) return; // 遅れて届いた通知
            for (int i = Math.Max(0, _current); i < index; i++) Mark(i, "✓ 完了", DoneColor);
            if (index != _current) Mark(index, "▶ 実行中", RunningColor);
            _current = index;
            _drawing.SetProgress(p);
            if (p.Total > 0) SetText(_list.Items[index].SubItems[2], $"{p.Done} / {p.Total}");

            // 行の書き込みを 5～90%、残りを集計・設定に割り当てる
            _bar.Value = p.Step switch
            {
                ImportStep.Prepare => 0.02f,
                ImportStep.Totals => 0.92f,
                ImportStep.Settings => 0.97f,
                _ => 0.05f + 0.85f * p.AllDone / Math.Max(1, p.AllTotal),
            };
        }

        /// <summary>すべて完了。</summary>
        public void Complete()
        {
            for (int i = Math.Max(0, _current); i < Steps.Length; i++) Mark(i, "✓ 完了", DoneColor);
            _current = Steps.Length;
            _completed = true; // 時計は止め、図は塗り終わるまで動かす
            ShowElapsed();
            _drill.Finish();
            _bar.Loading = false;
            _bar.Value = 1f;
            _title.Text = _title.Text.Replace("保存中", "保存しました");
        }

        private void Mark(int i, string state, Color color)
        {
            SetText(_list.Items[i].SubItems[0], state);
            _list.Items[i].ForeColor = color;
        }

        private static void SetText(ListViewItem.ListViewSubItem item, string text)
        {
            if (item.Text != text) item.Text = text; // 同じ値の書き直しでちらつかせない
        }

        private void ShowElapsed() => _elapsed.Text = $"経過 {_watch.Elapsed:mm\\:ss\\.f}";

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
