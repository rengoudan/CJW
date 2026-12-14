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
            // 2026年12月15日 変更・フォルダを開くは「設定」画面の「出力」へ移動（Pages/SettingsPage.cs）。このボタンはそこへ移動する
            button.Click += (s, e) => ShowSettings(Pages.SettingsSection.Output);
            ProjectWorkFolder.ExportRootChanged += () => UpdateExportRootTip(button);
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
