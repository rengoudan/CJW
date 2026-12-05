using RGBControls.Classes;

namespace RGBControls
{
    /// <summary>2026年12月5日 ヘッダーの「出力フォルダ設定」ボタン（ソフト全体の出力フォルダ。工事の作業フォルダの既定の置き場所）。</summary>
    public partial class MainForm
    {
        private AntdUI.TooltipComponent? _exportRootTip;

        private void InstallExportRootButton()
        {
            var button = new AntdUI.Button
            {
                Dock = DockStyle.Right,
                Ghost = true,
                IconSvg = "FolderOpenOutlined",
                Size = new System.Drawing.Size(48, 40),
            };
            _exportRootTip = new AntdUI.TooltipComponent();
            UpdateExportRootTip(button);
            button.Click += (s, e) =>
            {
                var cur = ProjectWorkFolder.ExportRoot;
                if (cur != null)
                {
                    var r = MessageBox.Show(this, $"現在の出力フォルダ：\n{cur}\n\n変更しますか？（「いいえ」でフォルダを開きます）",
                        "出力フォルダ設定", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (r == DialogResult.No) { ProjectWorkFolder.OpenFolder(cur); return; }
                    if (r != DialogResult.Yes) return;
                }
                if (ProjectWorkFolder.PickExportRoot(this))
                {
                    UpdateExportRootTip(button);
                    MessageBox.Show(this, $"出力フォルダを設定しました：\n{ProjectWorkFolder.ExportRoot}\n\n作業フォルダが決まっている工事は、そのままの場所に出力します。",
                        "出力フォルダ設定", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            pageHeader1.Controls.Add(button);
            button.BringToFront();
        }

        private void UpdateExportRootTip(AntdUI.Button button)
        {
            var cur = ProjectWorkFolder.ExportRoot;
            _exportRootTip?.SetTip(button, cur == null ? "出力フォルダ設定（未設定）" : "出力フォルダ設定：" + cur);
        }
    }
}
