using System.Drawing.Drawing2D;

namespace RGBJWMain.Controls
{
    /// <summary>
    /// 2026年12月4日 梁プレビュー上で追加する穴の位置を決める。
    /// マウスがプレビューに入ると、中（ウェブ）の中心線にカーソルを固定し（Cursor.Clip）、X 方向にだけ動かせる。
    /// 始芯（StartCenter）・終芯（EndCenter）からの距離を mm で表示し、クリックで確定、右クリック／Esc で取消。
    /// 座標はすべて図（DrawToJwwwSingle）の座標。表示は 1mm 単位に丸める。
    /// 1 画素が数 mm に当たるため、マウスでは 1mm に合わせられない。←→・ホイールで 1mm ずつ、数字入力で距離を直接指定できる。
    /// </summary>
    public partial class SingleBeamShow
    {
        public sealed class HolePlacementSpec
        {
            /// <summary>穴（4 穴なら中心）を置ける範囲</summary>
            public double MinX, MaxX;
            public double StartCenterX, EndCenterX;
            /// <summary>カーソルを固定する中心線（中＝ウェブ）の Y</summary>
            public double LineY;
            /// <summary>穴を描く面の中心線の Y（上・中・下のうち選んだ面）</summary>
            public double[] FaceYs = Array.Empty<double>();
            /// <summary>中心からの列の位置（2 穴：0、4 穴：±28mm）</summary>
            public double[] ColumnOffsets = { 0 };
            /// <summary>上下の穴の半間距（28mm）</summary>
            public double HalfSpacing;
            public double Radius;
            /// <summary>図の 1 単位あたりの mm（JwScale）</summary>
            public double MmPerUnit = 100;
            /// <summary>選んだ面（上・中・下）ごとの既存の穴。手前（始芯側）の穴組の中心・穴との間隔を表示する。</summary>
            public FaceHoles[] ExistingHoles = Array.Empty<FaceHoles>();
            /// <summary>調整中の穴の元の中心 X（図の座標）。新規追加のときは null。</summary>
            public double? OriginalX;
        }

        /// <summary>1 つの面の既存の穴組の中心と穴の列（先端からの mm。調整中の穴は含まない）。</summary>
        public sealed record FaceHoles(string FaceName, double[] GroupCenters, double[] Columns);

        /// <summary>調整できる穴（手動追加の穴）の当たり判定。座標は図の座標、MinX～MaxY は円の外接範囲。</summary>
        public sealed class ManualHoleTarget
        {
            public string HoleId = "";
            public double CenterX;
            public double MinX, MaxX, MinY, MaxY;
        }

        /// <summary>配置モードでないとき、クリックされた手動追加の穴を調整対象として通知する。</summary>
        public List<ManualHoleTarget> ManualHoleTargets { get; set; } = new();
        /// <summary>左クリック：位置を調整（穴の Id）。</summary>
        public event EventHandler<string>? ManualHolePicked;
        /// <summary>右クリック：種類の変更・削除などのメニュー（穴の Id）。</summary>
        public event EventHandler<string>? ManualHoleMenuRequested;

        private HolePlacementSpec? _placement;
        private double? _hoverX;
        private bool _clipped;
        private Form? _hookedForm;

        /// <summary>配置を確定した（図の X）。</summary>
        public event EventHandler<double>? HolePlaced;
        public event EventHandler? HolePlacementCanceled;

        public bool IsPlacingHole => _placement != null;

        public void BeginHolePlacement(HolePlacementSpec spec)
        {
            _placement = spec;
            _hoverX = null;
            _lastMouseX = null;
            _typed = "";
            _notice = null;
            DoubleBuffered = true;
            SetStyle(ControlStyles.Selectable, true); // キー・ホイールを受けるため
            Cursor = Cursors.Cross;
            HookForm();
            Focus();
            Invalidate();
        }

