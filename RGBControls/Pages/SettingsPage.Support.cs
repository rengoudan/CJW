using JwSharedConfig;
using RGBControls.Classes;

namespace RGBControls.Pages
{
    /// <summary>2026年12月19日 「メンテナンス」の検証データ（切り替え）。</summary>
    public partial class SettingsPage
    {
        private Control BuildVerify()
        {
            var card = FixedCard(S(720), S(160));
            card.Controls.Add(WorkbenchTheme.SectionTitle("検証データ", _k));
            var note = Note(S(44), S(50), "");
            card.Controls.Add(note);
            var buttons = Buttons(S(102));
            card.Controls.Add(buttons);

            void Fill()
            {
                foreach (var c in buttons.Controls.Cast<Control>().ToList()) c.Dispose();
                var latest = AppDataPaths.ListVerifyData().FirstOrDefault();
                if (AppDataPaths.Verify is { } current)
                {
                    note.Text = "検証データを使用中です：" + SupportAgent.Describe(current) + "\nこの PC の通常のデータは変わっていません。";
                    buttons.Controls.Add(WorkbenchTheme.ActionButton("通常のデータに戻す", AntdUI.TTypeMini.Primary, () =>
                    {
                        if (ShowAskDialog("再起動して、この PC の通常のデータに戻します。よろしいですか？")) SupportAgent.Restart(null);
                    }, _k));
                    if (Directory.Exists(AppDataPaths.DrawingDirectory))
                        buttons.Controls.Add(WorkbenchTheme.ActionButton("図面の控えを開く", AntdUI.TTypeMini.Default,
                            () => ProjectWorkFolder.OpenFolder(AppDataPaths.DrawingDirectory), _k, ghost: true));
                    if (latest == null || latest.Directory == current.Directory) return;
                }
                else note.Text = latest == null
                    ? "サーバーから受け取った検証データはありません。"
                    : "受け取った検証データ：" + SupportAgent.Describe(latest) + "\n切り替えると再起動します。この PC の通常のデータは変わりません。";
                if (latest != null)
                    buttons.Controls.Add(WorkbenchTheme.ActionButton("新しい検証データに切り替え", AntdUI.TTypeMini.Default, () =>
                    {
                        if (ShowAskDialog($"再起動して検証データに切り替えます。\n{SupportAgent.Describe(latest)}\nよろしいですか？")) SupportAgent.Restart(latest);
                    }, _k, ghost: true));
            }
            Fill();
            VisibleChanged += (s, e) => { if (Visible && !card.IsDisposed) Fill(); };
            return card;
        }
    }
}
