using System.Drawing;
using System.Drawing.Drawing2D;
using RGBControls.Classes;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月1日 jww 図面の縮図（ColorPreviewForm.PreviewPanel から独立させた）。
    /// 図面全体を灰色で描き、その上に線色ごとの強調（レイヤー）と、今注目している色（Active）を重ねる。
    ///   ・レイヤー：SetLayer(色, 表示色)。自動解析で採用済みの用途の色を用途の表示色で残す
    ///   ・Active  ：SetActive(色, 表示色)。試行中の候補などを太く強調する（Active がある間、レイヤーは淡く描く）
    ///   ・Highlight（旧 PreviewPanel 互換）：Active を赤で設定する
    /// 操作：ホイールで拡大縮小（カーソル位置を中心）、ドラッグで移動、ダブルクリックで全体表示。
    /// 図形はデータを持たない状態でも作れ、SetStats で後から渡せる（図面を読み終えた時点で表示を始める）。
    /// </summary>
    public class JwwPreviewControl : Panel
    {
        private JwwColorStats? _stats;
        private RectangleF _bounds;
        private Dictionary<int, List<int>> _linesByColor = new(), _solidsByColor = new(), _textsByColor = new();

        private readonly Dictionary<int, Color> _layers = new();
        private (int Color, Color Display)? _active;

        /// <summary>
        /// 2026年12月1日 線色とは別に重ねる図形（解析で識別した梁の矩形・柱・切断の三角形など。図面座標）。
        /// Closed なら閉じた多角形（Fill なら塗る）、そうでなければ折れ線。
        /// </summary>
        public sealed record OverlayItem(PointF[] Points, Color Color, bool Closed, bool Fill, float Width)
        {
            /// <summary>図形の中に書く文字（梁番号など）。画面上で収まる大きさのときだけ描く。</summary>
            public string? Label { get; init; }
        }

        private IReadOnlyList<OverlayItem>? _overlay;

        // ── 2026年12月1日 1 つずつ現れる表示（解析の各ステップで識別した梁などを順に強調する） ──
        //   _reveal[0.._revealCount) を「現れた」図形として、増えた分だけ画像に描き足す（数万個でも描き直さない）。
        //   _reveal[_revealBoldFrom.._revealCount) は今現れた図形として太く描く（毎回描く）。
        private IReadOnlyList<OverlayItem>? _reveal;
        private int _revealCount, _revealBoldFrom, _revealDrawn;
        private Bitmap? _revealBmp;

        /// <summary>順に現す図形を設定する（まだ 1 つも現れていない状態）。null で消す。</summary>
        public void SetReveal(IReadOnlyList<OverlayItem>? items)
        {
            _reveal = items;
            _revealCount = _revealBoldFrom = _revealDrawn = 0;
            _revealBmp?.Dispose();
            _revealBmp = null;
            Invalidate();
        }

        /// <summary>先頭から count 個を現す。boldFrom 以降（今回現れた分）は太く描く。</summary>
        public void RevealTo(int count, int boldFrom)
        {
            if (_reveal == null) return;
            _revealCount = Math.Clamp(count, 0, _reveal.Count);
            _revealBoldFrom = Math.Clamp(boldFrom, 0, _revealCount);
            Invalidate();
        }

        // ── 2026年12月1日 寸法（梁の芯芯。解析結果の画面と同じ並べ方：JwShowBeams.Dimensions） ──
        //   図（梁の範囲 _dimFigure）の外側に段ごとに並べる。線・文字の大きさは画面のピクセルで一定。

        private IReadOnlyList<JwShapeCommon.ColorInference.DimensionSpan>? _dims;
        private RectangleF _dimFigure;
        private (bool Horizontal, double A, double B)? _hotDim;
        private const int DimLayerPitch = 22;

        /// <summary>寸法を設定する（null で消す）。figure＝梁の範囲（図面座標）。寸法の段数に合わせて周りの余白を取る。</summary>
        public void SetDimensions(IReadOnlyList<JwShapeCommon.ColorInference.DimensionSpan>? dims, RectangleF figure)
        {
            _dims = dims is { Count: > 0 } ? dims : null;
            _dimFigure = figure;
            // 水平梁の寸法は上下、垂直梁の寸法は左右に並ぶので、余白は向きごとに段数で決める
            int Margin(bool horizontal) =>
                _dims?.Where(d => d.Horizontal == horizontal).Select(d => d.Layer + 1).DefaultIfEmpty(0).Max() is int n and > 0
                    ? n * DimLayerPitch + 26 : 0;
            var margin = (X: Margin(false), Y: Margin(true));
            if (margin != _extraMargin)
            {
                _extraMargin = margin;
                InvalidateView();
            }
            else Invalidate();
        }

        /// <summary>強調する寸法（指している梁の芯芯。同じ方向で起点・終点が同じ寸法）。</summary>
        public void SetHotDimension((bool Horizontal, double A, double B)? hot)
        {
            if (hot == _hotDim) return;
            _hotDim = hot;
            Invalidate();
        }

        /// <summary>寸法のための周りの余白（px。X＝左右それぞれ、Y＝上下それぞれ）。</summary>
        private (int X, int Y) _extraMargin;

        // ── 指している図形（マウスで指した梁・記録で指した要確認の梁など。毎回描く） ──
        private IReadOnlyList<OverlayItem>? _focus;

        public void SetFocus(IReadOnlyList<OverlayItem>? items)
        {
            if (ReferenceEquals(items, _focus)) return;
            _focus = items;
            Invalidate();
        }

        /// <summary>マウスの位置（図面座標。図面の外・データなしなら null）。</summary>
        public event EventHandler<PointF?>? WorldMouseMove;

        /// <summary>画面の 1 ピクセルが図面座標でいくつか（指す許容範囲に使う）。</summary>
        public float WorldPerPixel
        {
            get
            {
                using var m = MakeMatrix(_pan);
                return m == null ? 0 : 1f / Math.Max(1e-9f, Math.Abs(m.Elements[0]));
            }
        }

        private PointF? ToWorld(Point p)
        {
            using var m = MakeMatrix(_pan);
            if (m == null || !m.IsInvertible) return null;
            m.Invert();
            var pts = new[] { new PointF(p.X, p.Y) };
            m.TransformPoints(pts);
            return pts[0];
        }

        /// <summary>図形を重ねる（null で消す）。重ねている間、線色のレイヤーは淡く描く（どの線が識別されたかを見やすくする）。</summary>
        public void SetOverlay(IReadOnlyList<OverlayItem>? items)
        {
            if (ReferenceEquals(items, _overlay)) return;
            _overlay = items;
            InvalidateLayers();
        }

        public bool HasOverlay => _overlay is { Count: > 0 };

        private Bitmap? _base, _layerBmp;
        private float _zoom = 1;
        private PointF _pan;            // 画面座標での平行移動
        private PointF _basePan;        // _base を描いたときの _pan（ドラッグ中はずらして描く）
        private Point? _dragFrom;

        /// <summary>図形が無いときの表示。</summary>
        public string EmptyText { get; set; } = "表示できる図形がありません";

        public JwwPreviewControl() : this(null) { }

        public JwwPreviewControl(JwwColorStats? stats)
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            BorderStyle = BorderStyle.FixedSingle;
            ResizeRedraw = true;
            SetStyle(ControlStyles.Selectable, true); // ホイールを受け取るため
            if (stats != null) SetStats(stats);
        }

        public bool HasStats => _stats != null;

        public void SetStats(JwwColorStats stats)
        {
            _stats = stats;
            _bounds = RobustBounds(stats);
            _linesByColor = Index(stats.Lines.Select(l => l.Color));
            _solidsByColor = Index(stats.Solids.Select(s => s.Color));
            _textsByColor = Index(stats.Texts.Select(t => t.Color));
            _userMoved = false;
            ResetView();
        }

        /// <summary>利用者が拡大縮小・移動したか（したら FitTo(onlyIfUntouched) で勝手に動かさない）。</summary>
        private bool _userMoved;

        /// <summary>
        /// 2026年12月1日 表示範囲を r（図面座標）に合わせる（自動解析で梁が分かったら梁の範囲に寄せる）。
        /// onlyIfUntouched なら、利用者が拡大縮小・移動した後は何もしない。
        /// </summary>
        public void FitTo(RectangleF r, bool onlyIfUntouched = true)
        {
            if (_stats == null || r.Width <= 0 && r.Height <= 0) return;
            if (onlyIfUntouched && _userMoved) return;
            float mx = Math.Max(r.Width, r.Height) * 0.06f;
            _bounds = RectangleF.FromLTRB(r.Left - mx, r.Top - mx, r.Right + mx, r.Bottom + mx);
            ResetView();
        }

        /// <summary>
        /// 2026年12月1日 図形の範囲（端の 0.5% ずつを外れ値として除く）。図面の隅に離れた図形（基準点・凡例など）が
        /// 1 つあるだけで縮図が片隅に小さく描かれていたため。図形が少なければ全体。
        /// </summary>
        private static RectangleF RobustBounds(JwwColorStats stats)
        {
            var xs = new List<float>();
            var ys = new List<float>();
            void Add(PointF p)
            {
                if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsInfinity(p.X) || float.IsInfinity(p.Y)) return;
                xs.Add(p.X); ys.Add(p.Y);
            }
            foreach (var l in stats.Lines) { Add(l.A); Add(l.B); }
            foreach (var s in stats.Solids) foreach (var p in s.Points) Add(p);
            if (xs.Count < 400) return stats.Bounds();
            xs.Sort(); ys.Sort();
            int lo = (int)(xs.Count * 0.005), hi = xs.Count - 1 - lo;
            var r = RectangleF.FromLTRB(xs[lo], ys[lo], xs[hi], ys[hi]);
            return r.Width <= 0 && r.Height <= 0 ? stats.Bounds() : r;
        }

        private static Dictionary<int, List<int>> Index(IEnumerable<int> colors)
        {
            var d = new Dictionary<int, List<int>>();
            int i = 0;
            foreach (var c in colors)
            {
                if (!d.TryGetValue(c, out var list)) d[c] = list = new List<int>();
                list.Add(i++);
            }
            return d;
        }

        /// <summary>旧 PreviewPanel 互換：その色を赤で強調（int.MinValue で解除）。</summary>
        public int Highlight
        {
            get => _active?.Color ?? int.MinValue;
            set => SetActive(value, Color.Red);
        }

        /// <summary>今注目している色（int.MinValue・負の色で解除）。</summary>
        public void SetActive(int color, Color display)
        {
            var next = color < 0 ? ((int, Color)?)null : (color, display);
            if (next == _active) return;
            _active = next;
            InvalidateLayers();
        }

        public void ClearActive() => SetActive(int.MinValue, Color.Empty);

        /// <summary>色 color を display で強調し続ける（同じ色の既存レイヤーは置き換え）。</summary>
        public void SetLayer(int color, Color display)
        {
            if (color < 0) return;
            if (_layers.TryGetValue(color, out var cur) && cur == display) return;
            _layers[color] = display;
            InvalidateLayers();
        }

        public void RemoveLayer(int color)
        {
            if (_layers.Remove(color)) InvalidateLayers();
        }

        public void ClearLayers()
        {
            if (_layers.Count == 0) return;
            _layers.Clear();
            InvalidateLayers();
        }

        /// <summary>色 color の図形の数（線・ソリッド・文字）。</summary>
        public int CountOf(int color) =>
            (_linesByColor.GetValueOrDefault(color)?.Count ?? 0) + (_solidsByColor.GetValueOrDefault(color)?.Count ?? 0)
            + (_textsByColor.GetValueOrDefault(color)?.Count ?? 0);

        public void ResetView()
        {
            _zoom = 1;
            _pan = PointF.Empty;
            InvalidateView();
        }

        private void InvalidateLayers()
        {
            _layerBmp?.Dispose();
            _layerBmp = null;
            Invalidate();
        }

        private void InvalidateView()
        {
            _base?.Dispose();
            _base = null;
            _revealBmp?.Dispose(); // 現れた図形は次の描画で描き直す
            _revealBmp = null;
            InvalidateLayers();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            InvalidateView();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _base?.Dispose();
                _layerBmp?.Dispose();
                _revealBmp?.Dispose();
            }
            base.Dispose(disposing);
        }

        // ── 表示の変換 ──

        private Matrix? MakeMatrix(PointF pan)
        {
            if (_stats == null || _bounds.IsEmpty || ClientSize.Width < 20 || ClientSize.Height < 20) return null;
            float mx = Math.Min(12 + _extraMargin.X, ClientSize.Width / 4f), my = Math.Min(12 + _extraMargin.Y, ClientSize.Height / 4f);
            float w = Math.Max(_bounds.Width, 1e-3f), h = Math.Max(_bounds.Height, 1e-3f);
            float s = Math.Min((ClientSize.Width - 2 * mx) / w, (ClientSize.Height - 2 * my) / h);
            float ox = (ClientSize.Width - w * s) / 2, oy = (ClientSize.Height - h * s) / 2;
            // jww は Y 上向き → 画面は Y 下向き
            var m = new Matrix(s, 0, 0, -s, ox - _bounds.Left * s, oy + _bounds.Bottom * s);
            m.Scale(_zoom, _zoom, MatrixOrder.Append);
            m.Translate(pan.X, pan.Y, MatrixOrder.Append);
            return m;
        }

        private static PointF[] Tf(Matrix m, params PointF[] pts)
        {
            var copy = (PointF[])pts.Clone();
            m.TransformPoints(copy);
            return copy;
        }

        // ── 操作 ──

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_stats == null) return;
            float f = e.Delta > 0 ? 1.25f : 0.8f;
            float next = Math.Clamp(_zoom * f, 0.5f, 200f);
            f = next / _zoom;
            if (Math.Abs(f - 1) < 1e-4) return;
            _zoom = next;
            _userMoved = true;
            // カーソル位置の図形が動かないように：T' = m − f (m − T)
            _pan = new PointF(e.X - f * (e.X - _pan.X), e.Y - f * (e.Y - _pan.Y));
            InvalidateView();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (CanFocus) Focus(); // ホイールを受け取る
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            WorldMouseMove?.Invoke(this, null);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { _dragFrom = e.Location; Cursor = Cursors.SizeAll; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragFrom is not { } from)
            {
                WorldMouseMove?.Invoke(this, _stats == null ? null : ToWorld(e.Location));
                return;
            }
            _pan = new PointF(_pan.X + e.X - from.X, _pan.Y + e.Y - from.Y);
            _userMoved = true;
            _dragFrom = e.Location;
            Invalidate(); // ドラッグ中は描いてある画像をずらすだけ
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragFrom == null) return;
            _dragFrom = null;
            Cursor = Cursors.Default;
            InvalidateView();
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            ResetView();
        }

        // ── 描画 ──

        private void DrawColor(Graphics g, Matrix m, int color, Pen pen, Brush fill, float dot)
        {
            var stats = _stats!;
            if (_linesByColor.TryGetValue(color, out var lines))
                foreach (var i in lines)
                {
                    var l = stats.Lines[i];
                    var p = Tf(m, l.A, l.B);
                    g.DrawLine(pen, p[0], p[1]);
                }
            if (_solidsByColor.TryGetValue(color, out var solids))
                foreach (var i in solids)
                {
                    var so = stats.Solids[i];
                    if (so.Points.Length < 3) continue;
                    g.FillPolygon(fill, Tf(m, so.Points));
                }
            if (dot > 0 && _textsByColor.TryGetValue(color, out var texts))
                foreach (var i in texts)
                {
                    var p = Tf(m, stats.Texts[i].At)[0];
                    g.FillRectangle(fill, p.X - dot / 2, p.Y - dot / 2, dot, dot);
                }
        }

        private Bitmap RenderBase(Matrix m)
        {
            var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using var g = Graphics.FromImage(bmp);
            g.Clear(BackColor);
            using var pen = new Pen(Color.FromArgb(200, 200, 200), 1f);
            using var fill = new SolidBrush(Color.FromArgb(215, 215, 215));
            var stats = _stats!;
            foreach (var l in stats.Lines)
            {
                var p = Tf(m, l.A, l.B);
                g.DrawLine(pen, p[0], p[1]);
            }
            foreach (var so in stats.Solids)
            {
                if (so.Points.Length < 3) continue;
                g.FillPolygon(fill, Tf(m, so.Points));
            }
            return bmp;
        }

        private Bitmap RenderLayers(Matrix m)
        {
            var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Active がある間は採用済みの色を淡く（今の候補を目立たせる）。識別した図形を重ねるときはさらに淡く
            bool overlay = HasOverlay;
            int alpha = overlay ? 55 : _active == null ? 230 : 110;
            foreach (var (color, display) in _layers)
            {
                if (_active?.Color == color) continue;
                using var pen = new Pen(Color.FromArgb(alpha, display), overlay ? 1f : 1.4f);
                using var fill = new SolidBrush(Color.FromArgb(alpha, display));
                DrawColor(g, m, color, pen, fill, 3);
            }
            if (_active is { } a)
            {
                using var pen = new Pen(Color.FromArgb(overlay ? 150 : 255, a.Display), overlay ? 1.4f : 2.2f);
                using var fill = new SolidBrush(Color.FromArgb(overlay ? 150 : 235, a.Display));
                DrawColor(g, m, a.Color, pen, fill, 5);
            }
            if (overlay) DrawOverlay(g, m);
            return bmp;
        }

        private void DrawOverlay(Graphics g, Matrix m) => DrawItems(g, m, _overlay!, 0, 0, _overlay!.Count, false);

        private static readonly Font LabelFont = new("Yu Gothic UI", 8f);

        /// <summary>
        /// items[from..to) を描く。bold なら太く濃く（今現れた・指している図形）。
        /// 同じ色・太さのペンとブラシは使い回す（図形は数万個になる）。
        /// </summary>
        private static void DrawItems(Graphics g, Matrix m, IReadOnlyList<OverlayItem> items, float extraWidth, int from, int to, bool bold)
        {
            var pens = new Dictionary<(Color, float), Pen>();
            var brushes = new Dictionary<Color, SolidBrush>();
            try
            {
                for (int i = from; i < to; i++)
                {
                    var it = items[i];
                    if (it.Points.Length < 2) continue;
                    var p = Tf(m, it.Points);
                    var color = bold ? Color.FromArgb(255, it.Color) : it.Color;
                    if (it.Closed && it.Fill && p.Length >= 3)
                    {
                        var fc = Color.FromArgb(bold ? 120 : Math.Min(it.Color.A, (byte)90), it.Color);
                        if (!brushes.TryGetValue(fc, out var b)) brushes[fc] = b = new SolidBrush(fc);
                        g.FillPolygon(b, p);
                    }
                    float w = it.Width + extraWidth;
                    if (!pens.TryGetValue((color, w), out var pen)) pens[(color, w)] = pen = new Pen(color, w);
                    if (it.Closed && p.Length >= 3) g.DrawPolygon(pen, p);
                    else g.DrawLines(pen, p);
                    if (it.Label != null) DrawLabel(g, p, it.Label, bold);
                }
            }
            finally
            {
                foreach (var pen in pens.Values) pen.Dispose();
                foreach (var b in brushes.Values) b.Dispose();
            }
        }

        /// <summary>図形の中に文字を書く（収まらなければ書かない。縦長なら縦書き）。</summary>
        private static void DrawLabel(Graphics g, PointF[] p, string text, bool bold)
        {
            float x1 = p.Min(q => q.X), x2 = p.Max(q => q.X), y1 = p.Min(q => q.Y), y2 = p.Max(q => q.Y);
            float w = x2 - x1, h = y2 - y1;
            var size = g.MeasureString(text, LabelFont);
            bool horizontal = w >= h;
            float along = horizontal ? w : h, across = horizontal ? h : w;
            // 梁の幅が細いときは梁の横に書く（重なっても読めるよう白抜き）。長さが足りなければ書かない
            if (along < size.Width + 4 && !bold) return;
            var state = g.Save();
            try
            {
                g.TranslateTransform((x1 + x2) / 2, (y1 + y2) / 2);
                if (!horizontal) g.RotateTransform(-90);
                float ty = across >= size.Height ? -size.Height / 2f : -across / 2f - size.Height;
                var rect = new RectangleF(-size.Width / 2f, ty, size.Width, size.Height);
                using (var bg = new SolidBrush(Color.FromArgb(bold ? 235 : 190, Color.White)))
                    g.FillRectangle(bg, rect);
                // TextRenderer は Graphics の変換（平行移動・回転）を無視するので DrawString で書く
                using var fore = new SolidBrush(bold ? Color.Black : Color.FromArgb(60, 60, 60));
                g.DrawString(text, LabelFont, fore, rect.X, rect.Y);
            }
            finally { g.Restore(state); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_dragFrom != null && _base != null)
            {
                // ドラッグ中：描いてある画像をずらして見せる（離したら描き直す）
                float dx = _pan.X - _basePan.X, dy = _pan.Y - _basePan.Y;
                e.Graphics.DrawImageUnscaled(_base, (int)dx, (int)dy);
                if (_layerBmp != null) e.Graphics.DrawImageUnscaled(_layerBmp, (int)dx, (int)dy);
                if (_revealBmp != null) e.Graphics.DrawImageUnscaled(_revealBmp, (int)dx, (int)dy);
                return;
            }
            using var m = MakeMatrix(_pan);
            if (m == null)
            {
                TextRenderer.DrawText(e.Graphics, _stats == null ? EmptyText : "表示できる図形がありません", Font, ClientRectangle, Color.Gray,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            if (_base == null)
            {
                _base = RenderBase(m);
                _basePan = _pan;
            }
            e.Graphics.DrawImageUnscaled(_base, 0, 0);
            _layerBmp ??= RenderLayers(m);
            e.Graphics.DrawImageUnscaled(_layerBmp, 0, 0);

            if (_reveal != null)
            {
                // 現れた図形：増えた分だけ画像に描き足す
                if (_revealBmp == null)
                {
                    _revealBmp = new Bitmap(ClientSize.Width, ClientSize.Height);
                    _revealDrawn = 0;
                }
                if (_revealDrawn < _revealBoldFrom)
                {
                    using var g = Graphics.FromImage(_revealBmp);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    DrawItems(g, m, _reveal, 0, _revealDrawn, _revealBoldFrom, false);
                    _revealDrawn = _revealBoldFrom;
                }
                e.Graphics.DrawImageUnscaled(_revealBmp, 0, 0);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                // 今現れた図形は太く（次に進んだら画像に描き足される）
                DrawItems(e.Graphics, m, _reveal, 1.6f, _revealBoldFrom, _revealCount, true);
            }
            if (_focus is { Count: > 0 })
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                DrawItems(e.Graphics, m, _focus, 0, 0, _focus.Count, true);
            }
            if (_dims != null) DrawDimensions(e.Graphics, m);
        }

        private static readonly Color DimColor = Color.FromArgb(150, 150, 150);
        private static readonly Color DimHotColor = Color.FromArgb(30, 140, 230);

        private void DrawDimensions(Graphics g, Matrix m)
        {
            var c = Tf(m, new PointF(_dimFigure.Left, _dimFigure.Top), new PointF(_dimFigure.Right, _dimFigure.Bottom));
            float left = Math.Min(c[0].X, c[1].X), right = Math.Max(c[0].X, c[1].X);
            float top = Math.Min(c[0].Y, c[1].Y), bottom = Math.Max(c[0].Y, c[1].Y);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(DimColor, 1f);
            using var brush = new SolidBrush(DimColor);
            using var font = new Font(Font.FontFamily, 12, FontStyle.Regular, GraphicsUnit.Pixel);
            using var hotPen = new Pen(DimHotColor, 2f);
            using var hotBrush = new SolidBrush(DimHotColor);
            using var hotFont = new Font(Font.FontFamily, 13, FontStyle.Bold, GraphicsUnit.Pixel);
            double tol = Math.Max(1e-6, (_bounds.Width + _bounds.Height) * 1e-6);
            bool Hot(JwShapeCommon.ColorInference.DimensionSpan d) =>
                _hotDim is { } h && h.Horizontal == d.Horizontal && Math.Abs(h.A - d.A) <= tol && Math.Abs(h.B - d.B) <= tol;

            void One(JwShapeCommon.ColorInference.DimensionSpan d, bool hot)
            {
                float off = DimLayerPitch * (d.Layer + 1);
                if (d.Horizontal)
                {
                    float a = Tf(m, new PointF((float)d.A, 0))[0].X, b = Tf(m, new PointF((float)d.B, 0))[0].X;
                    // 図面の上（Y 大）＝画面の上
                    float at = d.High ? top - off : bottom + off;
                    Dim(g, hot ? hotPen : pen, hot ? hotBrush : brush, hot ? hotFont : font, a, b, at, true, d.High ? -1 : 1, d.Text);
                }
                else
                {
                    float a = Tf(m, new PointF(0, (float)d.A))[0].Y, b = Tf(m, new PointF(0, (float)d.B))[0].Y;
                    float at = d.High ? right + off : left - off;
                    Dim(g, hot ? hotPen : pen, hot ? hotBrush : brush, hot ? hotFont : font, a, b, at, false, d.High ? 1 : -1, d.Text);
                }
            }
            foreach (var d in _dims!) if (!Hot(d)) One(d, false);
            foreach (var d in _dims!) if (Hot(d)) One(d, true); // 強調する寸法は最後に（隠れない）
        }

        /// <summary>寸法 1 つ（線・両端の点・外側の数字）。JwShowBeams.Dim と同じ描き方。</summary>
        private static void Dim(Graphics g, Pen pen, Brush brush, Font font, float a, float b, float at, bool horizontal, int outward, string text)
        {
            const float gap = 3, dot = 2.5f;
            float mid = (a + b) / 2;
            var size = g.MeasureString(text, font);
            if (horizontal)
            {
                g.DrawLine(pen, a, at, b, at);
                g.FillEllipse(brush, a - dot, at - dot, dot * 2, dot * 2);
                g.FillEllipse(brush, b - dot, at - dot, dot * 2, dot * 2);
                if (Math.Abs(b - a) < size.Width * 0.6f) return; // 狭すぎて読めない数字は書かない
                g.DrawString(text, font, brush, mid - size.Width / 2, outward < 0 ? at - gap - size.Height : at + gap);
            }
            else
            {
                g.DrawLine(pen, at, a, at, b);
                g.FillEllipse(brush, at - dot, a - dot, dot * 2, dot * 2);
                g.FillEllipse(brush, at - dot, b - dot, dot * 2, dot * 2);
                if (Math.Abs(b - a) < size.Width * 0.6f) return;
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
