using RGBControls.Classes;

namespace RGBJWMain.Forms
{
    public partial class NewJwBeamForm
    {
        /// <summary>CSV 欄（右）の初期幅（96dpi 換算）。</summary>
        private const int CsvColumnWidth = 300;

        /// <summary>2D 図（上）が 2D＋3D の高さに占める初期割合。</summary>
        private const double View2DRatio = 0.55;

        /// <summary>
        /// 2026年11月22日 設計サイズ（AutoScaleMode=Font）は表示スケール 125% 以上だと 1080p の画面からはみ出すため、
        /// 読み込み後に作業領域へ収める（既存の Load 処理は base.OnLoad の中で先に実行される）。
        /// 2026年12月22日 最大化して開く。左に 2D（上）・3D（下）、右に CSV（幅 300）。
        /// 最大化を解除したときは FitToWorkingArea と同じく画面内に収まるサイズに戻る。
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // 2026年12月22日 ボタン列（toolBar）は幅が足りないと折り返すので、上部の高さを見出し＋ボタン列に合わせる
            toolBar.SizeChanged += (s, _) => FitHeaderHeight();
            FitHeaderHeight();
            FormLayoutHelper.FitToWorkingArea(this);
            WindowState = FormWindowState.Maximized;
            ApplyInitialSplit();
            Shown += (s, _) => ApplyInitialSplit(); // 最大化後の大きさで比率を合わせ直す
        }

        private void FitHeaderHeight()
        {
            int h = pageHeader1.Height + toolBar.Height;
            if (panel1.Height != h) panel1.Height = h;
        }

        private void ApplyInitialSplit()
        {
            try
            {
                // 右の CSV 欄は FixedPanel=Panel2 なので、窓の大きさが変わっても幅が保たれる
                int csv = LogicalToDeviceUnits(CsvColumnWidth);
                int d = splitMain.Width - splitMain.SplitterWidth - csv;
                if (d > splitMain.Panel1MinSize) splitMain.SplitterDistance = d;

                int h = (int)(splitViews.Height * View2DRatio);
                if (h > splitViews.Panel1MinSize && h < splitViews.Height - splitViews.Panel2MinSize)
                    splitViews.SplitterDistance = h;
            }
            catch (InvalidOperationException) { } // 窓が極端に小さいときは既定のまま
        }
    }
}
