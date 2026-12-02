using JwShapeCommon;
using RGBControls.Classes;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年12月2日 解析結果の図でも「範囲選択」で梁の工区をまとめて設定する（階画面 Sub.GongquBatch.cs と同じ操作）。
    /// 解析画面ではまだ保存していないので、梁（_jwFileHandle.Beams）の工区を書き換えるだけ。「保存」で一緒に保存される。
    /// </summary>
    public partial class FileParseForm
    {
        private void SetupGongquBatch()
        {
            jwCanvasControl1.EnableRangeSelect = true;
            jwCanvasControl1.RangeSelectConfirmed += JwCanvasControl1_RangeSelectConfirmed;
        }

        private void JwCanvasControl1_RangeSelectConfirmed(object? sender, IReadOnlyList<JwBeam> beams)
        {
            if (beams.Count == 0) return;
            var gongqu = GongquDialog.Ask(this, beams);
            if (gongqu == null) return; // キャンセル

            int overwritten = beams.Count(b => !string.IsNullOrEmpty(b.GongQu) && b.GongQu != gongqu);

            // 図の梁と、保存に使う解析結果の梁（同じ Id）の両方に反映
            var ids = beams.Select(b => b.Id).Where(i => !string.IsNullOrEmpty(i)).ToHashSet();
            foreach (var b in beams) b.GongQu = gongqu;
            foreach (var b in _jwFileHandle?.Beams?.Where(b => ids.Contains(b.Id)) ?? Enumerable.Empty<JwBeam>())
                b.GongQu = gongqu;
            foreach (var b in jwCanvasControl1.CanvasDraw?.jwCanvas?.Beams?.Where(b => ids.Contains(b.Id)) ?? Enumerable.Empty<JwBeam>())
                b.GongQu = gongqu;

            jwCanvasControl1.ClearRangeSelection();
            jwCanvasControl1.ShowGongquColor();
            GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent?.Invoke(this, EventArgs.Empty); // 図の色・凡例を描き直す

            string name = gongqu == GongquDialog.Unset ? "未設定" : $"「{gongqu}」";
            var msg = $"梁 {beams.Count} 本の工区を{name}に設定しました（「保存」で保存されます）。";
            if (overwritten > 0) msg += $"\nうち {overwritten} 本は別の工区から変更しました。";
            this.SuccessModal(msg);
        }
    }
}
