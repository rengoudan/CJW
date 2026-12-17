using System.Drawing.Drawing2D;
using JwwHelper;

namespace RGBJWMain.Controls
{
    /// <summary>
    /// 2026年12月17日 梁プレビューの寸法表示の配置（表示のみ。図のデータ DrawToJwwwSingle・JWW 出力は変更しない）。
    /// ・寸法値は寸法線の上・区間の中央に置き、隣と重なるものは上の段へずらして引出線で結ぶ。
    /// ・面（上・中・下）は縦横同じ縮尺のまま、面と面の間だけを必要な段数に応じて広げる（縦方向は区分線形の写像）。
    /// 表示する内容は BeamPreviewModel。斜めの梁はモデルが無いので、従来どおり図のデータを一様な縮尺で表示する。
    /// </summary>
    public partial class SingleBeamShow
    {
        private sealed class DimLabel
        {
            public string Text = "";
            public RectangleF Rect;
            /// <summary>段をずらしたときの引出線（寸法線の中央 → 文字の下）。ずらしていなければ null。</summary>
            public (PointF From, PointF To)? Leader;
            public Color Color = Color.White;
        }

        private sealed class PreviewLayout
        {
            public float Scale;
            /// <summary>図の Y（昇順）と画面の Y の対応。間は直線で補間する。</summary>
            public double[] ModelYs = Array.Empty<double>();
            public float[] ScreenYs = Array.Empty<float>();
            public float FontPx;
            public List<DimLabel> Labels = new();
        }

        private const float DimLineGap = 3f;      // 寸法線と文字の間（端点の丸の半径 2 より大きく）
        private const float DimRowPad = 3f;       // 一番上の段と次の線の間
        private const float DimLabelSpace = 4f;   // 同じ段の文字どうしの間隔

        private const float SidePad = 22f;        // 図の左右の余白（端の寸法値がはみ出す分）

        private static readonly Color CoreColor = Color.FromArgb(150, 225, 150);
        private static readonly Color GroupColor = Color.FromArgb(255, 200, 110);
        private static readonly Color GroupGuideColor = Color.FromArgb(120, 92, 45);
        private static readonly Color CoreGuideColor = Color.FromArgb(70, 125, 70);
        private static readonly Color HoleGuideColor = Color.FromArgb(75, 105, 115);

        private readonly BeamPreviewModel? _model;
        /// <summary>左端の見出し（面の名前・寸法の種類）の幅</summary>
        private float _gutter;
        private ToolTip? _holeTip;
        private string _holeTipText = "";

        /// <summary>2026年12月17日 梁の表示内容（BeamPreviewModel）から表示する。</summary>
        public SingleBeamShow(BeamPreviewModel model) : this(model.Holes.Cast<JwwData>().ToList(), model)
        {
        }

        private static string FaceLabel(BeamPreviewModel.Face f) => $"{f.Name}（CSV {f.CsvName}）{f.Columns.Count}列";

        private PreviewLayout? _layout;
        private (Size Size, int Dpi) _layoutKey;

        private PreviewLayout? GetLayout()
        {
            if ((_model == null && _sunpoulst == null) || Width <= 0 || Height <= 0) return null;
            double w = _maxx - _minx, h = _maxy - _miny;
            if (w <= 0 || h <= 0) return null;
            var key = (Size, DeviceDpi);
            if (_layout == null || _layoutKey != key)
            {
                _layout = _model != null ? BuildStackedLayout(_model) : BuildUniformLayout();
                _layoutKey = key;
            }
            return _layout;
        }

        private static double DimLength(JwwSunpou s) => Math.Abs(s.m_Sen.m_end_x - s.m_Sen.m_start_x);

        private static bool IsZeroDim(JwwSunpou s) =>
            s.m_Moji.m_string == "0" && DimLength(s) < 0.01 && Math.Abs(s.m_Sen.m_end_y - s.m_Sen.m_start_y) < 0.01;

        /// <summary>従来の表示：縦横とも一様な縮尺、文字は図の指定位置。</summary>
        private PreviewLayout BuildUniformLayout()
        {
            double w = _maxx - _minx, h = _maxy - _miny;
            float scale = (float)Math.Min(Width / w, Height / h);
            float top = Math.Max(0f, (float)((Height - h * scale) / 2));
            var l = new PreviewLayout
            {
                Scale = scale,
                ModelYs = new[] { _miny, _maxy },
                ScreenYs = new[] { top + (float)(h * scale), top },
                FontPx = 10f * DeviceDpi / 72f,
            };
            using var measure = new DimTextMeasure(l.FontPx);
            foreach (var s in _sunpoulst)
            {
                if (IsZeroDim(s)) continue;
                var pos = new PointF(ToScreenX(s.m_Moji.m_start_x, scale), MapY(l, s.m_Moji.m_start_y));
                l.Labels.Add(new DimLabel { Text = s.m_Moji.m_string, Rect = new RectangleF(pos, measure.Size(s.m_Moji.m_string)) });
            }
            return l;
        }