        public void CancelHolePlacement()
        {
            if (_placement == null) return;
            EndPlacement();
            HolePlacementCanceled?.Invoke(this, EventArgs.Empty);
        }

        private void EndPlacement()
        {
            _placement = null;
            _hoverX = null;
            _lastMouseX = null;
            _typed = "";
            _notice = null;
            ReleaseClip();
            Cursor = Cursors.Default;
            Invalidate();
        }

        private void HookForm()
        {
            var f = FindForm();
            if (f == null || ReferenceEquals(f, _hookedForm)) return;
            if (_hookedForm != null) _hookedForm.Deactivate -= OnFormDeactivate;
            _hookedForm = f;
            f.Deactivate += OnFormDeactivate;
        }

        // 他のウィンドウへ移ったらカーソルの固定は外す（配置モードは続ける）
        private void OnFormDeactivate(object? sender, EventArgs e) => ReleaseClip();

        private bool TryGetTransform(out float scale)
        {
            scale = GetLayout()?.Scale ?? 0; // 描画と同じ配置（SingleBeamShow.DimLayout.cs）
            return scale > 0;
        }

        // 2026年12月7日 図をコントロールの中央に置くための余白（図の範囲 × scale が収まらない方向は 0）
        // 寸法を段に分けた表示では、左に見出しの幅、左右に寸法値の余白を取る
        private float OffsetX(float scale)
        {
            float pad = _model != null ? SidePad : 0f;
            return _gutter + pad + Math.Max(0f, (float)((Width - _gutter - pad * 2 - (_maxx - _minx) * scale) / 2));
        }

        private float ToScreenX(double x, float scale) => (float)((x - _minx) * scale) + OffsetX(scale);
        private float ToScreenY(double y, float scale) => GetLayout() is { } l ? MapY(l, y) : 0f; // 縦は面の間だけ伸縮する
        // ToScreenX / ToScreenY の逆変換（画面 → 図の座標）
        private double ToModelX(float sx, float scale) => (sx - OffsetX(scale)) / scale + _minx;
        private double ToModelY(float sy, float scale) => GetLayout() is { } l ? UnmapY(l, sy) : 0d;

        private double SnapX(double x)
        {
            var p = _placement!;
            double mm = Math.Round((x - p.StartCenterX) * p.MmPerUnit);
            x = p.StartCenterX + mm / p.MmPerUnit;
            return Math.Min(p.MaxX, Math.Max(p.MinX, x));
        }

        private void ApplyClip(float scale)
        {
            var p = _placement!;
            int left = (int)Math.Ceiling(ToScreenX(p.MinX, scale));
            int right = (int)Math.Floor(ToScreenX(p.MaxX, scale));
            int y = (int)Math.Round(ToScreenY(p.LineY, scale));
            left = Math.Max(0, left); right = Math.Min(Width - 1, right);
            if (right < left) right = left;
            var r = RectangleToScreen(new Rectangle(left, y, right - left + 1, 1));
            System.Windows.Forms.Cursor.Clip = r;
            _clipped = true;
        }

        private void ReleaseClip()
        {
            if (!_clipped) return;
            System.Windows.Forms.Cursor.Clip = Rectangle.Empty;
            _clipped = false;
        }

        // 2026年12月4日 1 画素が数 mm になるので、マウスは大まかな位置だけ。微調整はキー・ホイール・数値入力で行う。
        // マウスが実際に動いた（画素が変わった）ときだけマウス位置で上書きする（キーで調整した値をクリック時のぶれで失わない）。
        private int? _lastMouseX;
        private string _typed = "";
        private string? _notice;

