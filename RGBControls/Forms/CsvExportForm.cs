using JwCore;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年12月11日 工事の「CSV出力」の指定画面（梁製造CSV だけ）。
    /// 一括出力の画面から「出力する種類」を除いたもので、階・出力方法（別ファイル／まとめる／連番）・出力先の指定は共通。
    /// 出力そのものも一括出力と同じ処理（NewProjectMainPage.BatchExport.cs の ExportProjectAsync）なので、CSV の内容は同じ。
    /// </summary>
    public sealed class CsvExportForm : BatchExportForm
    {
        public CsvExportForm(JwProjectMainData main, IEnumerable<JwProjectSubData> floors, string? workFolder = null)
            : base(main, floors, workFolder, csvOnly: true)
        {
        }
    }
}
