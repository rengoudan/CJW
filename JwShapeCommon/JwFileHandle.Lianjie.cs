using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 连结（斜撑：BR8 或 VPL）的识别。
    ///
    /// 业务规则：
    ///   · 连结色的线两两配对成交叉的一组（×），一组两条线各生成一个连结（JwLianjieSingle），共用 GroupId。
    ///   · 连结线两端须落在梁与梁的接触点上，按「连结的识别方式」找接触：
    ///       CenterPoint：线端点与接触点重合（误差内）
    ///       OnBeam     ：线端点落在败方梁内，且与败方端部（延伸前）距离 ≤ 0.05
    ///   · 两端在胜方梁上确定连结孔/取付位置，长度 = 两端距离 × 比例 − 220（部件长度）。
    ///       BR8 中心法：一组两条长度差 ≤ 30 时取较短者；VPL 中心法：一组取较长者；OnBeam：同 BR8。
    ///   · 连结间隔判定：同一梁上相邻两个连结孔间距小于连结间隔时视为成对，前一个连结改用后一个孔。
    /// </summary>
    public partial class JwFileHandle
    {
        public List<JwLianjieSingle> LianjieSingles = new List<JwLianjieSingle>();

        /// <summary>连结孔 → 使用该孔的连结（及是起点还是终点），间隔判定时替换孔用</summary>
        private readonly Dictionary<JwHole, HoleOwnerInfo> _holeOwners = new Dictionary<JwHole, HoleOwnerInfo>();

        /// <summary>连结一端：取付点信息、孔、取付点坐标</summary>
        private readonly record struct LinkEnd(JwPointBeam? Pb, JwHole? Hole, double X, double Y)
        {
            public static readonly LinkEnd None = new LinkEnd(null, null, 0, 0);
            public bool IsComplete => Pb != null && Hole != null;
        }

        /// <summary>部件长度（连结长度 = 两端距离 − 部件长度）</summary>
        private const double LianjieFittingLength = 220;

        private static JwLianjieSingle FailedLianjie() => new JwLianjieSingle { IsCreateSuccess = false };

        #region 连结的识别

        /// <summary>
        /// 2026年12月1日 実際に連結を識別できた解析方式（連結の線が無い・どちらの方式でも 0 件なら null）。
        /// </summary>
        public LianjieParsingMethod? LianjieMethodUsed { get; private set; }

        /// <summary>
        /// 2026年12月1日 連結の端点の描き方は図面によって 2 通り（梁端部／通り芯交点）ある。設定の方式で 1 件も
        /// 識別できなければ、もう一方の方式で識別し直す。どちらでも 0 件なら連結の識別を終える。
        /// </summary>
        private void ParseLianjie()
        {
            LianjieMethodUsed = null;
            _lianjieShiftBlocked.Clear();
            _lianjieShiftBlockedBeams.Clear();
            var pairs = CrossingLinePairFinder.Find(_lianjieSens.Select(ToXian).ToList())
                .Select(p => new JwChengduiXian { XianOne = p.First, XianTwo = p.Second, Xians = new List<JwXian> { p.First, p.Second } })
                .ToList();
            if (pairs.Count == 0) return;

            var configured = JwFileConsts.LianjieParsingMethod;
            var other = configured == LianjieParsingMethod.CenterPoint ? LianjieParsingMethod.OnBeam : LianjieParsingMethod.CenterPoint;
            if (ParseLianjieBy(configured, pairs) > 0)
            {
                LianjieMethodUsed = configured;
                return;
            }

            ResetLianjieResults();
            int n = ParseLianjieBy(other, pairs);
            if (n > 0)
            {
                LianjieMethodUsed = other;
                SendMsg($"連結の線 {pairs.Count}組を「{LianjieMethodLabel(configured)}」では識別できないため、「{LianjieMethodLabel(other)}」で識別しました（連結 {n}件）");
                JwLogging.AppLog.Info("連結：{Configured} で 0 件のため {Other} で識別 → {Count}件 file={File}", configured, other, n, LogFileName);
                return;
            }

            ResetLianjieResults();
            SendMsg($"連結の線 {pairs.Count}組が見つかりましたが、どちらの解析方式（梁端部・通り芯交点）でも連結を識別できません");
            JwLogging.AppLog.Warn("連結：線 {Pairs}組をどちらの方式でも識別できない file={File}", pairs.Count, LogFileName);
        }

        private static string LianjieMethodLabel(LianjieParsingMethod m) => m == LianjieParsingMethod.CenterPoint ? "通り芯交点" : "梁端部";

        /// <summary>
        /// 0 件だった方式の途中結果を取り消す（梁端部方式では片側だけ作った連結穴が梁に残ることがある）。
        /// </summary>
        private void ResetLianjieResults()
        {
            LianjieSingles.Clear();
            _holeOwners.Clear();
            _lianjieShiftBlocked.Clear();
            _lianjieShiftBlockedBeams.Clear();
            foreach (var beam in _tempBeams.Concat(Beams).Distinct())
                beam.Holes?.RemoveAll(h => h != null && h.FirstCreateFrom == HoleCreateFrom.Lianjie);
        }

        /// <summary>方式 method で連結を識別し、識別できた件数を返す。</summary>
        private int ParseLianjieBy(LianjieParsingMethod method, List<JwChengduiXian> pairs)
        {
            bool isBr8 = JwFileConsts.LjCompentType == LianjieCompentType.BR8;
            Func<JwXian, JwLianjieSingle>? build;
            bool useLongerOfPair = false;
            switch (method)
            {
                case LianjieParsingMethod.CenterPoint when isBr8:
                    build = BuildBr8CenterLianjie;
                    break;
                case LianjieParsingMethod.CenterPoint:
                    build = BuildVplCenterLianjie;
                    useLongerOfPair = true;
                    break;
                case LianjieParsingMethod.OnBeam:
                    build = BuildOnBeamLianjie;
                    break;
                default:
                    return 0;
            }

            foreach (var pair in pairs)
            {
                pair.GroupId = Guid.NewGuid().ToString();
                AddLianjiePair(pair, build, useLongerOfPair);
            }
            return LianjieSingles.Count;
        }

        private void AddLianjiePair(JwChengduiXian pair, Func<JwXian, JwLianjieSingle> build, bool useLongerOfPair)
        {
            var first = build(pair.XianOne);
            if (first.IsCreateSuccess)
            {
                first.GroupId = pair.GroupId;
                LianjieSingles.Add(first);
            }
            var second = build(pair.XianTwo);
            if (second.IsCreateSuccess)
            {
                second.GroupId = pair.GroupId;
                LianjieSingles.Add(second);
            }

            if (useLongerOfPair)
            {
                double max = 0;
                if (first.IsCreateSuccess) max = Math.Max(max, first.Length);
                if (second.IsCreateSuccess) max = Math.Max(max, second.Length);
                first.Length = max;
                second.Length = max;
            }
            else if (Math.Abs(second.Length - first.Length) <= 30)
            {
                var min = Math.Min(second.Length, first.Length);
                second.Length = min;
                first.Length = min;
            }
        }

        private static double LianjieLength(JWPoint a, JWPoint b) =>
            Math.Round(Math.Round(JwExtend.Distance(a, b), 1) * JwFileConsts.JwScale - LianjieFittingLength, 0);

        #endregion

        #region 中心法（端点 = 接触点）

        /// <summary>
        /// BR8 中心法：在两端接触点的 G 孔旁追加连结孔。
        /// 暂时缺少对 *4*2 的判断。
        /// </summary>
        private JwLianjieSingle BuildBr8CenterLianjie(JwXian xian)
        {
            xian.Reorder(); // 按照 x 排序
            var result = new JwLianjieSingle { IsCreateSuccess = false };
            var startTouch = Touchs.FirstOrDefault(t => xian.Pone.IsEqualsWithError(t.JieChuPoint));
            if (startTouch == null) return result;
            var endTouch = Touchs.FirstOrDefault(t => xian.Ptwo.IsEqualsWithError(t.JieChuPoint));
            if (endTouch == null) return result;

            // 2026年12月10日 取付点离胜方中心线的距离（halfSpacing）、离败方孔组中心的距离（shift）按两端各自的胜方・败方宽度取值。
            // 100/100 时与原来相同（EllipseSpacing/2、84）。
            double halfSpacing = SideOffsetOf(startTouch);
            double shift = AlongOffsetOf(startTouch);
            double offset84 = shift;

            // 起点
            double startX, startY;
            JwHole startHole;
            var startWinner = startTouch.WinnerBeam;
            if (startWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                bool above = xian.Ptwo.Y > startWinner.Center;
                startX = startTouch.JieChuPoint.X + shift;
                startY = above ? startWinner.Center + halfSpacing : startWinner.Center - halfSpacing;
                result.StartPosition = above ? LianjiePosition.Up : LianjiePosition.Down;
                startHole = AppendLianjieHole(startTouch, before: false, resetPaired: true, out double moved);
                startX += moved;
            }
            else
            {
                startX = startTouch.JieChuPoint.X + halfSpacing;
                double moved;
                if (xian.Ptwo.Y > xian.Pone.Y)
                {
                    startY = startTouch.LoserBeam.Center + offset84;
                    startTouch.JwHoleG.HasBhLinkHole = true;
                    startHole = AppendLianjieHole(startTouch, before: false, resetPaired: true, out moved);
                }
                else
                {
                    startY = startTouch.LoserBeam.Center - shift;
                    startTouch.JwHoleG.HasPreLinkHole = true;
                    startHole = AppendLianjieHole(startTouch, before: true, resetPaired: false, out moved);
                }
                startY += moved;
            }

            // 终点
            double startSide = halfSpacing;
            halfSpacing = SideOffsetOf(endTouch);
            shift = offset84 = AlongOffsetOf(endTouch);
            double endX, endY;
            JwHole endHole;
            var endWinner = endTouch.WinnerBeam;
            if (endWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                bool above = xian.Pone.Y > endWinner.Center;
                endY = above ? endWinner.Center + halfSpacing : endWinner.Center - halfSpacing;
                result.EndPosition = above ? LianjiePosition.Up : LianjiePosition.Down;
                endX = endTouch.LoserBeam.Center - offset84; // 垂直梁左侧
                endTouch.JwHoleG.HasPreLinkHole = true;
                endHole = AppendLianjieHole(endTouch, before: true, resetPaired: true, out double moved);
                endX += moved;
            }
            else
            {
                endX = endWinner.Center - halfSpacing;
                result.EndPosition = LianjiePosition.Left;
                double moved;
                if (xian.Pone.Y > xian.Ptwo.Y)
                {
                    endY = endTouch.LoserBeam.Center + shift;
                    endHole = AppendLianjieHole(endTouch, before: false, resetPaired: true, out moved);
                }
                else
                {
                    endY = endTouch.LoserBeam.Center - shift;
                    endTouch.JwHoleG.HasPreLinkHole = true;
                    endHole = AppendLianjieHole(endTouch, before: true, resetPaired: true, out moved);
                }
                endY += moved;
            }

            result.Start = new JwPointBeam { RealPoint = new JWPoint(startX, startY), Hole = startHole, HasChange = false, Position = result.StartPosition, SideOffset = startSide * JwFileConsts.JwScale };
            _holeOwners.Add(startHole, new HoleOwnerInfo { IsStart = true, Lianjie = result });
            result.StartHoleOriginal = result.StartHole = startHole;

            result.End = new JwPointBeam { RealPoint = new JWPoint(endX, endY), Hole = endHole, HasChange = false, Position = result.EndPosition, SideOffset = halfSpacing * JwFileConsts.JwScale };
            result.EndHoleOriginal = result.EndHole = endHole;
            _holeOwners.Add(endHole, new HoleOwnerInfo { IsStart = false, Lianjie = result });

            result.IsCreateSuccess = true;
            result.Length = LianjieLength(result.Start.RealPoint, result.End.RealPoint);
            result.YAdd = xian.Ptwo.Y > xian.Pone.Y;
            return result;
        }

        /// <summary>2026年12月10日 BR8 取付点离胜方中心线的距离（图面单位），按该接触的胜方・败方宽度。</summary>
        private static double SideOffsetOf(JwTouch touch) =>
            JwFileConsts.LianjieSideMm(touch.WinnerBeam?.WidthType, touch.LoserBeam?.WidthType) / JwFileConsts.JwScale;

        /// <summary>2026年12月10日 BR8 连结孔・取付点离败方孔组中心（G 孔）的距离（图面单位），按该接触的胜方・败方宽度。</summary>
        private static double AlongOffsetOf(JwTouch touch) =>
            JwFileConsts.LianjieAlongMm(touch.WinnerBeam?.WidthType, touch.LoserBeam?.WidthType) / JwFileConsts.JwScale;

        /// <summary>
        /// 2026年12月10日 连结（BR8）端点孔的上下孔距 mm：胜方为 200 时 = 2 × 取付点离胜方中心线的距离（默认 156 = ±78），
        /// 使孔与端点重合；胜方为 100 时与原来相同（EllipseSpacing = 56）。只有这一类孔受影响。
        /// </summary>
        private static double LianjiePairPitch(JwTouch touch) =>
            touch.WinnerBeam?.WidthType == BeamWidthType.W200
                ? 2 * JwFileConsts.LianjieSideMm(touch.WinnerBeam.WidthType, touch.LoserBeam?.WidthType)
                : JwFileConsts.EllipseSpacing;

        /// <summary>
        /// 在接触点 G 孔的前/后追加连结孔并挂到胜方梁；胜方梁已被切断时，同时挂到包含该孔的子梁上。
        /// </summary>
        private JwHole AppendLianjieHole(JwTouch touch, bool before, bool resetPaired, out double shift)
        {
            var winner = touch.WinnerBeam;
            var hole = touch.JwHoleG.AppendHole(before, winner, AlongOffsetOf(touch) * JwFileConsts.JwScale);
            hole.PairPitch = LianjiePairPitch(touch);
            shift = ShiftPastNearPillarHole(touch, hole, before);
            hole.Beam = winner;
            if (resetPaired) hole.IsPairedChanged = false;
            winner.Holes.Add(hole);

            if (winner.IsParentBeam)
            {
                var child = Beams
                    .Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == winner.Id)
                    .FirstOrDefault(t => t.Contains(hole.Location));
                if (child != null)
                {
                    hole.Beam = child;
                    child.Holes.Add(hole);
                }
            }
            return hole;
        }

        /// <summary>
        /// 2026年12月1日 连結孔の移動先が梁の範囲外になるため移動しなかった箇所（解析終了時に要確認として通知）。
        /// </summary>
        private readonly List<string> _lianjieShiftBlocked = new();

        /// <summary>2026年12月1日 同じ箇所の梁（自動解析の過程の表示で、要確認の梁を縮図上に示す）。</summary>
        private readonly List<JwBeam> _lianjieShiftBlockedBeams = new();
        public IReadOnlyList<JwBeam> LianjieShiftBlockedBeams => _lianjieShiftBlockedBeams;

        /// <summary>
        /// 2026年12月1日 连结孔默认在接触中心（G 孔）± 84。若连结打孔一侧（往前或往后）有柱（K 柱・下階柱）孔组，
        /// 且其中心与接触中心的距离小于 84×2，两组孔会重叠：此时连结孔改为以柱孔组中心为基准，往同一方向 ± 84。
        /// （BG10B：K 柱，往后；JJ7+310：下階柱，往前。原来只认 K 柱，下階柱的情况未处理）
        /// 移动后超出所在梁（被切断时为所在的子梁）的范围时不移动，作为要確認通知。
        /// 返回连结孔沿梁方向的移动量（图面单位，未移动为 0），连结取付点需同样移动。
        /// </summary>
        private double ShiftPastNearPillarHole(JwTouch touch, JwHole hole, bool before)
        {
            var winner = touch.WinnerBeam;
            bool horizontal = winner.DirectionType == BeamDirectionType.Horizontal;
            double Along(JwHole h) => horizontal ? h.Location.X : h.Location.Y;

            double offset = JwFileConsts.PianchaLianjieValue / JwFileConsts.JwScale;
            // 2026年12月10日 判定范围 = 连结孔的距离 + 84（100 败方：84 + 84 = 168，与原来相同；200 败方：134 + 84）。
            // 外挪量仍为 84（暂时与 100 相同的标准）。
            double limit = AlongOffsetOf(touch) + offset;
            double dir = before ? -1 : 1;
            double gCenter = Along(touch.JwHoleG);

            var candidates = winner.Holes.AsEnumerable();
            if (winner.IsParentBeam)
            {
                candidates = candidates.Concat(Beams
                    .Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == winner.Id)
                    .SelectMany(t => t.Holes));
            }
            var pillar = candidates
                .Where(h => h != null && h.Location != null && h.IsMachining
                            && (h.FirstCreateFrom == HoleCreateFrom.Pillar || h.FirstCreateFrom == HoleCreateFrom.DownPillar))
                .Select(h => new { Hole = h, Dist = dir * (Along(h) - gCenter) })
                .Where(t => t.Dist > 0.001 && t.Dist < limit)
                .OrderBy(t => t.Dist)
                .FirstOrDefault();
            if (pillar == null) return 0;

            double newCenter = Along(pillar.Hole) + dir * offset;
            var newPoint = horizontal ? new JWPoint(newCenter, hole.Location.Y) : new JWPoint(hole.Location.X, newCenter);

            // 移動先は元の位置と同じ梁（切断されている場合は同じ子梁）の範囲内であること
            var segment = winner;
            if (winner.IsParentBeam)
            {
                segment = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == winner.Id)
                               .FirstOrDefault(t => t.Contains(hole.Location)) ?? winner;
            }
            if (!segment.Contains(newPoint))
            {
                double sc = JwFileConsts.JwScale;
                _lianjieShiftBlockedBeams.Add(segment);
                _lianjieShiftBlocked.Add($"{(string.IsNullOrEmpty(segment.BeamCode) ? "（梁番号なし）" : segment.BeamCode)}");
                JwLogging.AppLog.Warn("連結穴の移動先が梁の範囲外のため移動しない 梁={Beam} 連結穴={Hole} 柱={Pillar} 移動先={New} file={File}",
                    segment.BeamCode, Math.Round(hole.HoleCenter * sc, 1), Math.Round(Along(pillar.Hole) * sc, 1), Math.Round(newCenter * sc, 1), LogFileName);
                return 0;
            }

            double delta = newCenter - hole.HoleCenter;
            hole.HoleCenter = newCenter;
            hole.Location = hole.LocationCenter = newPoint;
            return delta;
        }

        /// <summary>
        /// VPL 中心法：不额外打孔，取付点从胜方中心线缩进 (梁宽/2 + G 间距 + G 距端 + 孔径)，沿败方方向偏移 VPL 部件宽度。
        /// </summary>
        private JwLianjieSingle BuildVplCenterLianjie(JwXian xian)
        {
            double vplWidth = JwFileConsts.VPLCompentWidth / JwFileConsts.JwScale;

            xian.Reorder(); // 按照 x 排序
            var result = new JwLianjieSingle { IsCreateSuccess = false };
            var startTouch = Touchs.FirstOrDefault(t => xian.Pone.IsEqualsWithError(t.JieChuPoint));
            if (startTouch == null) return result;
            var endTouch = Touchs.FirstOrDefault(t => xian.Ptwo.IsEqualsWithError(t.JieChuPoint));
            if (endTouch == null) return result;

            bool rising = xian.Ptwo.Y > xian.Pone.Y;

            // 起点
            double startX, startY;
            var startWinner = startTouch.WinnerBeam;
            double inset = VplInset(startWinner);
            if (startWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                startX = startTouch.JieChuPoint.X + vplWidth;
                startY = rising ? startWinner.Center + inset : startWinner.Center - inset;
                result.VPLStartPosition = rising ? BeamEndPosition.下右 : BeamEndPosition.上右;
                result.StartPosition = LianjiePosition.Right;
            }
            else
            {
                startX = startWinner.Center + inset;
                startY = rising ? startTouch.LoserBeam.Center + vplWidth : startTouch.LoserBeam.Center - vplWidth;
                result.StartPosition = rising ? LianjiePosition.Up : LianjiePosition.Down;
                result.VPLStartPosition = rising ? BeamEndPosition.左上 : BeamEndPosition.左下;
            }

            // 终点
            double endX, endY;
            var endWinner = endTouch.WinnerBeam;
            inset = VplInset(endWinner);
            if (endWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                endX = endTouch.LoserBeam.Center - vplWidth;
                result.EndPosition = LianjiePosition.Left;
                endY = rising ? endWinner.Center - inset : endWinner.Center + inset;
                result.VPLEndPosition = rising ? BeamEndPosition.上左 : BeamEndPosition.下左;
            }
            else
            {
                endX = endWinner.Center - inset;
                if (rising)
                {
                    endY = endTouch.JieChuPoint.Y - vplWidth;
                    result.EndPosition = LianjiePosition.Down;
                    result.VPLEndPosition = BeamEndPosition.右下;
                }
                else
                {
                    endY = endTouch.JieChuPoint.Y + vplWidth;
                    result.StartPosition = LianjiePosition.Up; // 注意：原实现此处设置的是 StartPosition（疑似应为 EndPosition），为保持结果不变未修改
                    result.VPLEndPosition = BeamEndPosition.右上;
                }
            }

            result.Start = new JwPointBeam { RealPoint = new JWPoint(startX, startY), Hole = null, HasChange = false, Position = result.StartPosition };
            result.Start.RealPointOriginal = result.Start.RealPoint;
            result.End = new JwPointBeam { RealPoint = new JWPoint(endX, endY), Hole = null, HasChange = false, Position = result.EndPosition };
            result.End.RealPointOriginal = result.End.RealPoint;

            result.IsCreateSuccess = true;
            result.Length = LianjieLength(result.Start.RealPoint, result.End.RealPoint);
            result.YAdd = rising;
            return result;
        }

        #endregion

        #region 梁上法（端点 = 败方梁的端部）

        private JwLianjieSingle BuildOnBeamLianjie(JwXian xian)
        {
            try
            {
                if (xian == null) return FailedLianjie();
                try { xian.Reorder(); }
                catch (Exception ex) { Suppressed("連結の識別", ex, "Reorder"); }

                var first = xian.Pone;
                var last = xian.Ptwo;
                if (first == null || last == null) return FailedLianjie();

                var startTouch = FindTouchForPoint(first);
                var endTouch = FindTouchForPoint(last);
                if (startTouch == null || endTouch == null) return FailedLianjie();

                bool isBr8 = JwFileConsts.LjCompentType == LianjieCompentType.BR8;
                var start = isBr8 ? BuildBr8End(first, startTouch, true) : BuildVplEnd(first, startTouch, true);
                var end = isBr8 ? BuildBr8End(last, endTouch, false) : BuildVplEnd(last, endTouch, false);
                if (!start.IsComplete || !end.IsComplete) return FailedLianjie();

                return BuildLianjieFromEnds(start, end, isVpl: !isBr8);
            }
            catch (Exception ex)
            {
                Suppressed("連結の識別", ex, $"line=({xian?.Pone?.X},{xian?.Pone?.Y})-({xian?.Ptwo?.X},{xian?.Ptwo?.Y})");
                return FailedLianjie();
            }
        }

        /// <summary>端点落在败方梁内，且与败方端部（延伸前）的距离 ≤ 0.05 的接触</summary>
        private JwTouch? FindTouchForPoint(JWPoint pt)
        {
            foreach (var touch in Touchs)
            {
                try
                {
                    if (touch?.LoserBeam == null || !touch.LoserBeam.ContainShenglue(pt)) continue;
                    var vertical = touch.JwBeamVertical;
                    if (vertical == null || double.IsNaN(vertical.InitialLoser)) continue;
                    double along = Math.Round(vertical.IsShuipingLoser ? pt.X : pt.Y, 2);
                    if (Math.Abs(vertical.InitialLoser - along) <= 0.05) return touch;
                }
                catch (Exception ex)
                {
                    Suppressed("接触点の検索", ex, $"pt=({pt.X},{pt.Y})");
                }
            }
            return null;
        }

        private JwLianjieSingle BuildLianjieFromEnds(LinkEnd start, LinkEnd end, bool isVpl)
        {
            try
            {
                var lj = new JwLianjieSingle
                {
                    Start = start.Pb,
                    End = end.Pb,
                    StartPosition = start.Pb!.Position,
                    EndPosition = end.Pb!.Position,
                    StartHole = start.Hole,
                    EndHole = end.Hole,
                    StartHoleOriginal = start.Hole,
                    EndHoleOriginal = end.Hole,
                    IsCreateSuccess = true
                };

                if (!isVpl)
                {
                    start.Pb.Hole = start.Hole;
                    end.Pb.Hole = end.Hole;
                }
                start.Pb.RealPoint = start.Pb.RealPointOriginal = new JWPoint(start.X, start.Y);
                end.Pb.RealPoint = end.Pb.RealPointOriginal = new JWPoint(end.X, end.Y);

                if (!isVpl)
                {
                    _holeOwners.TryAdd(start.Hole!, new HoleOwnerInfo { IsStart = true, Lianjie = lj });
                    _holeOwners.TryAdd(end.Hole!, new HoleOwnerInfo { IsStart = false, Lianjie = lj });
                }

                try
                {
                    double dist = JwExtend.Distance(start.Pb.RealPoint, end.Pb.RealPoint);
                    if (double.IsNaN(dist) || double.IsInfinity(dist)) dist = 0;
                    double dl = Math.Round(dist, 1) * JwFileConsts.JwScale - LianjieFittingLength;
                    lj.Length = Math.Round(dl / 10.0) * 10; // 梁上法按 10mm 取整
                    if (isVpl)
                    {
                        lj.VPLEndPosition = end.Pb.VPLPosition;
                        lj.VPLStartPosition = start.Pb.VPLPosition;
                    }
                }
                catch (Exception ex)
                {
                    Suppressed("連結長さの計算", ex);
                    lj.Length = 0;
                }
                return lj;
            }
            catch (Exception ex)
            {
                Suppressed("連結の生成", ex);
                return FailedLianjie();
            }
        }

        /// <summary>
        /// BR8 一端：取付点在胜方梁中心线两侧（椭圆间距/2）；孔位以接触点为基准偏移，
        /// 若接触点外侧最近的非连结孔离败方中心 ≤ 168mm，则以该孔为基准。
        /// </summary>
        private LinkEnd BuildBr8End(JWPoint pt, JwTouch touch, bool isStart)
        {
            try
            {
                double scale = (JwFileConsts.JwScale == 0 || double.IsNaN(JwFileConsts.JwScale)) ? 1 : JwFileConsts.JwScale;
                // 2026年12月10日 按胜方・败方宽度取值（100/100 时与原来相同：EllipseSpacing/2、84、168）
                double sideMm = JwFileConsts.LianjieSideMm(touch.WinnerBeam?.WidthType, touch.LoserBeam?.WidthType);
                double alongMm = JwFileConsts.LianjieAlongMm(touch.WinnerBeam?.WidthType, touch.LoserBeam?.WidthType);
                double halfSpacing = sideMm / scale;
                double shift = alongMm / scale;
                double nearLimitMm = alongMm + JwFileConsts.PianchaLianjieValue;

                var pb = new JwPointBeam(pt, touch, isStart) { SideOffset = sideMm };
                var winner = touch.WinnerBeam;
                if (winner == null) return new LinkEnd(pb, null, 0, 0);

                bool IsNearLoser(JwHole h) => Math.Abs(h.HoleCenter - touch.BFCenter) * JwFileConsts.JwScale <= nearLimitMm;

                // 以柱（K柱・下階柱）孔组为基准时外挪 84（暂时与 100 相同的标准）；其他按败方宽度（84 / 134）
                double BaseOffset(JwHole? nearest) =>
                    nearest != null && IsNearLoser(nearest)
                    && (nearest.FirstCreateFrom == HoleCreateFrom.Pillar || nearest.FirstCreateFrom == HoleCreateFrom.DownPillar)
                        ? JwFileConsts.PianchaLianjieValue / scale
                        : shift;

                if (winner.DirectionType == BeamDirectionType.Horizontal)
                {
                    double center = winner.Center;
                    pb.Position = pt.Y > center ? LianjiePosition.Up : LianjiePosition.Down;
                    double y = center + (pb.Position == LianjiePosition.Up ? halfSpacing : -halfSpacing);

                    var nearest = winner.Holes?
                        .Where(h => h != null && h.FirstCreateFrom != HoleCreateFrom.Lianjie)
                        .Where(h => isStart ? h.HoleCenter > pt.X : h.HoleCenter < pt.X)
                        .OrderBy(h => h.HoleCenter * (isStart ? 1 : -1))
                        .FirstOrDefault();
                    double offset = (isStart ? 1 : -1) * BaseOffset(nearest);
                    double x = (nearest != null && IsNearLoser(nearest))
                        ? (nearest.Location?.X ?? touch.JieChuPoint?.X ?? 0) + offset
                        : (touch.JieChuPoint?.X ?? 0) + offset;

                    return new LinkEnd(pb, CreateLianjieHole(touch, x, center, isStart), x, y);
                }
                if (winner.DirectionType == BeamDirectionType.Vertical)
                {
                    double center = winner.Center;
                    pb.Position = isStart ? LianjiePosition.Right : LianjiePosition.Left;
                    double x = center + (isStart ? halfSpacing : -halfSpacing);

                    double loserCenter = touch.LoserBeam?.Center ?? double.NaN;
                    bool upward = pt.Y > loserCenter;
                    var nearest = winner.Holes?
                        .Where(h => h != null && h.FirstCreateFrom != HoleCreateFrom.Lianjie)
                        .Where(h => !double.IsNaN(loserCenter) && (upward ? h.HoleCenter > pt.Y : h.HoleCenter < pt.Y))
                        .OrderBy(h => h.HoleCenter * (upward ? 1 : -1))
                        .FirstOrDefault();
                    double offset = (upward ? 1 : -1) * BaseOffset(nearest);
                    double y = (nearest != null && IsNearLoser(nearest))
                        ? (nearest.Location?.Y ?? touch.JieChuPoint?.Y ?? 0) + offset
                        : (touch.JieChuPoint?.Y ?? 0) + offset;

                    return new LinkEnd(pb, CreateLianjieHole(touch, center, y, isStart), x, y);
                }
                return LinkEnd.None;
            }
            catch (Exception ex)
            {
                Suppressed("穴位置の計算", ex, $"pt=({pt?.X},{pt?.Y}) start={isStart}");
                return LinkEnd.None;
            }
        }

        /// <summary>
        /// VPL 取付点从胜方中心线的缩进量（图面单位）= 胜方半宽 + 间隙 + G 距端 + 孔距。
        /// 2026年12月1日 原来固定按 100mm 胜方（50 + 5 + 35 + 56 = 146）；200mm 胜方为 100 + 间隙 + 35 + 56。
        /// </summary>
        private static double VplInset(JwBeam winner) =>
            (JwFileConsts.WinnerGOffset(winner.WidthType) + JwFileConsts.Gjubian + JwFileConsts.Kongjing) / JwFileConsts.JwScale;

        /// <summary>
        /// VPL 一端：不打孔（返回占位孔），取付点从胜方中心线缩进，沿败方中心偏移 VPL 部件宽度。
        /// </summary>
        private LinkEnd BuildVplEnd(JWPoint pt, JwTouch touch, bool isStart)
        {
            try
            {
                double vplWidth = JwFileConsts.VPLCompentWidth / JwFileConsts.JwScale;

                var pb = new JwPointBeam(pt, touch, isStart);
                var winner = touch.WinnerBeam;
                if (winner == null) return new LinkEnd(pb, null, 0, 0);
                double inset = VplInset(winner);
                var loser = touch.LoserBeam;
                if (loser == null) return new LinkEnd(pb, null, 0, 0);

                var placeholder = new JwHole();
                double loserCenter = loser.Center;
                double winnerCenter = winner.Center;
                bool loserIsStart = touch.LoserIsStart;

                if (winner.DirectionType == BeamDirectionType.Horizontal)
                {
                    pb.Position = isStart ? LianjiePosition.Right : LianjiePosition.Left;
                    pb.VPLPosition = (isStart, loserIsStart) switch
                    {
                        (true, true) => BeamEndPosition.下右,
                        (true, false) => BeamEndPosition.上右,
                        (false, true) => BeamEndPosition.下左,
                        (false, false) => BeamEndPosition.上左,
                    };
                    double y = loserIsStart ? winnerCenter + inset : winnerCenter - inset;
                    double x = isStart ? loserCenter + vplWidth : loserCenter - vplWidth;
                    return new LinkEnd(pb, placeholder, x, y);
                }
                if (winner.DirectionType == BeamDirectionType.Vertical)
                {
                    bool upward = pt.Y > loserCenter;
                    pb.Position = upward ? LianjiePosition.Up : LianjiePosition.Down;
                    pb.VPLPosition = (loserIsStart, upward) switch
                    {
                        (true, true) => BeamEndPosition.左上,
                        (true, false) => BeamEndPosition.左下,
                        (false, true) => BeamEndPosition.右上,
                        (false, false) => BeamEndPosition.右下,
                    };
                    double y = upward ? loserCenter + vplWidth : loserCenter - vplWidth;
                    double x = loserIsStart ? winnerCenter + inset : winnerCenter - inset;
                    return new LinkEnd(pb, placeholder, x, y);
                }
                return LinkEnd.None;
            }
            catch (Exception ex)
            {
                Suppressed("穴位置の計算", ex, $"pt=({pt?.X},{pt?.Y}) start={isStart}");
                return LinkEnd.None;
            }
        }

        /// <summary>生成连结孔并挂到胜方梁（胜方已切断时挂到对应的子梁）</summary>
        private JwHole? CreateLianjieHole(JwTouch touch, double x, double y, bool isStart)
        {
            try
            {
                var hole = new JwHole(x, y) { HoleCenter = touch.WinnerBeam?.DirectionType == BeamDirectionType.Horizontal ? x : y, PairPitch = LianjiePairPitch(touch) };
                var beam = touch.HasQiege ? (isStart ? touch.QiegeZu?.AJwBeam : touch.QiegeZu?.RJwBeam) : touch.WinnerBeam;
                if (beam == null) return hole;

                hole.Beam = beam;
                beam.Holes ??= new List<JwHole>();
                if (!beam.Holes.Contains(hole)) beam.Holes.Add(hole);
                return hole;
            }
            catch (Exception ex)
            {
                Suppressed("穴の生成", ex, $"({x},{y}) start={isStart}");
                return null;
            }
        }

        #endregion

        #region 连结间隔判定

        /// <summary>
        /// 同一梁上的连结孔按位置排序，相邻两孔间距（非 0）小于连结间隔时视为成对：
        /// 前一个孔标记为已替换，使用它的连结改用后一个孔。
        /// </summary>
        private void PairCloseLianjieHoles()
        {
            foreach (var beam in Beams)
            {
                beam.LianjieHolesCount = beam.Holes.Count(h => h.FirstCreateFrom == HoleCreateFrom.Lianjie);
            }

            foreach (var beam in Beams.Where(t => t.LianjieHolesCount > 1).ToList())
            {
                var lianjieHoles = beam.Holes.Where(h => h.FirstCreateFrom == HoleCreateFrom.Lianjie).ToList();
                foreach (var (replaced, partner) in FindHolePairs(lianjieHoles))
                {
                    if (!_holeOwners.TryGetValue(replaced, out var owner)) continue;

                    replaced.IsPairedChanged = true;
                    if (owner.IsStart)
                        owner.Lianjie.ReplaceStartHole(partner);
                    else
                        owner.Lianjie.ReplaceEndHole(partner);
                }
            }
        }

        private static List<(JwHole A, JwHole B)> FindHolePairs(List<JwHole> holes)
        {
            var result = new List<(JwHole, JwHole)>();
            if (holes.Count < 2) return result;

            double threshold = Math.Round(JwFileConsts.LianjieSpacing / JwFileConsts.JwScale, 2);
            var ordered = holes.OrderBy(h => h.HoleCenter).ToList();
            for (int i = 0; i < ordered.Count - 1; i++)
            {
                var h1 = ordered[i];
                var h2 = ordered[i + 1];
                double diff = Math.Abs(h2.HoleCenter - h1.HoleCenter);
                if (diff != 0 && diff < threshold)
                {
                    h1.PairedHole = h2;
                    h2.PairedHole = h1;
                    result.Add((h1, h2));
                }
            }
            return result;
        }

        #endregion
    }
}
