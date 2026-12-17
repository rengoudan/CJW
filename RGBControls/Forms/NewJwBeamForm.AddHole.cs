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
        /// <summary>調整中の手動追加の穴の Id（新規追加のときは null）。</summary>
        private string? _editingHoleId;

        /// <summary>2D 図を作り直したあとに呼ぶ。調整できる穴（手動追加の穴）をクリックで選べるようにする。</summary>
        private void AttachManualHolePicking(SingleBeamShow view)
        {
            view.ManualHoleTargets = BuildManualHoleTargets();
            view.ManualHolePicked -= OnManualHolePicked;
            view.ManualHolePicked += OnManualHolePicked;
            view.ManualHoleMenuRequested -= OnManualHoleMenuRequested;
            view.ManualHoleMenuRequested += OnManualHoleMenuRequested;
        }

        private AddHoleRuleForm.Rule RuleOf(JwHole hole) =>
            new(hole.KongNum == 4 ? 4 : 2, hole.HasTop, hole.HasCenter, hole.HasBottom);

        private JwHole? FindManualHole(string holeId) =>
            _jwbeam?.Holes.FirstOrDefault(h => h?.Id == holeId && h.FirstCreateFrom == HoleCreateFrom.Manual);

        /// <summary>右クリックされた手動追加の穴のメニュー：位置の調整・種類の変更・削除。</summary>
        private void OnManualHoleMenuRequested(object? sender, string holeId)
        {
            if (FindManualHole(holeId) == null) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add("位置を調整（左クリックでも可）", null, (s, e) => OnManualHolePicked(sender, holeId));
            menu.Items.Add("種類を変更（4／2 穴・上中下）…", null, (s, e) => ChangeManualHoleRule(holeId));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("この穴を削除", null, async (s, e) => await DeleteManualHoleAsync(holeId));
            menu.Show(Control.MousePosition);
        }

        /// <summary>手動追加の穴の種類を変える：ルールを選び直してから、位置を決める（確定時に種類と位置を反映）。</summary>
        private void ChangeManualHoleRule(string holeId)
        {
            var hole = FindManualHole(holeId);
            if (hole == null || _singleBeamShow == null) return;
            using var dlg = new AddHoleRuleForm(RuleOf(hole));
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            BeginEditHole(holeId, dlg.Result);
        }

        /// <summary>手動追加の穴を、指定したルールのまま位置決めモードにする（現在の位置を元の位置として表示）。</summary>
        private void BeginEditHole(string holeId, AddHoleRuleForm.Rule rule)
        {
            var hole = FindManualHole(holeId);
            if (_jwbeam == null || hole?.Location == null || _singleBeamShow == null) return;

            bool horizontal = _jwbeam.DirectionType == JwCore.BeamDirectionType.Horizontal;
            double origin = _jwbeam.SinglePreviewOriginX();
            double originalX = (horizontal ? hole.Location.X : hole.Location.Y) - origin;
            _pendingHoleRule = rule;
            _editingHoleId = holeId;

            if (_radio3D?.Checked == true) _radio2D!.Checked = true; // 位置決めは 2D 図で行う
            BeginHolePlacement(_singleBeamShow, originalX);
        }

        /// <summary>手動追加の穴を削除する（確認のあと、画面の梁と保存済みの DB から消す）。</summary>
        private async Task DeleteManualHoleAsync(string holeId)
        {
            var beam = _jwbeam;
            var hole = FindManualHole(holeId);
            if (beam == null || hole?.Location == null) return;

            double coord = beam.DirectionType == JwCore.BeamDirectionType.Horizontal ? hole.Location.X : hole.Location.Y;
            double fromStart = Math.Round((coord - beam.StartCenter) * JwFileConsts.JwScale);
            if (!UiMsg.ShowAsk($"始芯から {fromStart:0} mm の穴を削除します。よろしいですか？（元に戻せません）")) return;

            JwLogging.AppLog.Info("穴を削除 {Beam} {Num}穴 上{Top}中{Center}下{Bottom} 始芯から{Dist}mm（{Mode}）",
                beam.BeamCode, hole.KongNum, hole.HasTop, hole.HasCenter, hole.HasBottom, fromStart, IsNewBeam ? "解析中・保存時に反映" : "保存済み");
            beam.RemoveManualHole(hole);
            RefreshBeamViews();

            if (!IsNewBeam)
            {
                try
                {
                    await _jwProjectMainService.DeleteBeamHoleAsync(hole.Id);
                }
                catch (Exception ex)
                {
                    RGBControls.Errors.ErrorReporter.Report(ex, "削除した穴を保存先から消せませんでした。");
                    return;
                }
            }
            GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent?.Invoke(this, EventArgs.Empty);
        }

        private List<SingleBeamShow.ManualHoleTarget> BuildManualHoleTargets()
        {
            var list = new List<SingleBeamShow.ManualHoleTarget>();
            if (_jwbeam == null) return list;
            bool horizontal = _jwbeam.DirectionType == JwCore.BeamDirectionType.Horizontal;
            double unit = JwFileConsts.JwScale;
            double origin = _jwbeam.SinglePreviewOriginX();
            var faces = _jwbeam.SinglePreviewFaceY();
            double r = JwFileConsts.EllipseDiameter / 2 / unit;        // 穴の半径
            double halfSpacing = JwFileConsts.EllipseSpacing / 2 / unit; // 上下の半間距
            foreach (var h in _jwbeam.Holes)
            {
                if (h?.Location == null || h.FirstCreateFrom != HoleCreateFrom.Manual) continue;
                double cx = (horizontal ? h.Location.X : h.Location.Y) - origin;
                double colHalf = h.KongNum == 4 ? JwFileConsts.Kongjing / 2 / unit : 0;
                var faceYs = new List<double>();
                if (h.HasTop) faceYs.Add(faces.Top);
                if (h.HasCenter) faceYs.Add(faces.Center);
                if (h.HasBottom) faceYs.Add(faces.Bottom);
                if (faceYs.Count == 0) continue;
                list.Add(new SingleBeamShow.ManualHoleTarget
                {
                    HoleId = h.Id,
                    CenterX = cx,
                    MinX = cx - colHalf - r,
                    MaxX = cx + colHalf + r,
                    MinY = faceYs.Min() - halfSpacing - r,
                    MaxY = faceYs.Max() + halfSpacing + r,
                });
            }
            return list;
        }

        /// <summary>手動追加の穴をクリックされたとき：その穴の種類（4／2穴・上中下）のまま位置を調整する。</summary>
        private void OnManualHolePicked(object? sender, string holeId)
        {
            var hole = FindManualHole(holeId);
            if (hole == null) return;
            BeginEditHole(holeId, RuleOf(hole));
        }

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
            _editingHoleId = null; // 新規追加（調整ではない）

            if (_radio3D?.Checked == true) _radio2D!.Checked = true; // 位置決めは 2D 図で行う
            if (_singleBeamShow == null)
            {
                UiMsg.ShowError("2D 図が無いため穴を追加できません。");
                return;
            }
            BeginHolePlacement(_singleBeamShow);
        }

        /// <param name="originalX">調整のとき：穴の元の位置（図の座標）。新規追加のときは null。</param>
        private void BeginHolePlacement(SingleBeamShow view, double? originalX = null)
        {
            var rule = _pendingHoleRule!;
            double unit = JwFileConsts.JwScale;
            double origin = _jwbeam.SinglePreviewOriginX();
            var faces = _jwbeam.SinglePreviewFaceY();
            double startX = _jwbeam.StartCenter - origin;
            double endX = _jwbeam.EndCenter - origin;
            if (startX > endX) (startX, endX) = (endX, startX);
            // 4 穴は両側の列（±28）が始芯～終芯の内側に入るように（範囲外の列は加工点にならない）
            // 選んだ面の既存の穴組の中心・穴の列（調整中の穴は除く）。前の穴組・前の穴との間隔表示に使う
            var existing = (BeamPreviewModel.Create(_jwbeam)?.Faces ?? new())
                .Where(f => f.CsvName switch { "右面" => rule.Top, "上面" => rule.Center, _ => rule.Bottom })
                .Select(f =>
                {
                    var groups = f.Groups.Where(g => _editingHoleId == null || g.HoleId != _editingHoleId).ToList();
                    return new SingleBeamShow.FaceHoles(f.Name,
                        groups.Select(g => g.CenterMm).ToArray(),
                        groups.SelectMany(g => g.Columns).Select(c => c.CsvX).Distinct().ToArray());
                })
                .ToArray();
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
                ExistingHoles = existing,
                OriginalX = originalX,
            });
        }

        private async void OnHolePlaced(object? sender, double previewX)
        {
            var rule = _pendingHoleRule;
            var editingId = _editingHoleId;
            _pendingHoleRule = null;
            _editingHoleId = null;
            if (rule == null || _jwbeam == null) return;

            double coordinate = _jwbeam.SinglePreviewOriginX() + previewX;
            if (editingId != null)
            {
                await ApplyManualHoleAsync(editingId, coordinate, rule);
                return;
            }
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

        /// <summary>調整した手動追加の穴（位置・種類）を反映する（保存済みの梁は DB の行も更新）。</summary>
        private async Task ApplyManualHoleAsync(string holeId, double coordinate, AddHoleRuleForm.Rule rule)
        {
            var beam = _jwbeam;
            if (beam == null) return;
            var hole = beam.Holes.FirstOrDefault(h => h?.Id == holeId);
            if (hole == null) return;

            double fromStart = Math.Round((coordinate - beam.StartCenter) * JwFileConsts.JwScale);
            JwLogging.AppLog.Info("穴を調整 {Beam} {Num}穴 上{Top}中{Center}下{Bottom} 始芯から{Dist}mm（{Mode}）",
                beam.BeamCode, rule.KongNum, rule.Top, rule.Center, rule.Bottom, fromStart, IsNewBeam ? "解析中・保存時に反映" : "保存済み");
            beam.UpdateManualHole(hole, coordinate, rule.KongNum, rule.Top, rule.Center, rule.Bottom);
            RefreshBeamViews();

            if (!IsNewBeam)
            {
                try
                {
                    await _jwProjectMainService.UpdateBeamHoleAsync(hole.ToData());
                }
                catch (Exception ex)
                {
                    RGBControls.Errors.ErrorReporter.Report(ex, "調整した穴を保存できませんでした。");
                    return;
                }
            }
            GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent?.Invoke(this, EventArgs.Empty);
        }
    }
}
