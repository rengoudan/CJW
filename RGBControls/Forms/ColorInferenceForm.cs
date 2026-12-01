using System.Drawing;
using JwCore;
using JwShapeCommon.ColorInference;
using RGBControls.Classes;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年11月29日 「色を自動推定」の確認画面。
    /// 図面の形（梁＝細長い矩形、柱＝梁上の小さな正方形、継手記号＝梁に接する三角形、下階柱記号＝梁上の×、
    /// ブレース＝両端が梁上の斜線、梁符号の文字＝柱の近くの短い文字）から推定した線色を、現在の設定と並べて表示する。
    /// 左：項目ごとの推定結果（確信度が低い・見つからない項目は黄色）。チェックした項目だけ反映する。
    /// 右：図面の縮図。選んだ項目の推定色を赤で表示するので、目で確かめられる。
    /// 「設定に反映」は呼び出し元（解析設定画面）の選択を変えるだけで、保存は解析設定画面の「保存」で行う。
    /// </summary>
    public sealed class ColorInferenceForm : Form
    {
        /// <summary>解析設定画面の 1 項目。Method は描き方のコンボがある項目（柱・継手記号）のみ。</summary>
        public sealed record Item(string Setting, string Role, int CurrentColor, PillarDrawingMethod? CurrentMethod);

        /// <summary>反映する変更。Method が null なら描き方は変えない。</summary>
        public sealed record Change(string Setting, int Color, PillarDrawingMethod? Method);

        /// <summary>これ未満の確信度は「要確認」として黄色表示し、最初はチェックしない。</summary>
        public const double ConfidentThreshold = 0.6;

        private readonly List<(Item Item, JwwColorInference.Role? Role)> _rows;
        private readonly ListView _list;
        private readonly ColorPreviewForm.PreviewPanel _preview;
        private readonly Label _detail;
        private readonly Button _applyButton;

        public List<Change> Changes { get; } = new();

        public ColorInferenceForm(JwwColorInference result, JwwColorStats stats, string fileName, IEnumerable<Item> items)
        {
            _rows = items.Select(i => (i, result[i.Role])).ToList();

            Text = $"色の自動推定　{fileName}";
            StartPosition = FormStartPosition.CenterParent;
            float k = DeviceDpi / 96f;
            Size = new Size((int)(1180 * k), (int)(720 * k));
            MinimumSize = new Size((int)(900 * k), (int)(560 * k));
            ShowInTaskbar = false;
            MinimizeBox = false;
            Font = new Font("Microsoft Sans Serif", 10.5f);

            var header = new Label
            {
                Dock = DockStyle.Top,
                Height = (int)(60 * k),
                Padding = new Padding(10, 8, 10, 0),
                Text = "図面の形から各項目の線色を推定しました。推定は参考値です。右の図で赤く表示される図形が正しいか確かめてください。\n" +
                       "黄色の行は確信度が低いか見つからなかった項目です。チェックした項目だけ設定画面に反映されます（保存は設定画面の「保存」）。",
            };

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                CheckBoxes = true,
                HideSelection = false,
                MultiSelect = false,
                GridLines = true,
            };
            foreach (var (title, w) in new[] { ("設定項目", 130), ("現在", 125), ("推定", 105), ("描き方", 75), ("確信度", 70) })
                _list.Columns.Add(title, (int)(w * k));

            foreach (var (item, role) in _rows)
            {
                string current = ColorPreviewForm.ColorName(item.CurrentColor) + (item.CurrentMethod is { } cm ? $"／{MethodName(cm)}" : "");
                string inferred = role == null || role.Color < 0 ? "見つからない" : ColorPreviewForm.ColorName(role.Color);
                string method = role?.Method == null ? "" : MethodName(Enum.Parse<PillarDrawingMethod>(role.Method));
                string conf = role == null || role.Color < 0 ? "－" : $"{role.Confidence:P0}";
                var lvi = new ListViewItem(new[] { item.Setting, current, inferred, method, conf });
                bool found = role != null && role.Color >= 0;
                bool confident = found && role!.Confidence >= ConfidentThreshold;
                bool differs = found && (role!.Color != item.CurrentColor || MethodDiffers(item, role));
                if (!confident) lvi.BackColor = Color.LightYellow;
                if (found && !differs) lvi.ForeColor = Color.Gray; // 現在の設定と同じ
                lvi.Checked = confident && differs;
                _list.Items.Add(lvi);
            }
            _list.ItemCheck += (s, e) =>
            {
                // 見つからなかった項目は反映できない（現在の設定を残す）
                var role = _rows[e.Index].Role;
                if (role == null || role.Color < 0) e.NewValue = CheckState.Unchecked;
            };
            _list.ItemChecked += (s, e) => UpdateApplyButton();
            _list.SelectedIndexChanged += (s, e) => OnSelected();

            _detail = new Label
            {
                Dock = DockStyle.Bottom,
                Height = (int)(96 * k),
                Padding = new Padding(4, 6, 4, 0),
                BorderStyle = BorderStyle.FixedSingle,
                Text = "項目を選ぶと推定の根拠を表示します。",
            };
            var listBox = new GroupBox { Text = "推定結果", Dock = DockStyle.Fill, Padding = new Padding(6) };
            listBox.Controls.Add(_list);
            listBox.Controls.Add(_detail);
            var left = new Panel { Dock = DockStyle.Left, Width = (int)(520 * k), Padding = new Padding(8, 0, 4, 0) };
            left.Controls.Add(listBox);

            _preview = new ColorPreviewForm.PreviewPanel(stats) { Dock = DockStyle.Fill };
            var legend = new Label { Dock = DockStyle.Bottom, Height = (int)(26 * k), Text = "赤：選択中の項目の推定色　灰：その他の線色", Padding = new Padding(4, 4, 0, 0) };
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 0, 8, 0) };
            right.Controls.Add(_preview);
            right.Controls.Add(legend);

            _applyButton = new Button { Text = "設定に反映", AutoSize = true, Padding = new Padding(16, 2, 16, 2) };
            _applyButton.Click += (s, e) => Apply();
            var cancel = new Button { Text = "キャンセル", AutoSize = true, Padding = new Padding(16, 2, 16, 2) };
            cancel.Click += (s, e) => Close();
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = (int)(48 * k) };
            bottom.Controls.AddRange(new Control[] { _applyButton, cancel });
            bottom.Layout += (s, e) =>
            {
                cancel.Location = new Point(bottom.ClientSize.Width - cancel.Width - 12, (int)(8 * k));
                _applyButton.Location = new Point(cancel.Left - _applyButton.Width - 8, cancel.Top);
            };
            CancelButton = cancel;

            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(bottom);
            Controls.Add(header);

            _list.ClientSizeChanged += (s, e) => FillLastColumn();
            UpdateApplyButton();
            if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FormLayoutHelper.FitToWorkingArea(this);
        }

        public static string MethodName(PillarDrawingMethod m) => m == PillarDrawingMethod.Line ? "線" : "ソリッド";

        private static bool MethodDiffers(Item item, JwwColorInference.Role role) =>
            item.CurrentMethod is { } cm && role.Method != null && Enum.Parse<PillarDrawingMethod>(role.Method) != cm;

        private void FillLastColumn()
        {
            int used = 0;
            for (int i = 0; i < _list.Columns.Count - 1; i++) used += _list.Columns[i].Width;
            _list.Columns[^1].Width = Math.Max(60, _list.ClientSize.Width - used);
        }

        private void OnSelected()
        {
            if (_list.SelectedIndices.Count == 0) return;
            var (item, role) = _rows[_list.SelectedIndices[0]];
            if (role == null || role.Color < 0)
            {
                _preview.Highlight = item.CurrentColor;
                _detail.Text = $"{item.Setting}：該当する図形が見つかりませんでした（{role?.Evidence ?? "推定対象外"}）。\n図は現在の設定色 {ColorPreviewForm.ColorName(item.CurrentColor)} を表示しています。";
                return;
            }
            _preview.Highlight = role.Color;
            string tail = role.Confidence < ConfidentThreshold
                ? "\n確信度が低いため、図で確かめてから反映してください。"
                : role.Color == item.CurrentColor && !MethodDiffers(item, role) ? "\n現在の設定と同じです。" : "";
            _detail.Text = $"{item.Setting} → {ColorPreviewForm.ColorName(role.Color)}" +
                           (role.Method == null ? "" : $"（描き方：{MethodName(Enum.Parse<PillarDrawingMethod>(role.Method))}）") +
                           $"\n根拠：{role.Evidence}{tail}";
        }

        private void UpdateApplyButton() => _applyButton.Enabled = _list.CheckedItems.Count > 0;

        private void Apply()
        {
            Changes.Clear();
            foreach (ListViewItem lvi in _list.CheckedItems)
            {
                var (item, role) = _rows[lvi.Index];
                if (role == null || role.Color < 0) continue;
                PillarDrawingMethod? method = item.CurrentMethod.HasValue && role.Method != null ? Enum.Parse<PillarDrawingMethod>(role.Method) : null;
                Changes.Add(new Change(item.Setting, role.Color, method));
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