        protected override bool IsInputKey(Keys keyData)
        {
            if (_placement != null)
            {
                switch (keyData & Keys.KeyCode)
                {
                    case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Enter: case Keys.Escape:
                        return true;
                }
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            UpdateHoleTip(e.Location);
            if (_placement == null || !TryGetTransform(out var scale)) return;
            if (!_clipped && (_hookedForm == null || _hookedForm.ContainsFocus)) ApplyClip(scale);
            if (_lastMouseX == e.X && _hoverX != null) return;
            _lastMouseX = e.X;
            _hoverX = SnapX(ToModelX(e.X, scale));
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_placement == null) return;
            int step = (ModifierKeys & Keys.Control) != 0 ? 10 : 1;
            NudgeMm(e.Delta > 0 ? step : -step);
        }

        /// <summary>今の位置から mm 単位で動かす（範囲外は端で止める）。</summary>
        private void NudgeMm(double mm)
        {
            var p = _placement!;
            double cur = _hoverX ?? (p.MinX + p.MaxX) / 2;
            double fromStart = Math.Round((cur - p.StartCenterX) * p.MmPerUnit) + mm;
            MoveToMm(fromStart);
        }

        /// <summary>始芯からの距離（mm）の位置へ動かす。</summary>
        private void MoveToMm(double fromStartMm)
        {
            var p = _placement!;
            double x = p.StartCenterX + fromStartMm / p.MmPerUnit;
            double clamped = Math.Min(p.MaxX, Math.Max(p.MinX, x));
            _notice = clamped != x
                ? $"範囲外のため端に合わせました（始芯から {Math.Ceiling((p.MinX - p.StartCenterX) * p.MmPerUnit):0}～{Math.Floor((p.MaxX - p.StartCenterX) * p.MmPerUnit):0} mm）"
                : null;
            _hoverX = SnapX(clamped);
            // カーソルも印の位置へ（このとき来るマウス移動で値を上書きしないよう、画素を記録しておく）
            if (_clipped && TryGetTransform(out var scale))
            {
                int px = (int)Math.Round(ToScreenX(_hoverX.Value, scale));
                _lastMouseX = px;
                System.Windows.Forms.Cursor.Position = PointToScreen(new Point(px, (int)Math.Round(ToScreenY(p.LineY, scale))));
            }
            Invalidate();
        }

        private void ConfirmPlacement()
        {
            if (_hoverX is not double x) return;
            EndPlacement();
            HolePlaced?.Invoke(this, x);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            UpdateHoleTip(new Point(-1, -1));
            if (_placement == null || _clipped) return;
            _hoverX = null;
            Invalidate();
        }

        /// <summary>配置モードでないとき、手動追加の穴の上で左クリック（位置調整）／右クリック（メニュー）を通知する。</summary>
        private void PickManualHole(MouseEventArgs e)
        {
            if ((e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) || ManualHoleTargets.Count == 0 || !TryGetTransform(out var scale)) return;
            double x = ToModelX(e.X, scale);
            double y = ToModelY(e.Y, scale);
            var hit = ManualHoleTargets
                .Where(t => x >= t.MinX && x <= t.MaxX && y >= t.MinY && y <= t.MaxY)
                .OrderBy(t => Math.Abs(t.CenterX - x))
                .FirstOrDefault();
            if (hit == null) return;
            if (e.Button == MouseButtons.Left) ManualHolePicked?.Invoke(this, hit.HoleId);
            else ManualHoleMenuRequested?.Invoke(this, hit.HoleId);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_placement == null) { PickManualHole(e); return; }
            if (e.Button == MouseButtons.Right) { CancelHolePlacement(); return; }
            if (e.Button != MouseButtons.Left || !TryGetTransform(out var scale)) return;
            Focus();
            _hoverX ??= SnapX(ToModelX(e.X, scale));
            ConfirmPlacement();
        }

