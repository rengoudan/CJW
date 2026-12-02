using JwShapeCommon;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月2日 範囲選択で選んだ梁の工区を選ぶダイアログ（階画面 Sub と解析画面 FileParseForm で共用）。
    /// </summary>
    public static class GongquDialog
    {
        /// <summary>「未設定に戻す」を選んだときの値。</summary>
        public const string Unset = "";

        /// <summary>工区を選ぶ。キャンセルなら null、「未設定に戻す」は空文字。</summary>
        public static string? Ask(IWin32Window? owner, IReadOnlyList<JwBeam> beams)
        {
            var items = Enumerable.Range('A', 26).Select(c => new { Text = ((char)c).ToString(), Value = ((char)c).ToString() }).ToList();
            items.Add(new { Text = "（未設定に戻す）", Value = Unset });

            // 初期値：選んだ梁で一番多い工区（無ければ A）
            var current = beams.Where(b => !string.IsNullOrEmpty(b.GongQu))
                               .GroupBy(b => b.GongQu).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "A";

            var option = new AntdEditOption { AutoLabelWidth = true, Text = $"選択した梁 {beams.Count} 本の工区を設定" };
            option.AddCombobox("GongQu", "工区", items, "Text", "Value", current);
            using var frm = new AntdEditForm(option);
            frm.Render();
            frm.ShowDialog(owner);
            if (!frm.IsOK) return null;
            return Convert.ToString(frm["GongQu"]) ?? Unset;
        }
    }
}
