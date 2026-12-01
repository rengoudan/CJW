using System.Drawing;
using System.Drawing.Drawing2D;
using JwCore;
using JwShapeCommon;

namespace RGBJWMain.Controls
{
    /// <summary>
    /// 2026年12月1日 解析プレビューの寸法＝各梁の芯芯間距離（JwBeam.StartCenter ～ EndCenter）。
    /// ・水平梁：StartCenter / EndCenter は X。中心線（CenterLine＝Y）ごとにまとめ、1 グループ＝1 段。
    ///   中心線の中間値（最小と最大の中央）以上は図の上側、未満は下側に並べ、図の端に近い梁ほど外側。
    /// ・垂直梁：StartCenter / EndCenter は Y。中心線（X）ごとに 1 段。中間値以上は右側、未満は左側（端に近いほど外側）。
    /// ・同じ方向の中で起点・終点が同じ寸法は 1 つだけ表示（図に近い段のものを残す）。
    /// ・数値は図面座標から実寸で計算し、位置は JwCanvasDraw と同じ座標変換で画面に合わせる。
    /// ・寸法線・文字の大きさは画面のピクセルで一定（拡大縮小しても読みやすい）。
    /// </summary>
    public partial class JwShowBeams
    {
        private bool _showDimension = true;

        /// <summary>段の間隔（px）。</summary>
        private const int DimLayerPitch = 22;

        /// <summary>寸法を表示しないときの図の自動フィットの余白（合計 px）。</summary>
        private const int DimensionNoneMargin = 40;

        /// <summary>寸法を表示するか（画面の「寸法」スイッチ）。切り替えると余白を変えて図を合わせ直す。</summary>
        public bool ShowDimension
        {
            get => _showDimension;
            set
            {
                if (_showDimension == value) return;
                _showDimension = value;
                setcanvas(_canvasDraw);
                Invalidate();
            }
        }

        private static readonly Color DimColor = Color.FromArgb(185, 185, 185);

        /// <summary>カーソルの下の梁に対応する寸法の色（梁のホバー枠と同じ色）。</summary>
        private static readonly Color DimHoverColor = Color.FromArgb(120, 200, 255);

        /// <summary>梁の中心線（水平＝Y、垂直＝X）。2026年12月1日 jww 出力と共通（GridDimension）。</summary>
        private static double CenterLineOf(JwBeam b) => GridDimension.CenterLineOf(b);

        /// <summary>2026年12月1日 段の分け方は jww 出力（JwCanvas.DrawGridDimensions）と共通（GridDimension.SplitLayers）。</summary>
        private static (List<GridDimension.Layer> High, List<GridDimension.Layer> Low) SplitLayers(IEnumerable<JwBeam> beams, BeamDirectionType dir)
            => GridDimension.SplitLayers(beams, dir);

        /// <summary>図の自動フィットの余白（左右合計, 上下合計）。寸法の段数に合わせる。</summary>
        private (int X, int Y) DimensionFitMargin(JwCanvasDraw canvasDraw)
        {
            if (!_showDimension || canvasDraw?.jwCanvas?.Beams == null) return (DimensionNoneMargin, DimensionNoneMargin);
            var beams = canvasDraw.jwCanvas.Beams;
            var h = SplitLayers(beams, BeamDirectionType.Horizontal);   // 上・下の段数
            var v = SplitLayers(beams, BeamDirectionType.Vertical);     // 右・左の段数
            // 図は中央に置かれるので、段数の多い側に必要な分の 2 倍
            int Need(int n) => Math.Max(DimensionNoneMargin, 2 * (n * DimLayerPitch + 20));
            return (Need(Math.Max(v.High.Count, v.Low.Count)), Need(Math.Max(h.High.Count, h.Low.Count)));
        }

