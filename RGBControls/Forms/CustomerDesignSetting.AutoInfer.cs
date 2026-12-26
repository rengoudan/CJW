using JwCore;
using JwShapeCommon.ColorInference;
using JwShapeCommon.Jwbase;
using RGBControls.Classes;
using RGBControls.Forms;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年11月29日 「色を自動推定」ボタン。図面の形から各項目の線色（柱・継手記号は描き方も）を推定し、
    /// 確認画面（ColorInferenceForm）で利用者がチェックした項目だけをコンボの選択に反映する。
    /// 保存はしない（「保存」で顧客設定として保存され、同じ顧客の次の図面からはその設定が使われる）。解析処理は変えない。
    /// </summary>
    public partial class CustomerDesignSetting
    {
        private AntdUI.Button? _autoInferButton;

        private void AddAutoInferButton()
        {
            if (_autoInferButton != null || _colorPreviewButton == null) return;
            _autoInferButton = new AntdUI.Button
            {
                Text = "色を自動推定",
                Font = uiButton1.Font,
                Size = _colorPreviewButton.Size,
                Location = new Point(_colorPreviewButton.Right + 12, uiButton1.Top),
                MinimumSize = uiButton1.MinimumSize,
            };
            new ToolTip().SetToolTip(_autoInferButton,
                "図面の形（梁・柱・継手記号・下階柱記号・ブレース・梁符号の文字）から線色を推定します。\n確認画面でチェックした項目だけ反映され、「保存」で確定します。");
            _autoInferButton.Click += async (s, e) => await AutoInferColorsAsync();
            uiButton1.Parent.Controls.Add(_autoInferButton);
            // 2026年12月3日 「色分布を確認」が文字幅に合わせて広がっても重ならないよう、常にその右隣に置く
            var preview = _colorPreviewButton;
            void Follow() { if (_autoInferButton != null) _autoInferButton.Left = preview.Right + 12; }
            preview.SizeChanged += (s, e) => Follow();
            preview.LocationChanged += (s, e) => Follow();
            Follow();
        }

        /// <summary>推定する項目と、設定画面のコンボの対応（名前は「色分布を確認」画面と同じ）。</summary>
        private (string Name, string Role, AntdCombo ColorBox, AntdCombo? MethodBox)[] InferableSettings() => new[]
        {
            ("梁輪郭線", ColorRoles.Beam, uiCbBeamcolor, (AntdCombo?)null),
            ("柱", ColorRoles.Pillar, uiCbpillarcolor, uiComboBox6),
            ("継手記号", ColorRoles.Cutting, uiCbSplitcolor, ucbfgm),
            ("下階柱記号", ColorRoles.DownPillar, uidownpillarcolor, null),
            ("ブレース", ColorRoles.Lianjie, uiComboBox4, null),
            ("梁符号の文字", ColorRoles.PillarText, uiCbTextColor, null),
            (AutoParseSettings.AddedHoleSetting, ColorRoles.AddedHole, uiComboBox8, null), // 2026年12月4日 追加の穴（顧客設定には保存しない）
        };

        private async Task AutoInferColorsAsync()
        {
            if (!LicenseGate.Require(JwLicense.Features.Color)) return; // 2026年12月8日 ライセンス
            string path = _path;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                using var ofd = new OpenFileDialog { Filter = "Jw_cad 図面 (*.jww)|*.jww", Title = "色を推定する図面を選択" };
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                path = ofd.FileName;
            }

            using var card = RGBControls.Controls.DrillWaitCard.Show(this, "色の自動推定", "図面を読み込み中");
            var button = _autoInferButton!;
            button.Enabled = false;
            UseWaitCursor = true;
            JwwColorInference result;
            JwwColorStats stats;
            try
            {
                (result, stats) = await Task.Run(() => (JwwColorInference.Infer(path), JwwColorStats.Read(path)));
            }
            catch (Exception ex)
            {
                card.Dispose(); // エラー画面に重ねない
                JwLogging.AppLog.Warn(ex, "色の自動推定に失敗 {Path}", path);
                RGBControls.Errors.ErrorReporter.Report(ex, "図面を読み込めませんでした。");
                return;
            }
            finally
            {
                UseWaitCursor = false;
                if (!IsDisposed) button.Enabled = true;
            }
            if (IsDisposed) return;
            foreach (var r in result.Roles)
                JwLogging.AppLog.Info("色の自動推定 {Role} = lc{Color} {Method} 確信度 {Confidence:0.00} {Evidence}", r.Name, r.Color, r.Method, r.Confidence, r.Evidence);

            var settings = InferableSettings();
            var items = settings.Select(x => new ColorInferenceForm.Item(
                x.Name, x.Role,
                x.ColorBox.SelectedItem is JwColor c ? c.ColorNumber : -1,
                x.MethodBox?.SelectedItem is PillarDrawingMethod m ? m : null)).ToList();

            using var dlg = new ColorInferenceForm(result, stats, Path.GetFileName(path), items);
            card.CloseWhenReady(dlg);
            if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Changes.Count == 0) return;

            int applied = ApplyColorChanges(dlg.Changes, "色の自動推定");
            if (applied > 0)
                this.ShowSuccessTip($"{applied} 件を反映しました。「保存」を押すと確定します。");
        }

        /// <summary>色（と描き方）の変更をコンボの選択に反映する。保存はしない。反映できた件数を返す。</summary>
        private int ApplyColorChanges(IEnumerable<ColorInferenceForm.Change> changes, string source)
        {
            var settings = InferableSettings();
            int applied = 0;
            foreach (var ch in changes)
            {
                var s = settings.FirstOrDefault(x => x.Name == ch.Setting);
                if (s.ColorBox == null) continue;
                s.ColorBox.SelectedValue = ch.Color;
                bool ok = s.ColorBox.SelectedItem is JwColor c && c.ColorNumber == ch.Color;
                if (ok && ch.Method is { } method && s.MethodBox != null) s.MethodBox.SelectedItem = method;
                if (ok) applied++;
                JwLogging.AppLog.Info("{Source}から設定に反映 {Setting} = lc{Color} {Method} {Result}", source, ch.Setting, ch.Color, ch.Method, ok ? "OK" : "失敗");
            }
            return applied;
        }
    }
}