        /// <summary>
        /// ←→：1mm（Shift で 10mm）、↑↓：10mm（Shift で 100mm）、数字＋Enter：始芯からの距離を指定、
        /// Enter：確定、Esc：入力中の数字を消す／取消。
        /// </summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_placement == null) return;
            bool shift = e.Shift;
            switch (e.KeyCode)
            {
                case Keys.Left: NudgeMm(shift ? -10 : -1); break;
                case Keys.Right: NudgeMm(shift ? 10 : 1); break;
                case Keys.Down: NudgeMm(shift ? -100 : -10); break;
                case Keys.Up: NudgeMm(shift ? 100 : 10); break;
                case Keys.Enter:
                    if (_typed.Length > 0)
                    {
                        if (double.TryParse(_typed, out var mm)) MoveToMm(Math.Round(mm));
                        _typed = "";
                        Invalidate();
                    }
                    else ConfirmPlacement();
                    break;
                case Keys.Escape:
                    if (_typed.Length > 0) { _typed = ""; Invalidate(); }
                    else CancelHolePlacement();
                    break;
                case Keys.Back:
                    if (_typed.Length > 0) { _typed = _typed[..^1]; Invalidate(); }
                    break;
                default:
                    char? c = e.KeyCode switch
                    {
                        >= Keys.D0 and <= Keys.D9 when !shift => (char)('0' + (e.KeyCode - Keys.D0)),
                        >= Keys.NumPad0 and <= Keys.NumPad9 => (char)('0' + (e.KeyCode - Keys.NumPad0)),
                        _ => null,
                    };
                    if (c == null || _typed.Length >= 6) return;
                    _typed += c;
                    Invalidate();
                    break;
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate(); // 大きさが変わると縮尺・中央の位置が変わるので全体を描き直す
            if (_clipped && TryGetTransform(out var scale)) ApplyClip(scale); // 中心線の画面位置が変わる
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) ReleaseClip();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseClip();
            _holeTip?.Dispose();
            _holeTip = null;
            if (_hookedForm != null) { _hookedForm.Deactivate -= OnFormDeactivate; _hookedForm = null; }
            base.OnHandleDestroyed(e);
        }

        /// <summary>drawBeams の最後（変換をリセットした後）に呼ぶ。画面座標で描く。</summary>
        private void DrawHolePlacementOverlay(Graphics g)
        {
            var p = _placement;
            if (p == null || !TryGetTransform(out var scale)) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float lineY = ToScreenY(p.LineY, scale);

            // 置ける範囲（中心線）
            using (var rangePen = new Pen(Color.FromArgb(120, Color.Orange), 3))
                g.DrawLine(rangePen, ToScreenX(p.MinX, scale), lineY, ToScreenX(p.MaxX, scale), lineY);

            using var font = new Font("Meiryo UI", 9F, FontStyle.Bold);
            DrawPlacementHelp(g, font);
            if (_hoverX is not double hx)
            {
                g.DrawString("プレビューにマウスを移動して穴の位置を決めてください（右クリック／Esc で取消）",
                    font, Brushes.Orange, 8, 4);
                return;
            }

            float sx = ToScreenX(hx, scale);
            float topY = ToScreenY(_maxy, scale), bottomY = ToScreenY(_miny, scale);
            using (var guide = new Pen(Color.OrangeRed, 1) { DashStyle = DashStyle.Dash })
                g.DrawLine(guide, sx, topY, sx, bottomY);

            // 追加される穴
            float r = Math.Max(3f, (float)(p.Radius * scale));
            using (var holePen = new Pen(Color.Magenta, 2))
            {
                foreach (var fy in p.FaceYs)
                    foreach (var off in p.ColumnOffsets)
                        foreach (var dy in new[] { p.HalfSpacing, -p.HalfSpacing })
                        {
                            float cx = ToScreenX(hx + off, scale), cy = ToScreenY(fy + dy, scale);
                            g.DrawEllipse(holePen, cx - r, cy - r, r * 2, r * 2);
                        }
            }

            // 始芯・終芯からの距離
            double toStart = Math.Round((hx - p.StartCenterX) * p.MmPerUnit);
            double toEnd = Math.Round((p.EndCenterX - hx) * p.MmPerUnit);
            float ssx = ToScreenX(p.StartCenterX, scale), esx = ToScreenX(p.EndCenterX, scale);
            float dimY = lineY + 14;
            using (var dimPen = new Pen(Color.Orange, 1))
            {
                dimPen.StartCap = dimPen.EndCap = LineCap.ArrowAnchor;
                if (Math.Abs(sx - ssx) > 2) g.DrawLine(dimPen, ssx, dimY, sx, dimY);
                if (Math.Abs(esx - sx) > 2) g.DrawLine(dimPen, sx, dimY, esx, dimY);
            }
            using (var tick = new Pen(Color.Orange, 1) { DashStyle = DashStyle.Dot })
            {
                g.DrawLine(tick, ssx, lineY, ssx, dimY + 4);
                g.DrawLine(tick, esx, lineY, esx, dimY + 4);
            }
            DrawLabel(g, font, $"始芯 {toStart:0}", (ssx + sx) / 2, dimY + 2);
            DrawLabel(g, font, $"終芯 {toEnd:0}", (sx + esx) / 2, dimY + 2);

            // 調整中：元の位置（点線）と、そこからの移動量
            string originText = "";
            if (p.OriginalX is double ox)
            {
                float osx = ToScreenX(ox, scale);
                using var origPen = new Pen(Color.Gray, 1) { DashStyle = DashStyle.Dot };
                g.DrawLine(origPen, osx, topY, osx, bottomY);
                double moved = Math.Round((hx - ox) * p.MmPerUnit);
                originText = $"　元の位置から {(moved >= 0 ? "+" : "")}{moved:0} mm";
            }

            // 手前（始芯側）の穴組の中心・穴との間隔（2026年12月17日 穴組の中心は実際に開ける 4 穴／2 穴の中心）
            var prevGroups = PreviousGaps(p, hx, true);
            var prevHoles = PreviousGaps(p, hx, false);
            float rowY = dimY + 20;
            void DrawPrevRows(List<PreviousGap> gaps, string name, Color color)
            {
                using var gapPen = new Pen(color, 1);
                using var tick = new Pen(color, 1) { DashStyle = DashStyle.Dot };
                using var brush = new SolidBrush(color);
                gapPen.StartCap = gapPen.EndCap = LineCap.ArrowAnchor;
                foreach (var gap in gaps)
                {
                    float fromX = ToScreenX(gap.FromMm / p.MmPerUnit, scale), toX = ToScreenX(gap.ToMm / p.MmPerUnit, scale);
                    if (Math.Abs(toX - fromX) > 2) g.DrawLine(gapPen, fromX, rowY, toX, rowY);
                    g.DrawLine(tick, fromX, lineY, fromX, rowY + 4);
                    g.DrawLine(tick, toX, dimY + 4, toX, rowY + 4);
                    DrawLabel(g, font, GapText(gap, name, gaps.Count > 1), (fromX + toX) / 2, rowY + 2, brush);
                    rowY += 20;
                }
            }
            DrawPrevRows(prevGroups, "前の穴組芯", GroupColor);
            DrawPrevRows(prevHoles, "前の穴", Color.LightGreen);

            string prevText = prevGroups.Count == 0
                ? "前の穴組：なし（始芯側）"
                : string.Join("・", prevGroups.Select(t => GapText(t, "前の穴組芯から", prevGroups.Count > 1) + " mm"))
                  + " ／ " + string.Join("・", prevHoles.Select(t => GapText(t, "前の穴から", prevHoles.Count > 1) + " mm"));
            DrawLabel(g, font, $"始芯から {toStart:0} mm ／ 終芯まで {toEnd:0} mm ／ {prevText}{originText}", sx, Math.Max(2, topY + 2));
        }

        private sealed record PreviousGap(double FromMm, double ToMm, string Faces)
        {
            public double Gap => ToMm - FromMm;
        }

        private static string GapText(PreviousGap gap, string name, bool withFace) =>
            $"{name}{(withFace ? $"（{gap.Faces}）" : "")} {BeamPreviewModel.Mm(gap.Gap)}";

        /// <summary>
        /// 選んだ面ごとに、手前（始芯側）で一番近い穴組の中心（group）／穴の列との間隔を求める。
        /// 穴組は中心どうし、穴は追加する穴の始芯側の列との間隔。面によって違うとき（G 端など）は別々に返す。
        /// 追加する列は加工点（JwBeam.addMachining）と同じ 1mm 単位に丸めるので、配置後の寸法と一致する。
        /// </summary>
        private static List<PreviousGap> PreviousGaps(HolePlacementSpec p, double hx, bool group)
        {
            var cols = p.ColumnOffsets.Select(o => Math.Round(hx + o, 2) * p.MmPerUnit).ToArray();
            double to = group ? cols.Average() : cols.Min();
            return p.ExistingHoles
                .Select(f => (f.FaceName, From: (group ? f.GroupCenters : f.Columns).Where(v => v < to - 0.05).Select(v => (double?)v).Max()))
                .Where(t => t.From != null)
                .GroupBy(t => Math.Round(t.From!.Value, 1))
                .OrderByDescending(t => t.Key)
                .Select(t => new PreviousGap(t.Key, to, string.Join("・", t.Select(v => v.FaceName))))
                .ToList();
        }

        /// <summary>手動追加の穴（マゼンタ）が図にあれば右上に凡例を出す。</summary>
        private void DrawManualHoleLegend(Graphics g)
        {
            if (_enkolst == null || !_enkolst.Any(e => e.m_nPenColor == JwShapeCommon.Model.JwHoleMachining.ManualPenColor)) return;
            using var font = new Font("Meiryo UI", 9F, FontStyle.Bold);
            const string text = "● 手動追加の穴";
            var size = g.MeasureString(text, font);
            float x = Width - size.Width - 8, y = 4;
            using var back = new SolidBrush(Color.FromArgb(200, 30, 30, 30));
            g.FillRectangle(back, x - 2, y, size.Width + 4, size.Height);
            g.DrawString(text, font, Brushes.Magenta, x, y);
        }

        /// <summary>左下に操作方法・入力中の数字・注意を出す。</summary>
        private void DrawPlacementHelp(Graphics g, Font font)
        {
            var lines = new List<(string text, Brush brush)>
            {
                ("マウス：おおよその位置　←→：1mm（Shift 10mm）　↑↓：10mm（Shift 100mm）　ホイール：1mm（Ctrl 10mm）", Brushes.Orange),
                ("数字を入力＋Enter：始芯からの距離（mm）を指定　クリック／Enter：確定　右クリック／Esc：取消", Brushes.Orange),
            };
            if (_typed.Length > 0) lines.Add(($"始芯からの距離：{_typed}_ mm（Enter で移動、Esc で消去）", Brushes.Yellow));
            if (_notice != null) lines.Add((_notice, Brushes.OrangeRed));

            float lh = font.GetHeight(g) + 2;
            float y = Height - lines.Count * lh - 4;
            using var back = new SolidBrush(Color.FromArgb(200, 30, 30, 30));
            foreach (var (text, brush) in lines)
            {
                var size = g.MeasureString(text, font);
                g.FillRectangle(back, 4, y, size.Width + 4, lh);
                g.DrawString(text, font, brush, 6, y);
                y += lh;
            }
        }

        private void DrawLabel(Graphics g, Font font, string text, float centerX, float top, Brush? brush = null)
        {
            var size = g.MeasureString(text, font);
            float x = Math.Max(2, Math.Min(Width - size.Width - 2, centerX - size.Width / 2));
            using var back = new SolidBrush(Color.FromArgb(200, 30, 30, 30));
            g.FillRectangle(back, x - 2, top, size.Width + 4, size.Height);
            g.DrawString(text, font, brush ?? Brushes.Orange, x, top);
        }
    }
}