        /// <summary>OnPaint から呼ぶ（座標変換は適用済み）。</summary>
        private void DrawGridDimensions(Graphics g)
        {
            if (!_showDimension || _bounds == null || _canvasDraw?.jwCanvas?.Beams == null) return;
            var beams = _canvasDraw.jwCanvas.Beams;
            if (beams.Count == 0) return;

            // 図の外形（梁・柱の描画位置）
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var d in _bounds.Where(b => b.ShapeType == DrawShapeType.Beam || b.ShapeType == DrawShapeType.Pillar))
            {
                var r = Box(d);
                if (r.IsEmpty) continue;
                minX = Math.Min(minX, r.Left); maxX = Math.Max(maxX, r.Right);
                minY = Math.Min(minY, r.Top); maxY = Math.Max(maxY, r.Bottom);
            }
            if (minX > maxX) return;

            // 図面座標 → 画面座標（JwCanvasDraw.Draw / JWPoint.Zoom・ChangeAxis と同じ）
            double k = _canvasDraw.Beilv, ax = _canvasDraw.AxisX, ay = _canvasDraw.AxisY;
            float SX(double x) => (float)(x * k + ax);
            float SY(double y) => (float)(ay - y * k);

            float px = 1f / Math.Max(scale, 0.01f);     // 画面 1 ピクセル分の論理長
            float pitch = DimLayerPitch * px, gap = 3 * px, dot = 2.5f * px;
            using var pen = new Pen(DimColor, px);
            using var brush = new SolidBrush(DimColor);
            using var font = new Font(Font.FontFamily, 12 * px, FontStyle.Regular, GraphicsUnit.Pixel);
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 2026年12月1日 カーソルの下の梁と対応する寸法（同じ方向で芯芯の起点・終点が同じもの）を強調表示する。
            // 重複をまとめた寸法なので、どの段にあっても 1 つだけ一致する。
            var hb = HoverBeam;
            (BeamDirectionType Dir, double Start, double End, double CenterLine)? hov = null;
            if (hb != null && !_dragging && (hb.DirectionType == BeamDirectionType.Horizontal || hb.DirectionType == BeamDirectionType.Vertical))
                hov = (hb.DirectionType, Math.Min(hb.StartCenter, hb.EndCenter), Math.Max(hb.StartCenter, hb.EndCenter), CenterLineOf(hb));
            double tol = GridDimension.Tolerance;
            bool IsHover(BeamDirectionType dir, double s, double e) =>
                hov is { } hv && hv.Dir == dir && Math.Abs(hv.Start - s) <= tol && Math.Abs(hv.End - e) <= tol;

            // 寸法を集める（A, B＝寸法の両端、At＝寸法線の位置：いずれも画面に合わせた論理座標）
            var dims = new List<(float A, float B, float At, bool Horizontal, int Outward, string Text, bool Hot)>();
            // 水平梁（X 方向の寸法）：中心線（Y）が中間値以上は上側、未満は下側。端に近い梁ほど外側
            var h = SplitLayers(beams, BeamDirectionType.Horizontal);
            for (int i = 0; i < h.High.Count; i++)
                foreach (var (s, e) in h.High[i].Spans)
                    dims.Add((SX(s), SX(e), minY - pitch * (i + 1), true, -1, GridDimension.Text(s, e), IsHover(BeamDirectionType.Horizontal, s, e)));
            for (int i = 0; i < h.Low.Count; i++)
                foreach (var (s, e) in h.Low[i].Spans)
                    dims.Add((SX(s), SX(e), maxY + pitch * (i + 1), true, +1, GridDimension.Text(s, e), IsHover(BeamDirectionType.Horizontal, s, e)));

            // 垂直梁（Y 方向の寸法）：中心線（X）が中間値以上は右側、未満は左側。端に近い梁ほど外側
            var v = SplitLayers(beams, BeamDirectionType.Vertical);
            for (int i = 0; i < v.High.Count; i++)
                foreach (var (s, e) in v.High[i].Spans)
                    dims.Add((SY(s), SY(e), maxX + pitch * (i + 1), false, +1, GridDimension.Text(s, e), IsHover(BeamDirectionType.Vertical, s, e)));
            for (int i = 0; i < v.Low.Count; i++)
                foreach (var (s, e) in v.Low[i].Spans)
                    dims.Add((SY(s), SY(e), minX - pitch * (i + 1), false, -1, GridDimension.Text(s, e), IsHover(BeamDirectionType.Vertical, s, e)));

