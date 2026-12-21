using AntdUI;
using JwCore;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年11月22日 階一覧の上に、よく使う出力のボタンを並べる（右クリックメニューと同じ処理を呼ぶだけ）。
    /// 原来所有导出都只在右键菜单里，新用户不容易发现。右键菜单保持不变。
    /// </summary>
    public partial class NewProjectMainPage
    {
        private System.Windows.Forms.Label? _exportBarFloor;
        private readonly List<AntdUI.Button> _exportBarButtons = new();

        private static readonly string[] ExportBarItems =
        {
            "要確認の梁を表示", "梁製造CSV", "梁JW出力", "番付図上JW出力", "番付図下JW出力", "ブレース施工図", "金物伏図JW出力",
        };

        private void InitExportBar()
        {
            if (_exportBarFloor != null) return;
            // 2026年12月3日 高さ・余白を DPI に合わせる（以前は 96 DPI の固定値で、150% だとボタンの文字が描かれなかった）。
            // 未選択時のボタンは Ghost だと背景も枠も文字もほぼ見えないため、枠付きの通常ボタンにする。
            float k = DeviceDpi / 96f;
            int Px(float v) => (int)Math.Round(v * k);
            var font = new Font(Classes.WorkbenchTheme.FontName, 10f); // UiFont が日本語 UI フォントへ置き換える
            // 窓が狭いとき（低解像度・高スケール）は右側のボタンが切れないよう折り返し、帯の高さも合わせて伸ばす
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, Px(48)), Padding = new Padding(Px(8), Px(6), Px(8), 0), WrapContents = true, Font = font };
            _exportBarFloor = new System.Windows.Forms.Label { AutoSize = true, Margin = new Padding(0, Px(9), Px(12), Px(6)), Text = "階を選択してください" };
            bar.Controls.Add(_exportBarFloor);
            foreach (var text in ExportBarItems)
            {
                var b = new AntdUI.Button
                {
                    Text = text,
                    Font = font,
                    AutoSizeMode = TAutoSize.Width,
                    Height = Px(36),
                    Margin = new Padding(0, 0, Px(6), Px(6)),
                    Enabled = false,
                    Radius = 6,
                    Type = text == "梁製造CSV" ? TTypeMini.Primary : TTypeMini.Default,
                    BorderWidth = text == "梁製造CSV" ? 0 : 1,
                };
                b.Click += (s, e) =>
                {
                    if (selectedsubData != null) contextMenuStrip1_Opening(new ContextMenuStripItem(text));
                };
                _exportBarButtons.Add(b);
                bar.Controls.Add(b);
            }
            panel3.Controls.Add(bar);
            bar.SendToBack(); // 表（Fill）より先に Dock=Top を確定させる
            table1.SelectIndexChanged += (s, e) => OnFloorSelected();
        }

        /// <summary>左クリックで選んだ階も、右クリックと同じく「選択中の階」にする。</summary>
        private void OnFloorSelected()
        {
            if (table1.SelectedIndex > 0 && table1[table1.SelectedIndex - 1].record is JwProjectSubData sub)
                selectedsubData = sub;
            UpdateExportBar();
        }

        private void UpdateExportBar()
        {
            if (_exportBarFloor == null) return;
            UpdateCardTitles(); // 2026年12月11日 NewProjectMainPage.Layout.cs
            bool has = selectedsubData != null && table1.DataSource != null && table1.SelectedIndex > 0;
            _exportBarFloor.Text = has ? $"選択中の階：{selectedsubData!.FloorName}" : "階を選択してください";
            foreach (var b in _exportBarButtons) b.Enabled = has;
        }
    }
}
