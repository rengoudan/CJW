using System.Drawing;
using JwCore;
using JwShapeCommon;
using JwShapeCommon.ColorInference;
using RGBControls.Classes;
using RGBJWMain.Controls;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年11月29日 試行解析（ParseTrials）の予覧。
    /// 項目ごとに、試した設定とその解析結果の件数を並べ、採用した設定に ★ を付ける。
    /// 行を選ぶと、その設定で解析した結果の図を右に表示する（試行時に作った画面データをそのまま使い、解析し直さない）。
    /// 採用していない行で「この設定で解析し直す」を押すと、その項目だけを差し替えて呼び出し側が解析し直す（Selected）。
    /// </summary>
    internal sealed class ParseTrialsForm : Form
    {
        /// <summary>「この設定で解析し直す」で選んだ候補（閉じただけなら null）。</summary>
        public TrialResult? Selected { get; private set; }

        private readonly ParseTrials _trials;
        private readonly ListView _list;
        private readonly JwCanvasControl _canvas;
        private readonly Label _detail;
        private readonly Button _useButton;
        private readonly Font _bold;

        internal ParseTrialsForm(ParseTrials trials, string fileName)
        {
            _trials = trials;
            float k = DeviceDpi / 96f;
            Text = $"試行解析の結果　{fileName}";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Font = new Font("Microsoft Sans Serif", 10.5f); // UiFont が日本語 UI フォントへ置き換える
            Size = new Size((int)(1280 * k), (int)(800 * k));
            MinimumSize = new Size((int)(900 * k), (int)(560 * k));
            _bold = new Font(Font, FontStyle.Bold);

            var header = new Label
            {
                Dock = DockStyle.Top,
                Height = (int)(56 * k),
                Padding = new Padding(14, 10, 14, 0),
                Text = "項目ごとに、考えられる設定（顧客設定・推定・他の候補・別の描き方）で実際に解析した結果です。" +
                       "★ が採用した設定（結果が最も良いもの）です。\n行を選ぶと、その設定で解析した図を右に表示します。" +
                       (trials.SkippedReason != null ? $"　※ {trials.SkippedReason}" : ""),
            };

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                ShowItemToolTips = true,
                ShowGroups = true,
            };
            foreach (var (title, w) in new[] { ("", 30), ("設定", 130), ("解析結果", 230), ("候補の出どころ", 170) })
                _list.Columns.Add(title, (int)(w * k));

            _canvas = new JwCanvasControl { Dock = DockStyle.Fill };

            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
            split.Panel1.Padding = new Padding(10, 4, 4, 4);
            split.Panel1.Controls.Add(_list);
            split.Panel2.Controls.Add(_canvas);
            Load += (s, e) => split.SplitterDistance = (int)(580 * k);

            _detail = new Label { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 8, 0), ForeColor = Color.DimGray, AutoEllipsis = true };
            _useButton = new Button { Text = "この設定で解析し直す", AutoSize = true, Padding = new Padding(10, 2, 10, 2), Enabled = false };
            var close = new Button { Text = "閉じる", AutoSize = true, Padding = new Padding(10, 2, 10, 2), DialogResult = DialogResult.Cancel };
            _useButton.Click += (s, e) =>
            {
                if (_list.SelectedItems.Count == 0) return;
                Selected = (TrialResult)_list.SelectedItems[0].Tag!;
                DialogResult = DialogResult.OK;
            };
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = (int)(48 * k) };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 8, 8, 0) };
            buttons.Controls.AddRange(new Control[] { _useButton, close });
            bottom.Controls.Add(_detail);
            bottom.Controls.Add(buttons);
            CancelButton = close;

            Controls.Add(split);
            Controls.Add(bottom);
            Controls.Add(header);

            Fill();
            _list.SelectedIndexChanged += (s, e) => ShowSelected();
            _list.ClientSizeChanged += (s, e) =>
            {
                int used = _list.Columns[0].Width + _list.Columns[1].Width + _list.Columns[2].Width;
                _list.Columns[3].Width = Math.Max(80, _list.ClientSize.Width - used);
            };
        }

        private bool IsAdopted(TrialResult r) => r.IsAdoptedIn(_trials.Chosen);

        private void Fill()
        {
            ListViewItem? first = null;
            foreach (var role in ParseTrials.TrialRoles)
            {
                var results = _trials.ResultsOf(role).ToList();
                if (results.Count == 0) continue;
                var group = new ListViewGroup(role, role switch
                {
                    ColorRoles.Beam => "梁（開始設定 → 顧客設定 → 推定の順に、梁が見つかった最初の候補を採用）",
                    ColorRoles.Pillar => "柱（柱心がすべて梁の上にある柱の数で比較）",
                    ColorRoles.Cutting => "継手記号（切断の件数で比較）",
                    ColorRoles.DownPillar => "下階柱記号（件数で比較）",
                    ColorRoles.Lianjie => "ブレース（連結の件数で比較。色ごとに梁端部／通り芯交点の両方式を試す）",
                    _ => role,
                });
                _list.Groups.Add(group);
                foreach (var r in results)
                {
                    bool adopted = IsAdopted(r);
                    var item = new ListViewItem(new[] { adopted ? "★" : "", r.Label, r.Summary, r.Source }, group)
                    {
                        Tag = r,
                        ToolTipText = r.Evidence == "" ? r.Source : $"推定の根拠：{r.Evidence}",
                    };
                    if (adopted) { item.Font = _bold; item.BackColor = Color.FromArgb(0xE8, 0xF5, 0xE9); }
                    else if (!r.Valid) item.ForeColor = Color.Firebrick;
                    _list.Items.Add(item);
                    if (adopted && first == null) first = item;
                }
            }
            if (first != null) first.Selected = true;
        }

        private void ShowSelected()
        {
            if (_list.SelectedItems.Count == 0) { _useButton.Enabled = false; return; }
            var r = (TrialResult)_list.SelectedItems[0].Tag!;
            _useButton.Enabled = r.Valid && !IsAdopted(r);
            var m = r.Metrics;
            _detail.Text = $"{r.Role} {r.Label}：" +
                           (m == null ? r.Summary
                            : $"梁 {m.Beams}・柱 {m.Pillars}（K柱 {m.KPillars}）・切断 {m.Cuttings}・下階柱 {m.DownPillars}・連結 {m.Lianjie}　（解析 {r.ElapsedMs}ms）");
            if (r.Canvas != null)
            {
                _canvas.IsNewCanvas = true;
                _canvas.ViewKey = "trial";
                _canvas.CanvasDraw = new JwCanvasDraw(r.Canvas);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FormLayoutHelper.FitToWorkingArea(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _bold.Dispose();
            base.Dispose(disposing);
        }
    }
}