            foreach (var d in dims.Where(d => !d.Hot))
                Dim(g, pen, brush, font, d.A, d.B, d.At, d.Horizontal, d.Outward, d.Text, gap, dot);

            // 強調する寸法は最後に描く（他の寸法に隠れない）。梁の芯から寸法線まで破線の引出線を引く
            if (hov is { } hv2 && dims.Any(d => d.Hot))
            {
                using var hotPen = new Pen(DimHoverColor, 2f * px);
                using var hotBrush = new SolidBrush(DimHoverColor);
                using var hotFont = new Font(Font.FontFamily, 13 * px, FontStyle.Bold, GraphicsUnit.Pixel);
                using var leader = new Pen(Color.FromArgb(170, DimHoverColor), px) { DashStyle = DashStyle.Dash };
                float beamAt = hv2.Dir == BeamDirectionType.Horizontal ? SY(hv2.CenterLine) : SX(hv2.CenterLine);
                foreach (var d in dims.Where(d => d.Hot))
                {
                    if (d.Horizontal)
                    {
                        g.DrawLine(leader, d.A, beamAt, d.A, d.At);
                        g.DrawLine(leader, d.B, beamAt, d.B, d.At);
                    }
                    else
                    {
                        g.DrawLine(leader, beamAt, d.A, d.At, d.A);
                        g.DrawLine(leader, beamAt, d.B, d.At, d.B);
                    }
                    Dim(g, hotPen, hotBrush, hotFont, d.A, d.B, d.At, d.Horizontal, d.Outward, d.Text, gap, dot * 1.3f);
                }
            }
            g.Restore(state);
        }

        private static RectangleF Box(ControlDraw d)
        {
            if (d.DrawPoints != null && d.DrawPoints.Count > 0)
            {
                float x1 = d.DrawPoints.Min(p => p.X), x2 = d.DrawPoints.Max(p => p.X);
                float y1 = d.DrawPoints.Min(p => p.Y), y2 = d.DrawPoints.Max(p => p.Y);
                return RectangleF.FromLTRB(x1, y1, x2, y2);
            }
            return d.DrawRectangleF;
        }

        /// <summary>寸法 1 つ（線・両端の点・外側の数字）。</summary>
        private static void Dim(Graphics g, Pen pen, Brush brush, Font font, float a, float b, float at, bool horizontalDim, int outward, string text, float gap, float dot)
        {
            float mid = (a + b) / 2;
            var size = g.MeasureString(text, font);
            if (horizontalDim)
            {
                g.DrawLine(pen, a, at, b, at);
                g.FillEllipse(brush, a - dot, at - dot, dot * 2, dot * 2);
                g.FillEllipse(brush, b - dot, at - dot, dot * 2, dot * 2);
                float ty = outward < 0 ? at - gap - size.Height : at + gap;
                g.DrawString(text, font, brush, mid - size.Width / 2, ty);
            }
            else
            {
                g.DrawLine(pen, at, a, at, b);
                g.FillEllipse(brush, at - dot, a - dot, dot * 2, dot * 2);
                g.FillEllipse(brush, at - dot, b - dot, dot * 2, dot * 2);
                // 縦の数字は 90° 回して（下から上へ読む）寸法線の外側に置く
                var st = g.Save();
                float cx = outward < 0 ? at - gap - size.Height / 2 : at + gap + size.Height / 2;
                g.TranslateTransform(cx, mid);
                g.RotateTransform(-90);
                g.DrawString(text, font, brush, -size.Width / 2, -size.Height / 2);
                g.Restore(st);
            }
        }
    }
}
