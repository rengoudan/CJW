using JwLicense;

namespace RGBControls
{
    /// <summary>2026年12月8日 ヘッダーの「ライセンス情報」ボタン（機器コード・級別・使える機能を表示。問い合わせ時に機器コードを伝えてもらう）。</summary>
    public partial class MainForm
    {
        private void InstallLicenseButton()
        {
            var button = new AntdUI.Button
            {
                Dock = DockStyle.Right,
                Ghost = true,
                IconSvg = "SafetyCertificateOutlined",
                Size = new System.Drawing.Size(48, 40),
            };
            new AntdUI.TooltipComponent().SetTip(button, "ライセンス情報");
            button.Click += (s, e) =>
            {
                string code = LicenseManager.MachineCode;
                var current = LicenseManager.Current;
                var p = current?.Payload;
                var lines = new List<string> { "機器コード：" + code };
                if (p != null && current!.State == LicenseState.Allowed)
                {
                    lines.Add("ライセンス：" + p.Level);
                    lines.Add("利用できる機能：" + (p.Features.Length == 0 ? "（なし）" : string.Join("、", p.Features.Select(Features.DisplayName))));
                    lines.Add(current.Online
                        ? "確認：オンライン"
                        : $"確認：オフライン（{p.ExpiresAtTime.ToLocalTime():yyyy/MM/dd HH:mm} までにオンラインでの確認が必要です）");
                }
                lines.Add("");
                lines.Add("機器コードをコピーしますか？");
                if (MessageBox.Show(this, string.Join("\n", lines), "ライセンス情報", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                {
                    try { Clipboard.SetText(code); }
                    catch (System.Runtime.InteropServices.ExternalException) { /* クリップボードが他で使用中 */ }
                }
            };
            pageHeader1.Controls.Add(button);
            button.BringToFront();
        }
    }
}
