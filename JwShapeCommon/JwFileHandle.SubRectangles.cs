using System.Globalization;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月26日 FindRectangles 的收尾：去除子矩形，并固定矩形（= 梁）的顺序。
    ///
    /// 背景（09_伏 図（３）等）：图中有梁色的贯穿线（两根平行梁之间短梁的中心线，两端越过旁边的梁），
    /// 它把整根梁再切出两个子矩形，整根梁和子矩形都成为梁，中心线相同、端部重合。
    /// 同一个连结端点因此同时符合多根梁的接触，而查找接触取第一个符合的，
    /// 结果随并行识别的先后变化：连结孔在重叠的梁之间移动，CSV 每次不同。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>作为子矩形去除的矩形数</summary>
        public int ExcludedSubRectangleCount { get; private set; }

        /// <summary>坐标比较的误差（图面单位）</summary>
        private const double SubRectangleTolerance = 1e-4;

        /// <summary>矩形的外接范围。AxisAligned：四个顶点都在范围的角上（斜梁为 false）</summary>
        private readonly record struct MianBox(JWMian Mian, double X0, double X1, double Y0, double Y1, bool AxisAligned)
        {
            public static MianBox Of(JWMian m)
            {
                double x0 = m.Points.Min(p => p.X), x1 = m.Points.Max(p => p.X);
                double y0 = m.Points.Min(p => p.Y), y1 = m.Points.Max(p => p.Y);
                bool aligned = m.Points.All(p => (Near(p.X, x0) || Near(p.X, x1)) && (Near(p.Y, y0) || Near(p.Y, y1)));
                return new MianBox(m, x0, x1, y0, y1, aligned);
            }
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < SubRectangleTolerance;

        private void NormalizeRectangles()
        {
            var boxes = Mians.Select(MianBox.Of).ToList();
            var wholes = boxes.Where(IsBeamShaped).ToList();
            var kept = boxes.Where(b => !wholes.Any(w => IsSubRectangle(b, w))).ToList();

            ExcludedSubRectangleCount = boxes.Count - kept.Count;
            if (ExcludedSubRectangleCount > 0)
            {
                SendMsg($"長い梁の一部と重なる矩形 {ExcludedSubRectangleCount} 個は梁として扱いません（梁を横切る線で区切られた部分）。");
                JwLogging.AppLog.Info("長い梁に含まれる矩形を除外 {Count}件 (残り {Mians}件) file={File}",
                    ExcludedSubRectangleCount, kept.Count, LogFileName);
            }

            // 并行识别的先后每次不同，这里按位置固定顺序（左端 → 下端，同一起点时长的在前）。
            // 之后的梁、接触、同组梁号的后缀、CSV 的产品顺序都由它决定。
            Mians = kept
                .OrderBy(b => b.X0).ThenBy(b => b.Y0)
                .ThenByDescending(b => b.X1).ThenByDescending(b => b.Y1)
                .ThenBy(b => string.Join("|", b.Mian.Points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:R},{p.Y:R}"))), StringComparer.Ordinal)
                .Select(b => b.Mian)
                .ToList();
        }

        /// <summary>水平或垂直、宽度为 100/200 的细长矩形（可作为「整根梁」）</summary>
        private static bool IsBeamShaped(MianBox b)
        {
            double w = b.X1 - b.X0, h = b.Y1 - b.Y0;
            return b.AxisAligned && !Near(w, h)
                && JwFileConsts.IsKnownBeamWidth(Math.Round(Math.Min(w, h) * JwFileConsts.JwScale, 1));
        }

        /// <summary>sub 与整根梁 whole 的两条长边重合，且比它短、完全在它的长度范围内</summary>
        private static bool IsSubRectangle(MianBox sub, MianBox whole)
        {
            if (!sub.AxisAligned) return false;
            const double e = SubRectangleTolerance;
            return whole.X1 - whole.X0 > whole.Y1 - whole.Y0
                ? Near(sub.Y0, whole.Y0) && Near(sub.Y1, whole.Y1)
                  && sub.X0 >= whole.X0 - e && sub.X1 <= whole.X1 + e && sub.X1 - sub.X0 < whole.X1 - whole.X0 - e
                : Near(sub.X0, whole.X0) && Near(sub.X1, whole.X1)
                  && sub.Y0 >= whole.Y0 - e && sub.Y1 <= whole.Y1 + e && sub.Y1 - sub.Y0 < whole.Y1 - whole.Y0 - e;
        }
    }
}
