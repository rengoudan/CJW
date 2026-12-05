using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月4日 梁画面（NewJwBeamForm）で手動で穴を追加する。
    /// 追加した穴は通常の穴（JwBeam.Holes）として持つので、holeorder で加工点（JwHoleMachinings）・2D 図・CSV・3D に反映され、
    /// 29/35 の切り替えや梁の切り替えで穴を再計算しても消えない。
    /// </summary>
    public static class JwBeamManualHole
    {
        /// <summary>
        /// 1 本ごとの 2D 図（DrawToJwwwSingle）の各面の中心線の Y（図面単位）。DrawToJwwwSingle と同じ式。
        /// 上＝上フランジ（CSV 右面）、中＝ウェブ（CSV 上面）、下＝下フランジ（CSV 左面）。
        /// </summary>
        public static (double Top, double Center, double Bottom) SinglePreviewFaceY(this JwBeam beam)
        {
            const double yconst = 4;
            double fw = (int)beam.WidthType / 100d;
            double topy = yconst + 1 + fw;
            double bottomy = -yconst - 2;
            return (topy - fw / 2, -1d, bottomy - fw / 2);
        }

        /// <summary>2D 図の X 原点（梁の始点の座標）。図の X = 座標 − この値。</summary>
        public static double SinglePreviewOriginX(this JwBeam beam)
        {
            var bs = beam.jwBeamMarks.Find(t => t.IsBeamStart);
            if (bs != null) return bs.Coordinate;
            return beam.DirectionType == BeamDirectionType.Horizontal ? beam.TopLeft!.X : beam.BottomLeft!.Y;
        }

        /// <summary>手動追加した穴（HoleCreateFrom.Manual）を持つ梁か。</summary>
        public static bool HasManualHole(this JwBeam beam) =>
            beam.Holes?.Any(h => h != null && h.FirstCreateFrom == HoleCreateFrom.Manual) == true;

        /// <summary>
        /// 穴を追加して加工点を再計算する。
        /// </summary>
        /// <param name="coordinate">穴（4 穴なら中心）の梁方向の座標（水平梁は X、垂直梁は Y。図面単位）</param>
        /// <param name="kongNum">4：中心から梁方向 ±28（間距 56）の 2 列 × 上下 56 の 4 穴。2：上下 56 の 2 穴（1 列）</param>
        public static JwHole AddManualHole(this JwBeam beam, double coordinate, int kongNum, bool top, bool center, bool bottom)
        {
            var hole = new JwHole
            {
                Id = Guid.NewGuid().ToString(),
                Location = ManualHoleLocation(beam, coordinate),
                FirstCreateFrom = HoleCreateFrom.Manual,
                ChangeFrom = HoleCreateFrom.Manual,
                // addMachining：Center は ±Kongjing/2 の 2 列、AddedHole は 1 列
                HoleType = kongNum == 4 ? KongzuType.Center : KongzuType.AddedHole,
                KongNum = kongNum == 4 ? 4 : 2,
                HasTop = top,
                HasCenter = center,
                HasBottom = bottom,
                IsMachining = true,
                Beam = beam,
            };
            hole.createTBLF();
            beam.Holes.Add(hole);
            beam.holeorder();
            return hole;
        }

        /// <summary>
        /// 手動追加の穴の位置・種類（4／2穴・上中下）を変更して加工点を再計算する。
        /// 2026年12月5日：追加した穴の調整。
        /// </summary>
        public static void UpdateManualHole(this JwBeam beam, JwHole hole, double coordinate, int kongNum, bool top, bool center, bool bottom)
        {
            hole.Location = ManualHoleLocation(beam, coordinate);
            hole.KongNum = kongNum == 4 ? 4 : 2;
            hole.HoleType = kongNum == 4 ? KongzuType.Center : KongzuType.AddedHole;
            hole.HasTop = top;
            hole.HasCenter = center;
            hole.HasBottom = bottom;
            hole.createTBLF();
            beam.holeorder();
        }

        /// <summary>手動追加の穴を削除して加工点を再計算する（2026年12月5日）。</summary>
        public static void RemoveManualHole(this JwBeam beam, JwHole hole)
        {
            beam.Holes.Remove(hole);
            beam.holeorder();
        }

        private static JWPoint ManualHoleLocation(JwBeam beam, double coordinate) =>
            beam.DirectionType == BeamDirectionType.Horizontal
                ? new JWPoint(coordinate, beam.Center)
                : new JWPoint(beam.Center, coordinate);
    }
}
