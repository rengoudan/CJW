namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年12月4日 梁画面の「穴追加」のルール：穴数（4／2）と追加する面（上・中・下＝梁プレビューの上・中・下）。
    /// 4 穴：中心点を記録し、梁方向・上下とも間距 56 の 4 穴。2 穴：上下間距 56 の 2 穴。
    /// </summary>
    public class AddHoleRuleForm : Form
    {
        private readonly RadioButton _four = new() { Text = "4 穴（中心点・間距 56）", AutoSize = true, Checked = true };
        private readonly RadioButton _two = new() { Text = "2 穴（上下間距 56）", AutoSize = true };
        private readonly CheckBox _top = new() { Text = "上", AutoSize = true };
        private readonly CheckBox _center = new() { Text = "中", AutoSize = true, Checked = true };
        private readonly CheckBox _bottom = new() { Text = "下", AutoSize = true };

        /// <summary>穴数（4／2）と追加する面（上＝上フランジ・中＝ウェブ・下＝下フランジ）</summary>
        public sealed record Rule(int KongNum, bool Top, bool Center, bool Bottom);

        public int KongNum => _four.Checked ? 4 : 2;
        public bool OnTop => _top.Checked;
        public bool OnCenter => _center.Checked;
        public bool OnBottom => _bottom.Checked;
        public Rule Result => new(KongNum, OnTop, OnCenter, OnBottom);

        /// <param name="preset">種類の変更のとき、現在の穴の種類（初期値にする）。新規追加のときは null。</param>
        public AddHoleRuleForm(Rule? preset = null)
        {
            Text = preset == null ? "穴追加ルール" : "穴の種類を変更";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Meiryo UI", 10F);
            Padding = new Padding(12);

            var countBox = new GroupBox { Text = "1. 穴数", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8) };
            var countFlow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            countFlow.Controls.AddRange(new Control[] { _four, _two });
            countBox.Controls.Add(countFlow);

            var faceBox = new GroupBox { Text = "2. 追加位置（梁プレビューの上・中・下）", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8) };
            var faceFlow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            faceFlow.Controls.AddRange(new Control[] { _top, _center, _bottom });
            faceBox.Controls.Add(faceFlow);

            var ok = new Button { Text = "確定", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            buttons.Controls.AddRange(new Control[] { cancel, ok });

            var hint = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(360, 0),
                ForeColor = SystemColors.GrayText,
                Text = "確定後、梁プレビューにマウスを移動すると中（ウェブ）の中心線に固定され、X 方向にだけ動きます。←→／ホイールで 1mm ずつ調整、数字＋Enter で始芯からの距離を指定。クリック／Enter で配置、右クリック／Esc で取消。",
            };

            var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            layout.Controls.Add(countBox);
            layout.Controls.Add(faceBox);
            layout.Controls.Add(hint);
            layout.Controls.Add(buttons);
            Controls.Add(layout);

            if (preset != null)
            {
                _four.Checked = preset.KongNum == 4;
                _two.Checked = preset.KongNum != 4;
                _top.Checked = preset.Top;
                _center.Checked = preset.Center;
                _bottom.Checked = preset.Bottom;
            }
            AcceptButton = ok;
            CancelButton = cancel;
            ok.Click += (s, e) =>
            {
                if (!OnTop && !OnCenter && !OnBottom)
                {
                    MessageBox.Show(this, "追加位置（上・中・下）を 1 つ以上選んでください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    DialogResult = DialogResult.None;
                }
            };
        }
    }
}
