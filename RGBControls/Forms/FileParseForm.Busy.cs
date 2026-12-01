using System.Windows.Forms;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年12月2日 処理中の表示（旧 SunnyUI の処理中フォームの代わり）。今は待機カーソルのみ。
    /// </summary>
    public partial class FileParseForm
    {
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
