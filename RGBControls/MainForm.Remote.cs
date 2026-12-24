using RGBControls.Classes;

namespace RGBControls
{
    /// <summary>
    /// 2026年12月24日 SQL Server のとき、ほかのソフトからこのソフトに戻ったら、表示中の画面をほかの利用者の変更に合わせる
    /// （変更が無ければ何もしない）。ローカル（SQLite）では何もしない。
    /// </summary>
    public partial class MainForm
    {
        private const int WM_ACTIVATEAPP = 0x001C;

        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_ACTIVATEAPP && m.WParam != IntPtr.Zero && DatabaseStartup.IsRemote && IsHandleCreated)
                BeginInvoke(RefreshCurrentPage);
        }

        /// <summary>確認画面を開いている間・処理中は、裏の一覧を入れ替えない。</summary>
        private async void RefreshCurrentPage()
        {
            if (IsDisposed || _current == null || SpinRunner.IsBusy || !IsWindowEnabled(Handle)) return;
            try { await _current.RefreshIfChangedAsync(); }
            catch (Exception ex) { JwLogging.AppLog.Warn(ex, "画面を最新にできません"); }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr hWnd);
    }
}
