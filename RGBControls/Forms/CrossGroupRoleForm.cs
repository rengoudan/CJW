using System.Drawing;
using System.Windows.Forms;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年12月4日「×の色の割当」：梁の中心線上にある × の色（組）を一覧し、組ごとに役割を選び直す。
    /// 下階柱と追加の穴は同じ × の形なので、自動解析は「多い組＝下階柱、少ない組＝追加の穴」と推定するが、
    /// 図面によって違うことがあるため、解析後に利用者が決め直せる。役割は 1 つの組にしか付けられない（もう一方は「使わない」）。
    /// </summary>
    internal sealed class CrossGroupRoleForm : Form
    {
        /// <summary>コンボの選択（この順）。</summary>
        private const int DownIndex = 0, AddedIndex = 1, NoneIndex = 2;

        private readonly List<(int Color, ComboBox Box)> _rows = new();
        private bool _updating;

        /// <summary>選んだ下階柱の色（-1 ＝ 使わない）。</summary>
        public int DownPillar { get; private set; } = -1;

        /// <summary>選んだ追加の穴の色（-1 ＝ 使わない）。</summary>
        public int AddedHole { get; private set; } = -1;

        /// <param name="groups">梁の中心線上の × の色と個数（多い順）。今の設定の色が含まれていなければ個数 0 で渡す。</param>
        /// <param name="downPillar">今の下階柱の色（-1 ＝ なし）</param>
        /// <param name="addedHole">今の追加の穴の色（-1 ＝ なし）</param>
        /// <param name="fileName">図面名（タイトル表示用）</param>
        public CrossGroupRoleForm(IReadOnlyList<(int Color, int Count)> groups, int downPillar, int addedHole, string fileName)
        {
            Text = $"×の色の割当 - {fileName}";
            Font = SystemFonts.MessageBoxFont ?? Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var intro = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                Text = "梁の中心線上にある × の色です。下階柱と追加の穴は同じ形のため、多い組を下階柱、少ない組を追加の穴と推定しています。" +
                       "違う場合は組ごとに選び直してください（1 つの組には 1 つの役割だけ付きます）。",
            };

            var grid = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 1, // 見出し行
                Margin = new Padding(0, 12, 0, 12),
            };
            grid.Controls.Add(new Label { Text = "色", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
            grid.Controls.Add(new Label { Text = "個数", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(16, 0, 16, 0) }, 1, 0);
            grid.Controls.Add(new Label { Text = "役割", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 2, 0);

            foreach (var (color, count) in groups)
            {
                int row = grid.RowCount++;
                var box = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Width = 160,
                };
                box.Items.AddRange(new object[] { "下階柱", "追加の穴", "使わない" });
                box.SelectedIndex = color == downPillar ? DownIndex : color == addedHole ? AddedIndex : NoneIndex;
                box.SelectedIndexChanged += (s, e) => OnRoleChanged(box);
                _rows.Add((color, box));

                string countText = count > 0 ? $"{count} 個" : "0 個（今の設定）";
                grid.Controls.Add(new Label { Text = RGBControls.Forms.ColorPreviewForm.ColorName(color), AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
                grid.Controls.Add(new Label { Text = countText, AutoSize = true, Margin = new Padding(16, 0, 16, 0), Anchor = AnchorStyles.Left }, 1, row);
                grid.Controls.Add(box, 2, row);
            }
            if (_rows.Count == 0)
            {
                int row = grid.RowCount++;
                grid.Controls.Add(new Label { Text = "梁の中心線上の × はありません。", AutoSize = true }, 0, row);
                grid.SetColumnSpan(grid.GetControlFromPosition(0, row), 3);
            }

            var ok = new Button { Text = "決定", DialogResult = DialogResult.None, AutoSize = true, Padding = new Padding(12, 2, 12, 2) };
            var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, AutoSize = true, Padding = new Padding(12, 2, 12, 2) };
            ok.Click += (s, e) =>
            {
                DownPillar = ColorOf(DownIndex);
                AddedHole = ColorOf(AddedIndex);
                DialogResult = DialogResult.OK;
            };
            CancelButton = cancel;
            AcceptButton = ok;

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            var root = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(16),
            };
            root.Controls.Add(intro, 0, 0);
            root.Controls.Add(grid, 0, 1);
            root.Controls.Add(buttons, 0, 2);
            Controls.Add(root);
        }

        /// <summary>役割を選んだ組が 下階柱／追加の穴 のとき、同じ役割の他の組は「使わない」に戻す（1 つの役割は 1 組だけ）。</summary>
        private void OnRoleChanged(ComboBox changed)
        {
            if (_updating || changed.SelectedIndex == NoneIndex) return;
            _updating = true;
            try
            {
                foreach (var (_, box) in _rows)
                    if (!ReferenceEquals(box, changed) && box.SelectedIndex == changed.SelectedIndex) box.SelectedIndex = NoneIndex;
            }
            finally { _updating = false; }
        }

        /// <summary>選ばれた役割の組の色（無ければ -1）。</summary>
        private int ColorOf(int index)
        {
            foreach (var (color, box) in _rows)
                if (box.SelectedIndex == index) return color;
            return -1;
        }
    }
}
