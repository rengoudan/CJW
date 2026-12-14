namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月15日 階画面の見た目の調整（表示のみ。データ・出力は変えない）。
    /// ・右側の 梁／柱／接続部品 の一覧は高さ 300 固定で、1920×1080 では一番下の接続部品の一覧が画面外に切れていた。
    ///   → 画面の高さに合わせて 梁 45%・柱 25%・接続部品 残り で配分する。
    /// ・上部のボタンの高さ・位置をそろえる（43/46 が混在していた）。
    /// ・梁製造CSV の欄は表示専用（出力はいつもデータから作り直すため、ここを編集しても出力に反映されない）
    ///   → 読み取り専用・折り返しなし（横スクロールで 1 行 1 穴が崩れない。長い CSV の表示も速い）。
    /// </summary>
    public partial class Sub
    {
        private const int ListMinHeight = 120;

        private void SetupLayout()
        {
            SuspendLayout();

            // 右側の一覧：接続部品は残りを埋め、梁・柱は高さに合わせて配分
            panel8.Dock = DockStyle.Fill;
            leftpane.Resize += (_, _) => DistributeListHeights();

            // 上部ボタン：高さ・上端をそろえる
            foreach (var b in new[] { button1, button2, button3, button4, button7, button9 })
            {
                b.Top = 6;
                b.Height = 43;
            }

            // 一覧の余白を少し詰めて、狭い列でも多く表示する
            foreach (var t in new[] { liangtable, zhutable, lianjietable, bbgtable })
                t.Gap = 8;

            // 梁製造CSV：表示専用
            textBox1.ReadOnly = true;
            textBox1.WordWrap = false;
            textBox1.BackColor = SystemColors.Window;

            ResumeLayout(false);
        }

        private void DistributeListHeights()
        {
            int avail = leftpane.ClientSize.Height - divider1.Height - divider2.Height - divider3.Height;
            if (avail <= 0) return;
            int beam = Math.Max(ListMinHeight, avail * 45 / 100);
            int pillar = Math.Max(ListMinHeight, avail * 25 / 100);
            if (panel6.Height == beam && panel7.Height == pillar) return;
            leftpane.SuspendLayout();
            panel6.Height = beam;
            panel7.Height = pillar;
            leftpane.ResumeLayout(true);
        }
    }
}