        /// <summary>寸法を段に分けて置く配置。</summary>
        private PreviewLayout BuildStackedLayout(BeamPreviewModel model)
        {
            // 縦の節点：図の下端・面の上下端・寸法線・図の上端
            var bands = model.Faces.Select(f => (f.Lo, f.Hi)).ToList();
            var ys = new[] { model.MinY, model.MaxY }
                .Concat(model.Faces.SelectMany(f => new[] { f.Lo, f.Hi }))
                .Concat(model.Rows.Select(r => r.Y))
                .Distinct().OrderBy(y => y).ToArray();

            using (var font = CreateCaptionFont())
                _gutter = model.Faces.Select(FaceLabel).Concat(model.Rows.Select(r => r.Label))
                    .Max(t => TextRenderer.MeasureText(t, font).Width) + 8;

            double bandSum = bands.Sum(b => b.Hi - b.Lo);
            float widthScale = (float)(Math.Max(50f, Width - _gutter - SidePad * 2) / (_maxx - _minx));
            // 面が大きくなりすぎないように（短い梁）
            float maxScale = Math.Min(widthScale, (float)(Height * 0.45 / bandSum));

            // 文字は大きい方を優先し、入らなければ縮尺を少し下げる → 文字を小さくする、の順に試す
            PreviewLayout last = null!;
            foreach (float pt in new[] { 10f, 9f, 8f, 7f })
            {
                float px = pt * DeviceDpi / 72f;
                using var measure = new DimTextMeasure(px);
                for (float k = 1f; k >= 0.7f; k -= 0.1f)
                {
                    last = TryStack(ys, bands, model.Rows, maxScale * k, px, measure, out bool fits);
                    if (fits) return last;
                }
            }
            return last; // 画面が低すぎる：面の間を詰めて表示する
        }

        private PreviewLayout TryStack(double[] ys, List<(double Lo, double Hi)> bands, List<BeamPreviewModel.Row> rows,
            float scale, float fontPx, DimTextMeasure measure, out bool fits)
        {
            float lineH = measure.LineHeight;
            var placed = rows.ToDictionary(r => r.Y, r => AssignLanes(r, scale, measure));

            // 節点の間ごとの高さ：最低限必要な高さ（need）と、図の縮尺どおりの高さ（natural）
            int n = ys.Length - 1;
            var need = new float[n];
            var natural = new float[n];
            var isBand = new bool[n];
            for (int i = 0; i < n; i++)
            {
                natural[i] = (float)((ys[i + 1] - ys[i]) * scale);
                isBand[i] = bands.Any(b => ys[i] >= b.Lo - 1e-6 && ys[i + 1] <= b.Hi + 1e-6);
                if (isBand[i]) need[i] = natural[i];
                else if (placed.TryGetValue(ys[i], out var labels)) // 下が寸法線：その上に文字の段が入る
                    need[i] = DimLineGap + (labels.Max(l => l.Lane) + 1) * lineH + DimRowPad;
                else need[i] = i == 0 ? 12f : 8f; // 下端は見出しの文字の下半分が入るように
            }

            float bandH = 0, gapNeed = 0, extra = 0;
            for (int i = 0; i < n; i++)
            {
                if (isBand[i]) { bandH += need[i]; continue; }
                gapNeed += need[i];
                extra += Math.Max(0f, natural[i] - need[i]);
            }
            float slack = Height - bandH - gapNeed;
            fits = slack >= 0;
            float grow = fits && extra > 0 ? Math.Min(1f, slack / extra) : 0f;
            float shrink = fits ? 1f : Math.Max(0.1f, (Height - bandH) / gapNeed);

            var heights = new float[n];
            for (int i = 0; i < n; i++)
                heights[i] = isBand[i] ? need[i] : need[i] * shrink + Math.Max(0f, natural[i] - need[i]) * grow;

            var screen = new float[ys.Length];
            screen[0] = Height - Math.Max(0f, (Height - heights.Sum()) / 2); // 上下中央
            for (int i = 0; i < n; i++) screen[i + 1] = screen[i] - heights[i];

            var layout = new PreviewLayout { Scale = scale, ModelYs = ys, ScreenYs = screen, FontPx = fontPx };
            foreach (var row in rows)
            {
                float lineY = MapY(layout, row.Y);
                foreach (var (text, rect, lane, midX) in placed[row.Y])
                {
                    float bottom = lineY - DimLineGap - lane * lineH;
                    layout.Labels.Add(new DimLabel
                    {
                        Text = text,
                        Rect = new RectangleF(rect.X, bottom - lineH, rect.Width, lineH),
                        Color = row.Kind switch
                        {
                            BeamPreviewModel.RowKind.Core => CoreColor,
                            BeamPreviewModel.RowKind.Group => GroupColor,
                            _ => Color.White,
                        },
                        Leader = lane == 0 ? null : (new PointF(midX, lineY), new PointF(midX, bottom)),
                    });
                }
            }
            return layout;
        }

