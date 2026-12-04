using JwCore;
using JwShapeCommon;
using JwShapeCommon.Model;
using RGBControls.Classes;
using RGBJWMain.Controls;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年12月4日 梁画面で穴を追加する。
    /// 「穴追加」→ ルール（穴数 4／2、追加位置 上・中・下）を確定 → 梁プレビューにマウスを移動すると
    /// 中（ウェブ）の中心線に固定され X 方向にだけ動き、始芯・終芯からの距離を表示 → クリックで配置。
    /// 4 穴：中心点を記録し、梁方向 ±28（間距 56）× 上下 56。2 穴：上下 56 の 1 列。
    /// 追加した穴は梁の穴（Holes）になり、2D 図・CSV・3D に反映。
    ///   ・保存済みの梁：DB に保存（JwHoleData）。
    ///   ・解析直後の梁：画面上の梁に反映し、解析画面の「保存」で一緒に保存される（JwFileHandle が Holes を書き出す）。
    /// </summary>
    public partial class NewJwBeamForm
    {
        private Button? _addHoleButton;
        private AddHoleRuleForm.Rule? _pendingHoleRule;

        /// <summary>
        /// 手動追加の穴を持つ梁なら見出しに付ける印。保存済みの梁は DB でも確認する
        /// （図のデータの Holes は描画の途中で空になることがあるため、図のデータだけでは判定しない）。
        /// </summary>
        private string ManualHoleSuffix()
        {
            if (_jwbeam == null) return "";
            bool has = _jwbeam.HasManualHole();
            if (!has && !IsNewBeam && !string.IsNullOrEmpty(_jwbeam.Id))
            {
                try { has = _jwProjectMainService.GetBeamIdsWithManualHoles(new[] { _jwbeam.Id }).Count > 0; }
                catch (Exception ex) { JwLogging.AppLog.Warn(ex, "手動追加の穴を読み込めませんでした"); }
            }
            return has ? "　［手動追加穴あり（図のマゼンタの穴）］" : "";
        }

        private void InitAddHole(FlowLayoutPanel strip)
        {
            if (_addHoleButton != null) return;
            _addHoleButton = new Button
            {
                Text = "穴追加",
                AutoSize = false,
                Size = new Size(110, 32),
                Margin = new Padding(18, 0, 6, 0),
                FlatStyle = FlatStyle.Flat,
            };
            new ToolTip().SetToolTip(_addHoleButton, "穴数・追加位置を決めて、梁プレビュー上で位置をクリックします（右クリック／Esc で取消）");
            _addHoleButton.Click += (s, e) => StartAddHole();
            strip.Controls.Add(_addHoleButton);
        }

        private void StartAddHole()
        {
            if (_jwbeam == null) return;
            if (_jwbeam.DirectionType == JwCore.BeamDirectionType.QingXie)
            {
                UiMsg.ShowError("斜めの梁には穴を追加できません。");
                return;
            }
            using var dlg = new AddHoleRuleForm();
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _pendingHoleRule = dlg.Result;

            if (_radio3D?.Checked == true) _radio2D!.Checked = true; // 位置決めは 2D 図で行う
            if (_singleBeamShow == null)
            {
                UiMsg.ShowError("2D 図が無いため穴を追加できません。");
                return;
            }
            BeginHolePlacement(_singleBeamShow);
        }

        private void BeginHolePlacement(SingleBeamShow view)
        {
            var rule = _pendingHoleRule!;
            double unit = JwFileConsts.JwScale;
            double origin = _jwbeam.SinglePreviewOriginX();
            var faces = _jwbeam.SinglePreviewFaceY();
            double startX = _jwbeam.StartCenter - origin;
            double endX = _jwbeam.EndCenter - origin;
            if (startX > endX) (startX, endX) = (endX, startX);
            // 4 穴は両側の列（±28）が始芯～終芯の内側に入るように（範囲外の列は加工点にならない）
            double half = rule.KongNum == 4 ? JwFileConsts.Kongjing / 2 / unit : 0;
            double margin = 1 / unit;
            double minX = startX + half + margin, maxX = endX - half - margin;
            if (minX > maxX)
            {
                UiMsg.ShowError("梁が短すぎるため、この穴は追加できません。");
                return;
            }

            var faceYs = new List<double>();
            if (rule.Top) faceYs.Add(faces.Top);
            if (rule.Center) faceYs.Add(faces.Center);
            if (rule.Bottom) faceYs.Add(faces.Bottom);

            view.HolePlaced -= OnHolePlaced;
            view.HolePlaced += OnHolePlaced;
            view.BeginHolePlacement(new SingleBeamShow.HolePlacementSpec
            {
                MinX = minX,
                MaxX = maxX,
                StartCenterX = startX,
                EndCenterX = endX,
                LineY = faces.Center,
                FaceYs = faceYs.ToArray(),
                ColumnOffsets = rule.KongNum == 4 ? new[] { -half, half } : new[] { 0d },
                HalfSpacing = JwFileConsts.EllipseSpacing / 2 / unit,
                Radius = JwFileConsts.EllipseDiameter / 2 / unit,
                MmPerUnit = unit,
            });
        }

        private async void OnHolePlaced(object? sender, double previewX)
        {
            var rule = _pendingHoleRule;
            _pendingHoleRule = null;
            if (rule == null || _jwbeam == null) return;

            double coordinate = _jwbeam.SinglePreviewOriginX() + previewX;
            var beam = _jwbeam;
            var hole = beam.AddManualHole(coordinate, rule.KongNum, rule.Top, rule.Center, rule.Bottom);
            double fromStart = Math.Round((coordinate - beam.StartCenter) * JwFileConsts.JwScale);
            JwLogging.AppLog.Info("穴を追加 {Beam} {Num}穴 上{Top}中{Center}下{Bottom} 始芯から{Dist}mm（{Mode}）",
                beam.BeamCode, rule.KongNum, rule.Top, rule.Center, rule.Bottom, fromStart, IsNewBeam ? "解析中・保存時に反映" : "保存済み");
            RefreshBeamViews();

            if (!IsNewBeam)
            {
                try
                {
                    var data = hole.ToData();
                    data.JwBeamDataId = beam.Id;
                    data.Scale = JwFileConsts.JwScale;
                    data.DirectionType = beam.DirectionType;
                    await _jwProjectMainService.AddBeamHoleAsync(data);
                }
                catch (Exception ex)
                {
                    RGBControls.Errors.ErrorReporter.Report(ex, "追加した穴を保存できませんでした。");
                    return;
                }
            }
            GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent?.Invoke(this, EventArgs.Empty);
        }
    }
}
