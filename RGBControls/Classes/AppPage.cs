using System.ComponentModel;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月2日 外壳（MainForm）が持つページの操作口。SunnyUI の IFrame の代わり（表示のみ）。
    /// </summary>
    public interface IAppFrame
    {
        bool SelectPage(int pageIndex);
        bool SelectPage(Guid pageGuid);
    }

    /// <summary>
    /// 2026年12月2日 外壳に載せるページの基底。SunnyUI の UIPage の代わり。
    /// PageIndex / PageGuid で外壳から選べる。タイトルは Text を使う。
    /// 旧 UIPage の通知・通知表示（ShowWarningTip など）は AntdUI の Message / Modal で同じ呼び名のまま提供する。
    /// </summary>
    public class AppPage : UserControl
    {
        public int PageIndex { get; set; }
        public Guid PageGuid { get; set; }
        public bool AllowShowTitle { get; set; }
        public bool ShowTitle { get; set; }
        /// <summary>旧 UIPage.NeedReload の代わり（再表示時に再読込するか）。</summary>
        public bool NeedReload { get; set; }
        public IAppFrame? Frame { get; set; }

        /// <summary>旧 UIPage.Initialize の代わり（最初の表示時）。</summary>
        public event EventHandler? Initialize;
        /// <summary>旧 UIPage.Shown の代わり（Initialize の直後）。</summary>
        public event EventHandler? Shown;
        /// <summary>旧 UIPage が持っていた FormClosed の代わり（ハンドル破棄時）。</summary>
        public event FormClosedEventHandler? FormClosed;

        /// <summary>2026年12月24日 サーバーのデータが変わっていれば表示を最新にする（SQL Server のとき、MainForm.Remote.cs から呼ぶ）。</summary>
        public virtual Task RefreshIfChangedAsync() => Task.CompletedTask;

        /// <summary>ページを閉じる前の通知（旧 UIPage.OnClosing の代わり。外壳からは呼ばれない）。</summary>
        protected virtual void OnClosing(CancelEventArgs e) { }

        private bool _initialized;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (_initialized) return;
            _initialized = true;
            Initialize?.Invoke(this, EventArgs.Empty);
            Shown?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            FormClosed?.Invoke(this, new FormClosedEventArgs(CloseReason.None));
            base.OnHandleDestroyed(e);
        }

        // 提示は今いちばん前にある窓（開いている新規追加ダイアログ等）に出す。無ければこのページの窓。
        private Form? Host => Form.ActiveForm ?? FindForm();

        public void ShowWarningTip(string msg) { if (Host is Form f) AntdUI.Message.warn(f, msg); }
        public void ShowErrorTip(string msg) { if (Host is Form f) AntdUI.Message.error(f, msg); }
        public void ShowSuccessTip(string msg) { if (Host is Form f) AntdUI.Message.success(f, msg); }
        public void ShowInfoTip(string msg) { if (Host is Form f) AntdUI.Message.info(f, msg); }
        public void ShowWarningNotifier(string msg) => ShowWarningTip(msg);
        public void ShowErrorNotifier(string msg) => ShowErrorTip(msg);

        /// <summary>はい／いいえの確認。OK のとき true。</summary>
        public bool ShowAskDialog(string msg) =>
            Host is Form f && AntdUI.Modal.open(f, "確認", msg, AntdUI.TType.Warn) == DialogResult.OK;

        public void SuccessModal(string msg)
        {
            if (Host is Form f) AntdUI.Modal.open(f, "完了", msg, AntdUI.TType.Success);
        }

        /// <summary>処理中の表示（旧 SunnyUI の処理中フォーム）。今は待機カーソルのみ。</summary>
        public void ShowProcessForm(int delayMs)
        {
            Cursor = Cursors.WaitCursor;
        }

        public void HideProcessForm()
        {
            Cursor = Cursors.Default;
        }
    }
}
