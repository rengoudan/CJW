using RGBControls.Classes;

namespace RGBControls
{
    /// <summary>
    /// 2026年12月13日 ヘッダーの「バージョン情報・アップデート」ボタン。
    /// 押すと現在のバージョンとサーバーの最新バージョンを表示し、任意の更新もここから適用できる（処理は RGBJWMain/AppUpdater.cs）。
    /// 起動後にバックグラウンドで確認し、新しい版があればボタンに印を付ける。
    /// </summary>
    public partial class MainForm
    {
        private AntdUI.Button? _updateButton;
        private AntdUI.TooltipComponent? _updateTip;

        private void InstallUpdateButton()
        {
            if (AppUpdateHook.ShowDialog == null) return; // 更新処理が無い起動方法（テスト等）
            _updateButton = new AntdUI.Button
            {
                Dock = DockStyle.Right,
                Ghost = true,
                IconSvg = "CloudSyncOutlined",
                Size = new System.Drawing.Size(48, 40),
            };
            _updateTip = new AntdUI.TooltipComponent();
            _updateTip.SetTip(_updateButton, "バージョン情報・アップデート");
            _updateButton.Click += (s, e) => AppUpdateHook.ShowDialog?.Invoke(this);
            pageHeader1.Controls.Add(_updateButton);
            _updateButton.BringToFront();

            Shown += async (s, e) =>
            {
                if (AppUpdateHook.CheckAvailableAsync == null) return;
                await Task.Delay(TimeSpan.FromSeconds(5));
                string? version;
                try { version = await AppUpdateHook.CheckAvailableAsync(); }
                catch { return; } // 確認できなくても何もしない
                if (version == null || _updateButton.IsDisposed) return;
                AppUpdateHook.AvailableVersion = version; // 2026年12月15日 「設定」画面のバージョン欄にも出す
                _updateButton.Badge = " ";
                _updateTip.SetTip(_updateButton, $"新しいバージョン {version} があります（クリックして更新）");
            };
        }
    }
}
