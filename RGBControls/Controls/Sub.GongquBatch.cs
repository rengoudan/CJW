using JwCore;
using JwShapeCommon;
using RGBControls.Classes;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月2日 図の「範囲選択」で選んだ梁の工区をまとめて設定する。
    /// 工区は JWW の図面では一定の範囲ごとに決まるため、梁を 1 本ずつ開いて設定しなくてよいようにする。
    /// 原来的单根设定（梁画面 → UpdateCodeEvent）は 1 本ごとに完了メッセージが出るので使わず、まとめて 1 回保存する。
    /// </summary>
    public partial class Sub
    {
        private void SetupGongquBatch()
        {
            jwCanvasControl1.EnableRangeSelect = true;
            jwCanvasControl1.RangeSelectConfirmed += JwCanvasControl1_RangeSelectConfirmed;
        }

        private async void JwCanvasControl1_RangeSelectConfirmed(object? sender, IReadOnlyList<JwBeam> beams)
        {
            if (_subdata == null || beams.Count == 0) return;
            var gongqu = GongquDialog.Ask(this.ParentForm, beams);
            if (gongqu == null) return; // キャンセル

            try
            {
                var ids = beams.Select(b => b.Id).Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
                var updated = await jwProjectMainService.ChangeBeamsGongquAsync(ids, gongqu);
                var updatedSet = updated.ToHashSet();

                // 上書きの本数（設定前の工区が別の値だった梁）
                int overwritten = beams.Count(b => updatedSet.Contains(b.Id) && !string.IsNullOrEmpty(b.GongQu) && b.GongQu != gongqu);

                // 図・一覧のデータにも反映（同じ Id の梁はすべて）
                foreach (var b in _thisCanvas?.Beams?.Where(b => updatedSet.Contains(b.Id)) ?? Enumerable.Empty<JwBeam>())
                    b.GongQu = gongqu;
                foreach (var b in beams.Where(b => updatedSet.Contains(b.Id))) b.GongQu = gongqu;
                foreach (var bd in _subdata.JwBeamDatas.Where(d => updatedSet.Contains(d.Id))) bd.GongQu = gongqu;

                jwCanvasControl1.ClearRangeSelection();
                jwCanvasControl1.ShowGongquColor();
                GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent?.Invoke(this, EventArgs.Empty); // 色・梁一覧・凡例

                string name = gongqu == GongquDialog.Unset ? "未設定" : $"「{gongqu}」";
                var msg = $"梁 {updated.Count} 本の工区を{name}に設定しました。";
                if (overwritten > 0) msg += $"\nうち {overwritten} 本は別の工区から変更しました。";
                int missing = beams.Count - beams.Count(b => updatedSet.Contains(b.Id));
                if (missing > 0) msg += $"\n{missing} 本は保存済みのデータが見つからず、設定できませんでした。";
                this.ParentForm.SuccessModal(msg);
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "工区の一括設定に失敗しました");
                MessageBox.Show("工区の一括設定に失敗しました: " + ex.Message);
            }
        }
    }
}
