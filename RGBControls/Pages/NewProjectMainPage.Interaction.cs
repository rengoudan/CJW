using AntdUI;
using JwCore;
using RGBControls.Controls;
using RGBControls.Forms;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年11月22日 工事・階一覧の操作の追加（表示・画面遷移のみ。データは変えない）。
    /// </summary>
    public partial class NewProjectMainPage
    {
        /// <summary>
        /// 階の画面（梁・柱・連結の一覧と図）を開く。needCheck なら要確認の梁だけを表示し、最初の 1 本を図上で強調する。
        /// 原来的双击处理：先加载楼层的梁和孔，再用 Sub + ShowSubForm 最大化显示。
        /// 2026年12月4日 模态（ShowDialog）→ 普通窗口（Show）：可同时打开多个楼层、并继续操作主画面。
        /// 非模态窗口关闭时由 WinForms 自动 Dispose，因此不再用 using。
        /// 2026年12月26日 開くまでの間、ドリルの待ち表示（DrillWaitCard）を出す。読み込みの方法と順序は変えない。
        /// </summary>
        private async Task OpenFloorViewAsync(JwProjectSubData sub, bool needCheck)
        {
            if (_openingFloor) return; // 開いている途中のダブルクリックで同じ画面を二重に開かない
            _openingFloor = true;
            try
            {
                using var card = DrillWaitCard.Show(Form.ActiveForm ?? _parentForm, $"{sub.FloorName} を開いています…", "図面データを読み込み中");
                await JwProjectMainService.LoadSubCollectionAsync(sub);
                await JwProjectMainService.LoadBeamCollectionsAsync(sub);

                card.Step = "画面を準備中";
                var view = new Sub(sub) { StartWithNeedCheck = needCheck };
                var form = new ShowSubForm(sub, view) { WindowState = FormWindowState.Maximized };
                form.Show();
                await FirstPaintAsync(); // 図が出るまで待ち表示を残す
            }
            finally
            {
                _openingFloor = false;
            }
        }

        private bool _openingFloor;

        /// <summary>たまっている処理（最初の描画・待っている間のクリックを含む）がすべて終わるまで待つ。</summary>
        private static async Task FirstPaintAsync()
        {
            var idle = new TaskCompletionSource();
            void OnIdle(object? s, EventArgs e) => idle.TrySetResult();
            Application.Idle += OnIdle;
            try { await Task.WhenAny(idle.Task, Task.Delay(5000)); } // 描画が続いて暇にならなくても、待ち表示は必ず消す
            finally { Application.Idle -= OnIdle; }
        }

        /// <summary>状態列の「要確認」をクリック → その階の要確認の梁を表示。</summary>
        private async Task<bool> TryOpenNeedCheckFromStatusCellAsync(TableClickEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.RowIndex <= 0) return false;
            if (e.Column?.Key != "ExportCount") return false; // 状態列（NewProjectMainPage.Status.cs）
            if (table1[e.RowIndex - 1].record is not JwProjectSubData sub) return false;
            if (!_floorChecks.TryGetValue(sub.Id, out var c) || !c.NeedsCheck) return false;
            await OpenFloorViewAsync(sub, needCheck: true);
            return true;
        }
    }
}