        /// <summary>1 行の寸法値を段に割り当てる。区間に収まるものを先に下の段へ、残りは左から順に空いている一番下の段へ。</summary>
        private List<(string Text, RectangleF Rect, int Lane, float MidX)> AssignLanes(BeamPreviewModel.Row row, float scale, DimTextMeasure measure)
        {
            var result = new List<(string Text, RectangleF Rect, int Lane, float MidX)>();
            var items = row.Dims.Select(s =>
            {
                float mid = ToScreenX((s.X1 + s.X2) / 2, scale);
                var size = measure.Size(s.Text);
                float x = Math.Max(_gutter, Math.Min(Width - size.Width, mid - size.Width / 2));
                return (Text: s.Text, Rect: new RectangleF(x, 0, size.Width, size.Height), Mid: mid,
                        Inside: size.Width <= (s.X2 - s.X1) * scale);
            }).OrderByDescending(t => t.Inside).ThenBy(t => t.Mid);

            foreach (var t in items)
            {
                int lane = 0;
                while (result.Any(r => r.Lane == lane
                                       && t.Rect.Left < r.Rect.Right + DimLabelSpace && r.Rect.Left < t.Rect.Right + DimLabelSpace))
                    lane++;
                result.Add((t.Text, t.Rect, lane, t.Mid));
            }
            return result;
        }

        private static float MapY(PreviewLayout l, double y)
        {
            int i = 0;
            while (i < l.ModelYs.Length - 2 && y > l.ModelYs[i + 1]) i++;
            double d = l.ModelYs[i + 1] - l.ModelYs[i];
            double t = d > 0 ? (y - l.ModelYs[i]) / d : 0;
            return (float)(l.ScreenYs[i] + t * (l.ScreenYs[i + 1] - l.ScreenYs[i]));
        }

        private static double UnmapY(PreviewLayout l, float sy)
        {
            int i = 0;
            while (i < l.ScreenYs.Length - 2 && sy < l.ScreenYs[i + 1]) i++;
            double d = l.ScreenYs[i + 1] - l.ScreenYs[i];
            double t = d != 0 ? (sy - l.ScreenYs[i]) / d : 0;
            return l.ModelYs[i] + t * (l.ModelYs[i + 1] - l.ModelYs[i]);
        }

        private Font CreateCaptionFont() => new("Meiryo UI", 8.5f * DeviceDpi / 72f, FontStyle.Regular, GraphicsUnit.Pixel);

        /// <summary>面・補助線・寸法線・左の見出しを描く（穴と寸法値は呼び出し側で後から描く）。</summary>
        private void DrawModelFrame(Graphics g, BeamPreviewModel model, PreviewLayout layout)
        {
            float scale = layout.Scale;
            float X(double x) => ToScreenX(x, scale);
            float Y(double y) => MapY(layout, y);
            float left = X(0), right = X(model.BeamEndX);

            // 芯・穴組の線が穴の補助線の下になるように、芯から描く（RowKind の順）
            using (var corePen = new Pen(CoreGuideColor, 1) { DashStyle = DashStyle.DashDot })
            using (var groupPen = new Pen(GroupGuideColor, 1) { DashStyle = DashStyle.Dash })
            using (var guidePen = new Pen(HoleGuideColor, 1))
                foreach (var gd in model.Guides.OrderBy(t => t.Kind))
                    g.DrawLine(gd.Kind switch
                        {
                            BeamPreviewModel.RowKind.Core => corePen,
                            BeamPreviewModel.RowKind.Group => groupPen,
                            _ => guidePen,
                        }, X(gd.X), Y(gd.Y1), X(gd.X), Y(gd.Y2));

            using var edgePen = new Pen(Color.White, 1);
            using var hiddenPen = new Pen(Color.FromArgb(0, 130, 130), 1) { DashStyle = DashStyle.Dash };
            using var caption = CreateCaptionFont();
            void Caption(string text, float cy, Color color)
            {
                var size = TextRenderer.MeasureText(text, caption);
                TextRenderer.DrawText(g, text, caption, new Point(4, (int)Math.Round(cy - size.Height / 2f)), color);
            }

            foreach (var f in model.Faces)
            {
                foreach (var hy in f.HiddenYs) g.DrawLine(hiddenPen, left, Y(hy), right, Y(hy));
                g.DrawRectangle(edgePen, left, Y(f.Hi), right - left, Y(f.Lo) - Y(f.Hi));
                Caption(FaceLabel(f), Y(f.Center), Color.White);
            }

            foreach (var row in model.Rows)
            {
                var color = row.Kind switch
                {
                    BeamPreviewModel.RowKind.Core => CoreColor,
                    BeamPreviewModel.RowKind.Group => GroupColor,
                    BeamPreviewModel.RowKind.Hole => Color.Cyan,
                    _ => Color.White,
                };
                using var pen = new Pen(color, 1);
                using var dot = new SolidBrush(color);
                float y = Y(row.Y);
                foreach (var d in row.Dims)
                {
                    g.DrawLine(pen, X(d.X1), y, X(d.X2), y);
                    g.FillEllipse(dot, X(d.X1) - 2, y - 2, 4, 4);
                    g.FillEllipse(dot, X(d.X2) - 2, y - 2, 4, 4);
                }
                if (row.Label.Length > 0) Caption(row.Label, y, color);
            }
        }

