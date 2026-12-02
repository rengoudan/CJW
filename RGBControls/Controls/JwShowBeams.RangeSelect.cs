using System.Drawing;
using System.Drawing.Drawing2D;
using JwCore;
using JwShapeCommon;

namespace RGBJWMain.Controls
{
    /// <summary>
    /// 2026年12月2日 範囲選択：工区は図面の一定の範囲ごとに決まるので、範囲で梁をまとめて選ぶ。
    /// ・RangeSelectMode のとき、左ドラッグ＝矩形で選択（図の移動はしない。ホイールの拡大縮小は使える）
    /// ・梁の中心点が矩形の中にあれば選択。Shift＝追加、Ctrl＝選択から外す、修飾キーなし＝置き換え
    /// ・Shift＋クリック＝その梁 1 本を選択に追加／選択から外す（切り替え）
    /// ・Enter＝RangeSelectConfirmed（工区の設定は上位の画面で行う）、Esc＝選択解除（選択が無ければモード終了）
    /// ・このモードではクリックで梁画面を開かない
    /// </summary>
    public partial class JwShowBeams
    {
        private bool _rangeMode;
        private bool _rangeDragging;
        private Point _rangeStart, _rangeEnd;
        private readonly HashSet<JwBeam> _rangeSelected = new();

        /// <summary>範囲選択で選んだ梁を Enter で確定した。</summary>
        public event EventHandler<IReadOnlyList<JwBeam>>? RangeSelectConfirmed;

        /// <summary>範囲選択モードの切り替え（Esc で終了したときなど、ツールバーのボタンを合わせる）。</summary>
        public event EventHandler? RangeSelectModeChanged;

        /// <summary>範囲選択で選んだ梁が変わった。</summary>
        public event EventHandler? RangeSelectionChanged;

