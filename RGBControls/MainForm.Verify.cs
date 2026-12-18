using JwSharedConfig;
using RGBControls.Classes;

namespace RGBControls
{
    /// <summary>2026年12月19日 検証モード中は、画面の上に帯を出し続ける（通常のデータと間違えないように）。</summary>
    public partial class MainForm
    {
        private void InstallVerifyBanner()
        {
            if (AppDataPaths.Verify is not { } info) return;
            float k = DeviceDpi / 96f;
            int S(float v) => WorkbenchTheme.Px(v, k);
            var bar = new Panel { Dock = DockStyle.Top, Height = S(40), BackColor = Color.FromArgb(255, 241, 204), Padding = new Padding(S(14), 0, S(8), 0) };
            var text = new System.Windows.Forms.Label
            {
                Text = "検証データを使用中：" + SupportAgent.Describe(info), Dock = DockStyle.Fill, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(140, 80, 0), Font = new Font("Meiryo UI", 10.5f, FontStyle.Bold),
            };
            var back = WorkbenchTheme.ActionButton("通常のデータに戻す", AntdUI.TTypeMini.Warn, () =>
            {
                if (UiMsg.ShowAsk("再起動して、この PC の通常のデータに戻します。よろしいですか？")) SupportAgent.Restart(null);
            }, k);
            back.Dock = DockStyle.Right;
            bar.Controls.Add(text);
            bar.Controls.Add(back);
            Controls.Add(bar);
            bar.BringToFront();      // ヘッダー（Dock=Top）の下
            contentHost.BringToFront(); // 残り全部（Fill）は最後に配置する
        }
    }
}
