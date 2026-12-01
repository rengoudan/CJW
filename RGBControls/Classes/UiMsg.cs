using System.Windows.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月2日 メッセージ表示（SunnyUI の UIMessageBox / UIMessageTip の代わり。AntdUI で表示）。
    /// 同じ呼び名で置き換えるため、呼び出し側は UiMsg.ShowError(...) などのまま使える。
    /// </summary>
    public static class UiMsg
    {
        public static void ShowError(string text) =>
            AntdUI.Modal.open("エラー", text, AntdUI.TType.Error);

        public static void ShowWarning(string text) =>
            AntdUI.Modal.open("注意", text, AntdUI.TType.Warn);

        public static void ShowSuccess(string text) =>
            AntdUI.Modal.open("完了", text, AntdUI.TType.Success);

        /// <summary>はい／いいえ。OK のとき true。</summary>
        public static bool ShowAsk(string text) =>
            AntdUI.Modal.open("確認", text, AntdUI.TType.Warn) == DialogResult.OK;

        /// <summary>画面下に短く出す通知（前面の窓に表示）。</summary>
        public static void ShowOk(string text)
        {
            if (Form.ActiveForm is Form f) AntdUI.Message.success(f, text);
        }
    }
}