        /// <summary>穴の列にマウスを合わせると、CSV の X 座標などを出す（穴の位置決め中は出さない）。</summary>
        private void UpdateHoleTip(Point p)
        {
            string text = "";
            if (_model != null && !IsPlacingHole && GetLayout() is { } layout)
            {
                foreach (var f in _model.Faces)
                {
                    if (p.Y < MapY(layout, f.Hi) || p.Y > MapY(layout, f.Lo) || f.Columns.Count == 0) continue;
                    var c = f.Columns.MinBy(t => Math.Abs(ToScreenX(t.X, layout.Scale) - p.X))!;
                    if (Math.Abs(ToScreenX(c.X, layout.Scale) - p.X) > Math.Max(5f, 0.1f * layout.Scale)) break;
                    var prev = f.Columns.Where(t => t.CsvX < c.CsvX - 0.05).Select(t => (double?)t.CsvX).Max();
                    text = $"{f.Name}（CSV {f.CsvName}）\n先端から {BeamPreviewModel.Mm(c.CsvX)} mm（CSV の X）\n"
                         + (prev is double v ? $"前の列から {BeamPreviewModel.Mm(c.CsvX - v)} mm\n" : "")
                         + $"対の間隔 {BeamPreviewModel.Mm(c.PairPitch)} mm";
                    break;
                }
            }
            if (text == _holeTipText) return;
            _holeTipText = text;
            if (text.Length == 0) { _holeTip?.Hide(this); return; }
            _holeTip ??= new ToolTip();
            _holeTip.Show(text, this, p.X + 16, p.Y + 16);
        }

        /// <summary>寸法値を描く（引出線 → 背景つきの文字の順。補助線と重なっても読めるように背景を塗る）。</summary>
        private void DrawDimLabels(Graphics g, PreviewLayout layout)
        {
            using (var leaderPen = new Pen(Color.Gray, 1) { DashStyle = DashStyle.Dot })
                foreach (var l in layout.Labels)
                    if (l.Leader is { } leader) g.DrawLine(leaderPen, leader.From, leader.To);

            using var font = DimTextMeasure.CreateFont(layout.FontPx);
            float fontHeight = font.GetHeight(g);
            using var back = new SolidBrush(BackColor);
            foreach (var l in layout.Labels)
            {
                g.FillRectangle(back, l.Rect);
                using var brush = new SolidBrush(l.Color);
                // 数字の上下の余白の分だけ上へずらし、枠の中央に置く
                g.DrawString(l.Text, font, brush, l.Rect.X, l.Rect.Y - (fontHeight - l.Rect.Height) / 2, StringFormat.GenericTypographic);
            }
        }

        /// <summary>寸法値の大きさを測る（Graphics の無い所＝マウス処理からも使うので、画素単位のフォントで測る）。</summary>
        private sealed class DimTextMeasure : IDisposable
        {
            private readonly Bitmap _bmp = new(1, 1);
            private readonly Graphics _g;
            private readonly Font _font;

            public DimTextMeasure(float fontPx)
            {
                _g = Graphics.FromImage(_bmp);
                _font = CreateFont(fontPx);
                LineHeight = (float)Math.Ceiling(fontPx * 0.9f); // 数字だけなので、上下の余白（アクセント・ディセンダ）を除いた高さ
            }

            public float LineHeight { get; }

            public static Font CreateFont(float px) => new(FontFamily.GenericMonospace, px, FontStyle.Bold, GraphicsUnit.Pixel);

            public SizeF Size(string text)
            {
                var s = _g.MeasureString(text, _font, PointF.Empty, StringFormat.GenericTypographic);
                return new SizeF((float)Math.Ceiling(s.Width) + 1, LineHeight);
            }

            public void Dispose()
            {
                _font.Dispose();
                _g.Dispose();
                _bmp.Dispose();
            }
        }
    }
}