        /// <summary>範囲選択モード。オフにすると選択も消す。</summary>
        public bool RangeSelectMode
        {
            get => _rangeMode;
            set
            {
                if (_rangeMode == value) return;
                _rangeMode = value;
                _rangeDragging = false;
                if (!value) ClearRangeSelection();
                Cursor = value ? Cursors.Cross : Cursors.Default;
                if (value) Focus(); // Enter / Esc を受けるため
                Invalidate();
                RangeSelectModeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>範囲選択で選んでいる梁（今の図にあるものだけ、梁番号順）。</summary>
        public IReadOnlyList<JwBeam> RangeSelectedBeams =>
            _rangeSelected.Where(BeamOnCanvas).OrderBy(b => b.BeamCode, StringComparer.Ordinal).ToList();

        public void ClearRangeSelection()
        {
            if (_rangeSelected.Count == 0) return;
            _rangeSelected.Clear();
            Invalidate();
            RangeSelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private bool BeamOnCanvas(JwBeam b) =>
            _bounds != null && _bounds.Any(d => d.ShapeType == DrawShapeType.Beam && ReferenceEquals(d.JwSquareBase, b));

        // ───────── マウス・キー（JwShowBeams.Interaction.cs から呼ぶ） ─────────

        /// <summary>左ボタンを押した。範囲選択モードなら矩形の開始として処理し true。</summary>
        private bool RangeMouseDown(MouseEventArgs e)
        {
            if (!_rangeMode || e.Button != MouseButtons.Left) return false;
            if (!_showBeams || _bounds == null) return true; // 梁を表示していないときは選ばない
            _rangeDragging = true;
            _rangeStart = _rangeEnd = e.Location;
            return true;
        }

        private bool RangeMouseMove(MouseEventArgs e)
        {
            if (!_rangeDragging) return false;
            _rangeEnd = e.Location;
            Invalidate();
            return true;
        }

        private bool RangeMouseUp(MouseEventArgs e)
        {
            if (!_rangeDragging || e.Button != MouseButtons.Left) return false;
            _rangeDragging = false;
            _rangeEnd = e.Location;
            var sr = ScreenRect(_rangeStart, _rangeEnd);
            if (sr.Width > DragThreshold || sr.Height > DragThreshold) ApplyRange(sr, ModifierKeys);
            // 2026年12月2日 小さすぎる矩形はクリック扱い：Shift＋クリックでその梁を選択に追加／選択から外す
            else if ((ModifierKeys & Keys.Shift) == Keys.Shift) ToggleBeamAt(e.Location);
            Invalidate();
            return true;
        }

        /// <summary>クリックした位置の梁を、選択に入っていれば外し、入っていなければ追加する。</summary>
        private void ToggleBeamAt(Point p)
        {
            if (HitBeam(p)?.JwSquareBase is not JwBeam b) return;
            if (!_rangeSelected.Remove(b)) _rangeSelected.Add(b);
            RangeSelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Enter / Esc を KeyDown で受ける（フォームの既定ボタンに取られないように）。</summary>
        protected override bool IsInputKey(Keys keyData)
        {
            if (_rangeMode && (keyData == Keys.Enter || keyData == Keys.Escape)) return true;
            return base.IsInputKey(keyData);
        }

        /// <summary>範囲選択モードのキー。処理したら true。</summary>
        private bool RangeKeyDown(KeyEventArgs e)
        {
            if (!_rangeMode) return false;
            if (e.KeyCode == Keys.Enter)
            {
                var list = RangeSelectedBeams;
                if (list.Count > 0) RangeSelectConfirmed?.Invoke(this, list);
                return true;
            }
            if (e.KeyCode == Keys.Escape)
            {
                if (_rangeDragging) { _rangeDragging = false; Invalidate(); }
                else if (_rangeSelected.Count > 0) ClearRangeSelection();
                else RangeSelectMode = false;
                return true;
            }
            return false;
        }

        private static Rectangle ScreenRect(Point a, Point b) =>
            Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

        /// <summary>画面の矩形を図の座標にして、中心点が入る梁を選ぶ。</summary>
        private void ApplyRange(Rectangle sr, Keys mods)
        {
            if (_bounds == null) return;
            var lr = RectangleF.FromLTRB((sr.Left - origin.X) / scale, (sr.Top - origin.Y) / scale,
                                         (sr.Right - origin.X) / scale, (sr.Bottom - origin.Y) / scale);
            var hits = _bounds.Where(d => d.ShapeType == DrawShapeType.Beam && d.JwSquareBase is JwBeam)
                              .Where(d => { var r = Box(d); return lr.Contains(r.Left + r.Width / 2, r.Top + r.Height / 2); })
                              .Select(d => (JwBeam)d.JwSquareBase)
                              .Distinct()
                              .ToList();
            if ((mods & Keys.Control) == Keys.Control)
            {
                foreach (var b in hits) _rangeSelected.Remove(b);
            }
            else
            {
                if ((mods & Keys.Shift) != Keys.Shift) _rangeSelected.Clear();
                foreach (var b in hits) _rangeSelected.Add(b);
            }
            RangeSelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        // ───────── 描画 ─────────

        private static readonly Color RangeColor = Color.FromArgb(0, 230, 160);

        /// <summary>選択中の梁の強調（図の座標系）。</summary>
        private void DrawRangeSelectedBeams(Graphics g)
        {
            if (_rangeSelected.Count == 0 || _bounds == null) return;
            float px = 1f / Math.Max(scale, 0.01f);
            using var fill = new SolidBrush(Color.FromArgb(90, RangeColor));
            using var pen = new Pen(RangeColor, 2.5f * px);
            foreach (var d in _bounds)
            {
                if (d.ShapeType != DrawShapeType.Beam || d.JwSquareBase is not JwBeam b || !_rangeSelected.Contains(b)) continue;
                if (d.DrawPoints?.Count > 2)
                {
                    var pts = d.DrawPoints.ToArray();
                    g.FillPolygon(fill, pts);
                    g.DrawPolygon(pen, pts);
                }
                else
                {
                    var r = Box(d);
                    g.FillRectangle(fill, r);
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
            }
        }

        /// <summary>ドラッグ中の矩形と操作の案内（画面座標）。</summary>
        private void DrawRangeScreen(Graphics g)
        {
            if (!_rangeMode) return;
            if (_rangeDragging)
            {
                var sr = ScreenRect(_rangeStart, _rangeEnd);
                using var fill = new SolidBrush(Color.FromArgb(40, RangeColor));
                using var pen = new Pen(RangeColor, 1.5f) { DashStyle = DashStyle.Dash };
                g.FillRectangle(fill, sr);
                g.DrawRectangle(pen, sr);
            }
            int n = RangeSelectedBeams.Count;
            string text = n > 0
                ? $"範囲選択　選択中 {n} 本　Enter：工区設定　Esc：解除　ドラッグ＋Shift：追加／Ctrl：除外　Shift＋クリック：1 本切替"
                : "範囲選択　ドラッグで範囲を囲む（梁の中心が入れば選択）　Shift＋クリック：1 本追加　Esc：終了";
            using var font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            var size = g.MeasureString(text, font);
            var box = new RectangleF(10, 10, size.Width + 16, size.Height + 8);
            using (var bg = new SolidBrush(Color.FromArgb(220, 25, 25, 25))) g.FillRectangle(bg, box);
            using (var border = new Pen(RangeColor, 1.5f)) g.DrawRectangle(border, box.X, box.Y, box.Width, box.Height);
            using (var brush = new SolidBrush(RangeColor)) g.DrawString(text, font, brush, box.X + 8, box.Y + 4);
        }
    }
}
