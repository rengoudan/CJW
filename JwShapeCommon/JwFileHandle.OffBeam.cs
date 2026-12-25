using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 图面范围外（凡例等）图形的排除。2026年12月26日
    ///
    /// 图纸的说明栏里会用与真实构件相同的颜色、形状画出示意图形（「印はＫ型フレームを示す」「印は鉄骨現場継手位置を示す」等），
    /// 只按颜色和形状识别时会被当成柱、切断标记、下階柱。真实的构件必在梁上或紧挨着梁，因此按与梁的距离排除：
    ///   · 柱        ：全部柱心离所有梁都超过 OffBeamDistance
    ///   · 切断标记  ：没有切到任何梁，且标记点离所有梁都超过 OffBeamDistance（离梁近但没切到的保留，便于发现漏切）
    ///   · 下階柱标记：中心离所有梁都超过 OffBeamDistance
    ///   · 有排除时，画布范围也不再计入远离梁的点
    /// 防止误删：没有识别出梁，或要排除的柱超过 OffBeamMaxRatio 时（更可能是梁没识别全），什么都不排除，只给出警告。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>离梁多远（实际尺寸 mm）视为图面范围外。实测：真实的柱 ≤ 3mm，凡例 ≥ 11,000mm</summary>
        public const double OffBeamDistance = 300;

        /// <summary>要排除的件数占比超过此值时不排除</summary>
        public const double OffBeamMaxRatio = 0.3;

        /// <summary>作为图面范围外排除的柱数</summary>
        public int ExcludedPillarCount { get; private set; }

        /// <summary>作为图面范围外排除的切断标记数</summary>
        public int ExcludedCuttingCount { get; private set; }

        /// <summary>作为图面范围外排除的下階柱标记数</summary>
        public int ExcludedDownPillarCount { get; private set; }

        /// <summary>判断为梁没识别全，本图不做排除</summary>
        private bool _offBeamExclusionSuspended;

        private void ExcludeOffBeamShapes()
        {
            ExcludedPillarCount = ExcludedCuttingCount = 0;
            _offBeamExclusionSuspended = _tempBeams.Count == 0;
            if (_offBeamExclusionSuspended) return;

            var pillars = Pillars ?? new List<JwPillar>();
            var offPillars = pillars.Where(IsOffBeam).ToList();
            if (offPillars.Count > pillars.Count * OffBeamMaxRatio)
            {
                _offBeamExclusionSuspended = true;
                SendMsg($"【注意】梁から {OffBeamDistance:0}mm 以上離れた柱が {offPillars.Count}/{pillars.Count}本 あります。梁が正しく識別されていない可能性があるため、図面範囲外の除外は行いません");
                JwLogging.AppLog.Warn("梁から離れた柱が多いため除外しない {Off}/{Total} file={File}", offPillars.Count, pillars.Count, LogFileName);
                return;
            }

            var offCuttings = Directeds.Where(IsOffBeam).ToList();
            if (offPillars.Count == 0 && offCuttings.Count == 0) return;

            if (offPillars.Count > 0) RemovePillars(offPillars);
            Directeds = Directeds.Except(offCuttings, ReferenceEqualityComparer.Instance).Cast<JwDirected>().ToList();
            ExcludedPillarCount = offPillars.Count;
            ExcludedCuttingCount = offCuttings.Count;
            RemoveOffBeamCanvasPoints();

            SendMsg($"図面範囲外（凡例など）の柱 {offPillars.Count}・継手 {offCuttings.Count} を除外しました");
            JwLogging.AppLog.Info("図面範囲外を除外 柱 {Pillars} 継手 {Cuttings} file={File}", offPillars.Count, offCuttings.Count, LogFileName);
        }

        private string? OffBeamSummary() =>
            _offBeamExclusionSuspended && _tempBeams.Count > 0 ? "⚠ 梁から離れた柱が多いため除外なし"
            : ExcludedPillarCount + ExcludedCuttingCount == 0 ? null
            : $"図面範囲外の柱 {ExcludedPillarCount}・継手 {ExcludedCuttingCount} を除外";

        /// <summary>从柱列表与各柱数中去掉（各柱数的算法与识别时相同）</summary>
        private void RemovePillars(List<JwPillar> off)
        {
            bool byLine = JwFileConsts.PillarDrawingMethod == PillarDrawingMethod.Line;
            Pillars = Pillars.Except(off, ReferenceEqualityComparer.Instance).Cast<JwPillar>().ToList();
            SinglePillarCount = byLine
                ? Pillars.Count(t => t.BaseType == PillarBaseType.SinglePillar)
                : Pillars.Count(t => t.Blocks.Count(q => q.Iszhengfangxing) == 1);
            KPillarCount = Pillars.Count(t => t.BaseType == PillarBaseType.KPillar);
            if (!byLine) PillarCount -= off.Count; // 线模式下不统计 PillarCount
        }

        /// <summary>下階柱标记中去掉图面范围外的（范围外的标记本来就不在梁上，不影响孔和部材）</summary>
        private List<JwDownPillarMark> WithoutOffBeam(List<JwDownPillarMark> marks)
        {
            ExcludedDownPillarCount = 0;
            if (_offBeamExclusionSuspended) return marks;
            var kept = marks.Where(m => !IsOffBeam(m.CenterPoint)).ToList();
            int off = marks.Count - kept.Count;
            if (off == 0 || off > marks.Count * OffBeamMaxRatio) return marks;

            ExcludedDownPillarCount = off;
            SendMsg($"図面範囲外（凡例など）の下階柱 {off} を除外しました");
            JwLogging.AppLog.Info("図面範囲外を除外 下階柱 {Count} file={File}", off, LogFileName);
            return kept;
        }

        /// <summary>
        /// 画布范围只保留梁和保留下来的柱附近的点。除了被排除的柱色图形，与梁同色但没有构成梁的线（图面下方的表格框等）也会撑大画布。
        /// 只影响画布范围，不影响识别结果；没有任何排除的图纸不会执行到这里，范围与以前相同。
        /// </summary>
        private void RemoveOffBeamCanvasPoints()
        {
            var keptCenters = (Pillars ?? new List<JwPillar>()).SelectMany(PillarCenters).ToList();
            double limit = OffBeamDistance / JwFileConsts.JwScale;
            bool NearKeptPillar(JWPoint p) => keptCenters.Any(c => Math.Abs(c.X - p.X) <= limit && Math.Abs(c.Y - p.Y) <= limit);

            JwAllPoints.RemoveAll(p => IsOffBeam(p) && !NearKeptPillar(p));
        }

        private bool IsOffBeam(JwPillar pillar)
        {
            var centers = PillarCenters(pillar).ToList();
            return centers.Count > 0 && centers.All(IsOffBeam);
        }

        private bool IsOffBeam(JwDirected mark) =>
            mark.DirectPoint is not null
            && !_tempBeams.Any(b => b.QieGePoints.Any(p => ReferenceEquals(p, mark.DirectPoint)))
            && IsOffBeam(mark.DirectPoint);

        /// <summary>离所有梁的外形都超过 OffBeamDistance</summary>
        private bool IsOffBeam(JWPoint p)
        {
            double limit = OffBeamDistance / JwFileConsts.JwScale;
            foreach (var b in _tempBeams)
            {
                double dx = Math.Max(0, Math.Max(b.TopLeft!.X - p.X, p.X - b.TopRight!.X));
                double dy = Math.Max(0, Math.Max(b.BottomLeft!.Y - p.Y, p.Y - b.TopLeft.Y));
                if (dx * dx + dy * dy <= limit * limit) return false;
            }
            return true;
        }

        /// <summary>柱心。solid 识别的柱不填 CenterPoints（HasBeam 也因此不可用），所以取 PointA / PointB / CenterPoint</summary>
        private static IEnumerable<JWPoint> PillarCenters(JwPillar pillar)
        {
            foreach (var p in new[] { pillar.PointA, pillar.PointB, pillar.CenterPoint })
            {
                if (p is not null) yield return p;
            }
        }
    }
}
