using System.Drawing.Drawing2D;
using JwServices;
using JwShapeCommon;
using JwShapeCommon.ColorInference;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月26日 保存中の図：この階の平面図を淡く出しておき、保存の進み具合に合わせて
    /// 梁 → 穴 → 柱・連結・切断・下階柱の順に色を付ける。表示だけで、解析結果にも保存内容にも触らない。
    /// 塗り終えた分は画像にためて、毎回描くのは増えた分と点滅だけにする（梁や穴が多くても重くならない）。
    /// </summary>
    internal sealed class SaveDrawingAnimation : Control
    {
        public static readonly Color BeamColor = Color.FromArgb(0x15, 0x65, 0xC0);
        public static readonly Color HoleColor = Color.FromArgb(0xE0, 0x6C, 0x1F);
        private static readonly Color OtherColor = Color.FromArgb(0x2E, 0x7D, 0x32);
        private static readonly Color BaseColor = Color.FromArgb(0xD5, 0xD9, 0xDE);

        /// <summary>段階ごとの図形と、塗った数。</summary>
        private sealed class Layer
        {
            public List<Action<Graphics, Color>> Items = new();
            public Color Color;
            public double Target, Shown; // 0～1
            public int Drawn;
        }

        private readonly Layer _beams = new() { Color = BeamColor };
        private readonly Layer _holes = new() { Color = HoleColor };
        private readonly Layer _others = new() { Color = OtherColor };
        private Layer[] Layers => new[] { _beams, _holes, _others };

        private RecognizedShapes? _shapes;
        private List<PointF> _holePoints = new();
        private RectangleF _bounds;
        private Bitmap? _image;
        private float _scale, _offsetX, _offsetY;
        private int _tick;

        public SaveDrawingAnimation()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        /// <summary>保存する階の図形を受け取る（CreateData の後に呼ぶ。座標だけを写す）。</summary>
        public void SetDrawing(JwFileHandle handle)
        {
            var s = RecognizedShapes.From(handle);
            var holes = handle._holeDatas.Where(h => h.Location != null).Select(h => new PointF((float)h.Location.X, (float)h.Location.Y)).ToList();
            var xs = s.Beams.Concat(s.Pillars).SelectMany(r => new[] { r.X1, r.X2 }).ToList();
            var ys = s.Beams.Concat(s.Pillars).SelectMany(r => new[] { r.Y1, r.Y2 }).ToList();
            if (xs.Count == 0) return;
            _bounds = RectangleF.FromLTRB((float)xs.Min(), (float)ys.Min(), (float)xs.Max(), (float)ys.Max());
            _shapes = s;
            _holePoints = holes;
            DropImage();
        }

        /// <summary>保存の進み具合。</summary>
        public void SetProgress(ImportProgress p)
        {
            double part = p.Total > 0 ? (double)p.Done / p.Total : 0;
            _beams.Target = Math.Max(_beams.Target, p.Step > ImportStep.Beams ? 1 : p.Step == ImportStep.Beams ? part : 0);
            _holes.Target = Math.Max(_holes.Target, p.Step > ImportStep.Holes ? 1 : p.Step == ImportStep.Holes ? part : 0);
            _others.Target = Math.Max(_others.Target, p.Step > ImportStep.Others ? 1 : p.Step == ImportStep.Others ? part : 0);
        }

        /// <summary>1 コマ進める。件数はまとめて届くことがあるので、少しずつ追いかける。</summary>
        public void Step()
        {
            if (_shapes == null) return;
            _tick++;
            foreach (var l in Layers)
                l.Shown = l.Target - l.Shown < 0.004 ? l.Target : l.Shown + (l.Target - l.Shown) * 0.3;
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            DropImage();
            base.OnSizeChanged(e);
        }

        private void DropImage()
        {
            _image?.Dispose();
            _image = null;
            Invalidate();
        }

        private PointF At(double x, double y) => new(_offsetX + (float)(x - _bounds.Left) * _scale, _offsetY + (float)(_bounds.Bottom - y) * _scale);

        private RectangleF At(ShapeRect r, float min)
        {
            var a = At(r.X1, r.Y2);
            var b = At(r.X2, r.Y1);
            float w = Math.Max(min, b.X - a.X), h = Math.Max(min, b.Y - a.Y);
            return new RectangleF((a.X + b.X - w) / 2, (a.Y + b.Y - h) / 2, w, h);
        }

        /// <summary>今の大きさに合わせて図形を作り直し、下絵を描く。</summary>
        private bool Prepare()
        {
            if (_image != null) return true;
            float k = DeviceDpi / 96f, margin = 16 * k;
            float w = ClientSize.Width - margin * 2, h = ClientSize.Height - margin * 2;
            if (_shapes is not { } s || w < 80 * k || h < 60 * k) return false;
            _scale = Math.Min(w / Math.Max(1e-3f, _bounds.Width), h / Math.Max(1e-3f, _bounds.Height));
            _offsetX = margin + (w - _bounds.Width * _scale) / 2;
            _offsetY = margin + (h - _bounds.Height * _scale) / 2;

            void Fill(Graphics g, Color c, RectangleF r) { using var b = new SolidBrush(c); g.FillRectangle(b, r); }
            void Line(Graphics g, Color c, float width, params PointF[] p) { using var pen = new Pen(c, width); g.DrawLines(pen, p); }

            foreach (var l in Layers) { l.Items.Clear(); l.Drawn = 0; }
            foreach (var r in s.Beams.Select(r => At(r, 2.5f * k))) _beams.Items.Add((g, c) => Fill(g, c, r));
            float d = Math.Clamp(BeamWidth(s) * _scale * 0.7f, 3f * k, 7f * k);
            foreach (var p in _holePoints.Select(p => At(p.X, p.Y)))
                _holes.Items.Add((g, c) =>
                {
                    using var b = new SolidBrush(c);
                    g.FillEllipse(b, p.X - d / 2, p.Y - d / 2, d, d);
                });
            foreach (var r in s.Pillars.Select(r => At(r, 5f * k))) _others.Items.Add((g, c) => Fill(g, c, r));
            foreach (var t in s.Cuttings.Select(t => t.Select(p => At(p.X, p.Y)).ToArray()))
                _others.Items.Add((g, c) => { using var b = new SolidBrush(c); g.FillPolygon(b, t); });
            foreach (var (a, b) in s.DownPillars.Concat(s.Lianjie))
            {
                PointF p = At(a.X, a.Y), q = At(b.X, b.Y);
                _others.Items.Add((g, c) => Line(g, c, 1.2f * k, p, q));
            }

            _image = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var baseG = Graphics.FromImage(_image);
            baseG.Clear(BackColor);
            baseG.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var l in new[] { _beams, _others }) // 穴は保存されたときに初めて出す
                foreach (var draw in l.Items) draw(baseG, BaseColor);
            return true;
        }

        private static float BeamWidth(RecognizedShapes s) =>
            s.Beams.Count == 0 ? 0 : (float)s.Beams.Select(r => Math.Min(r.X2 - r.X1, r.Y2 - r.Y1)).OrderBy(x => x).ElementAt(s.Beams.Count / 2);

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Prepare()) return;
            using (var g = Graphics.FromImage(_image!))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (var l in Layers)
                    for (int n = (int)Math.Round(l.Shown * l.Items.Count); l.Drawn < n; l.Drawn++) l.Items[l.Drawn](g, l.Color);
            }
            e.Graphics.DrawImage(_image!, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel); // 1:1（画像の DPI に影響されない）

            // 次に保存する図形を点滅させる（件数が進まない間も動いて見える）
            var now = Layers.FirstOrDefault(l => l.Drawn < l.Items.Count);
            if (now == null) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int alpha = (int)(130 + 110 * Math.Sin(_tick * 0.35));
            now.Items[now.Drawn](e.Graphics, Color.FromArgb(alpha, now.Color));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _image?.Dispose();
            base.Dispose(disposing);
        }
    }
}
