using JwServices;
using JwShapeCommon;
using RGBControls.Classes;
using RGBControls.Controls;
using RGBControls.Errors;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年12月26日 「保存」：バックグラウンドで保存し、進捗カードを重ねて段階と件数を見せる。
    /// 原来在 UI 线程同步写库，期间画面卡住，只有等待光标，看不出是否在保存。
    /// 保存に失敗したとき・同じ名前の階があるときは窓を閉じず、もう一度保存できる。
    /// </summary>
    public partial class FileParseForm
    {
        /// <summary>保存中は閉じられない（途中でやめる機能は無い）。</summary>
        private bool _saving;

        private async void uiSymbolButton1_Click(object? sender, EventArgs e)
        {
            if (_saving || _jwFileHandle is not { } handle) return;
            _saving = true; // 階名の確認の間の二度押しも防ぐ
            try
            {
                // 2026年11月29日 自動解析：ツールバーの階名を反映（空・重複ならここで止めて直してもらう）
                if (!await ApplyFloorNameAsync()) return;
                if (!await SaveWithProgressAsync(handle)) return;
            }
            catch (Exception ex)
            {
                ErrorReporter.Report(ex, "解析結果の保存に失敗しました。");
                return;
            }
            finally
            {
                _saving = false;
            }
            DialogResult = DialogResult.OK;
        }

        /// <summary>保存できたら true。知らせることがあれば、カードを片付けてから知らせて false。</summary>
        private async Task<bool> SaveWithProgressAsync(JwFileHandle handle)
        {
            string floorName = "";
            string? warning = null;
            Exception? error = null;
            var button = uiSymbolButton1.Text;
            var others = uiSplitContainer1.Panel2.Controls.Cast<Control>().Where(c => c.Enabled).ToList();
            // 保存中に梁画面を開く・工区を変えるなどの操作をさせない（保存中のデータと画面の DbContext を触るため）
            void SetBusy(bool busy)
            {
                panel2.Enabled = !busy;
                uiSplitContainer1.Panel1.Enabled = !busy;
                if (_settingsStrip != null) _settingsStrip.Enabled = !busy;
                foreach (var c in others) c.Enabled = !busy;
                uiSymbolButton1.Text = busy ? "保存中…" : button;
            }

            var card = new SaveProgressCard(_floorBox?.Text.Trim() is { Length: > 0 } n ? n : jwProjectPathModel!.FloorName ?? "", DeviceDpi);
            uiSplitContainer1.Panel2.Controls.Add(card);
            card.BringToFront();
            SetBusy(true);
            try
            {
                await Task.Delay(30); // カードを描いてから始める
                handle.CreateData();
                card.SetDrawing(handle);
                floorName = handle._subData!.FloorName ?? "";
                // UI スレッドで作った Progress<T> は通知を UI スレッドへ戻す
                var progress = new Progress<ImportProgress>(card.Apply);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                if (await JwProjectMainService.SaveParseResultInBackgroundAsync(ServiceFactory.GetInstance(), handle, progress))
                {
                    JwLogging.AppLog.Info("解析結果を保存 {Ms}ms 梁 {Beams}・穴 {Holes} {Floor}", watch.ElapsedMilliseconds, handle._beamdatas.Count, handle._holeDatas.Count, floorName);
                    card.Apply(new ImportProgress(ImportStep.Settings, 0, 0, 0, 0));
                    await AfterSavedAsync(handle);
                    card.Complete();
                    await Task.Delay(600); // 図が塗り終わり、完了したことが見えるように
                }
                else warning = $"階「{floorName}」は、この工事に既に取り込まれています。\n階名を変えてから保存してください。";
            }
            catch (FloorLimitException ex)
            {
                warning = ex.Message; // 2026年11月22日 工事の階数を超える取り込み（別の窓で先に保存された場合など）。何も保存されていない
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (error == null && warning == null)
            {
                if (Owner is { IsDisposed: false } owner) AntdUI.Message.success(owner, $"「{floorName}」を保存しました");
                return true;
            }
            card.Dispose();
            SetBusy(false);
            if (error != null) ErrorReporter.Report(error, "解析結果の保存に失敗しました。");
            else UiMsg.ShowWarning(warning!);
            return false;
        }

        /// <summary>保存の後始末。ここで失敗しても解析結果は保存済みなので、失敗扱いにしない（やり直すと同じ階を二重に取り込もうとする）。</summary>
        private async Task AfterSavedAsync(JwFileHandle handle)
        {
            try
            {
                JwProjectMainService.RefreshAfterImport(jwProjectPathModel!.MainData.Id, handle._subData!.Id);
                // 2026年12月19日 図面の控え（解析の問題を再現するため。JwData/SupportPackage.cs の DrawingArchive）
                SupportAgent.ArchiveDrawing(handle._subData.Id, jwProjectPathModel.Path);
                await SavePendingSettingsAsync(); // 2026年11月29日 使った解析設定を顧客設定として保存
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Error(ex, "解析結果の保存後の処理に失敗 {Floor}", handle._subData?.FloorName);
            }
        }
    }
}
