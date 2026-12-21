using System;
using System.Collections.Generic;

namespace JwBeam3D.Building
{
    /// <summary>
    /// 2026年11月27日 建物全体の 3D 表示に渡すデータ（業務データから変換済みの実寸 mm）。
    /// 平面座標は各階の図面座標 × 縮尺（＝実寸）。階どうしの原点は一致しないことがあるので、
    /// 表示時に階ごとの平行移動（FloorOffset）を加えて揃える。
    /// 高さ方向の約束：設計図に描かれた梁＝H 形鋼の右面（上フランジ上面）。
    ///   柱の下端＝その階の梁の右面、柱の上端＝上の階の梁の左面（下フランジ下面、上階の図の叉線の位置）。
    /// </summary>
    public sealed class BuildingBeam
    {
        public string Id { get; init; } = "";
        public string Code { get; init; } = "";
        /// <summary>材軸の中心線の両端（実寸 mm、階の図面座標系）。</summary>
        public double X0 { get; init; }
        public double Y0 { get; init; }
        public double X1 { get; init; }
        public double Y1 { get; init; }
        /// <summary>true＝水平梁（材軸が X 方向）、false＝垂直梁（材軸が Y 方向）。</summary>
        public bool Horizontal { get; init; }
        public SteelSize Size { get; init; } = BuildingDefaults.BeamSize;
        public double Length => Math.Sqrt((X1 - X0) * (X1 - X0) + (Y1 - Y0) * (Y1 - Y0));

        /// <summary>
        /// 2026年11月27日 穴（梁の CSV を BeamGeometry.Place で配置したもの＝単梁の 3D・加工機と同じ値）。
        /// 局所座標：X＝先端（X0,Y0 側＝図面で X／Y の小さい端）からの距離、Y＝横方向、Z＝梁下端からの高さ。
        /// </summary>
        public IReadOnlyList<PlacedHole> Holes { get; init; } = Array.Empty<PlacedHole>();

        /// <summary>穴を作れなかった理由（なければ null）。</summary>
        public string? HoleError { get; init; }
    }

    public sealed class BuildingPillar
    {
        public string Id { get; init; } = "";
        public string Code { get; init; } = "";
        public bool IsK { get; init; }
        /// <summary>竖柱 A の中心（単柱はこれのみ）。実寸 mm。</summary>
        public double AX { get; init; }
        public double AY { get; init; }
        /// <summary>竖柱 B の中心（K 柱のみ。単柱は A と同じ）。</summary>
        public double BX { get; init; }
        public double BY { get; init; }
        public double CX => (AX + BX) / 2;
        public double CY => (AY + BY) / 2;
    }

    public sealed class BuildingFloor
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public List<BuildingBeam> Beams { get; } = new();
        public List<BuildingPillar> Pillars { get; } = new();
        /// <summary>この階の図にある叉線（下の階の柱が当たる位置）の中心。実寸 mm。</summary>
        public List<(double X, double Y)> DownMarks { get; } = new();
        /// <summary>2026年11月27日 連接線（ブレース）。始点・終点はこの階の梁の左面（下フランジ下面）の高さ。</summary>
        public List<BuildingLink> Links { get; } = new();
        /// <summary>2026年12月8日 金物（B・BG）。梁のウェブの片側に 1 個ずつ（表と裏で対）。</summary>
        public List<BuildingFitting> Fittings { get; } = new();
    }

    public enum FittingKind { B, BG }

    /// <summary>
    /// 2026年12月8日 金物 1 個（docs/b-bg-fittings.svg）。
    /// B：底板（4 穴）をウェブに当て、中リブが上下フランジの間を通る。柱・束の位置と、同じ向きの梁の分割位置に表裏で B＋B。
    /// BG：B と同じ形で中リブだけ外へ長く、その 2 穴を敗方（端が当たる梁）のウェブの穴に合わせる。
    ///     T 形＝敗方側 BG＋裏 B、十字＝BG＋BG。
    /// </summary>
    public sealed class BuildingFitting
    {
        public string Id { get; init; } = "";
        public FittingKind Kind { get; init; }
        /// <summary>接合の中心（実寸 mm、階の図面座標系）。取り付く梁の中心線上。</summary>
        public double X { get; init; }
        public double Y { get; init; }
        /// <summary>金物が付く側（ウェブから見た外向き）。(0,±1)＝水平梁の上下、(±1,0)＝垂直梁の左右。</summary>
        public int Nx { get; init; }
        public int Ny { get; init; }
        /// <summary>取り付く梁（勝方）の Id。分割前の親梁の Id のことがあるので、表示側で位置からも探す。</summary>
        public string BeamId { get; init; } = "";
        /// <summary>同じ向きの梁の分割位置（中リブが継ぎ目に来る）。</summary>
        public bool IsSplit { get; init; }
    }

    public sealed class BuildingLink
    {
        public string Id { get; init; } = "";
        /// <summary>始点・終点（実寸 mm、階の図面座標系）。</summary>
        public double X0 { get; init; }
        public double Y0 { get; init; }
        public double X1 { get; init; }
        public double Y1 { get; init; }
        /// <summary>保存されている長さ mm（表示用）。</summary>
        public double Length { get; init; }
    }

    /// <summary>階の図面座標 → 全体座標の平行移動。</summary>
    public sealed class FloorOffset
    {
        public double Dx { get; set; }
        public double Dy { get; set; }
        /// <summary>どう決めたか（画面表示用）。</summary>
        public string Method { get; set; } = "";
        /// <summary>手動で調整した値か。</summary>
        public bool IsManual { get; set; }
    }

    public sealed class BuildingViewOptions
    {
        /// <summary>階高：その階の梁天端（右面）から上の階の梁天端まで（mm）。</summary>
        public double FloorHeight { get; set; } = BuildingDefaults.FloorHeight;
        /// <summary>表示だけの層間の追加距離（分解表示）。柱もその分伸ばす。</summary>
        public double Explode { get; set; }
        /// <summary>表示する階の Id（null なら全階）。</summary>
        public ISet<string>? VisibleFloors { get; set; }
        /// <summary>柱と上階の叉線の一致判定の許容差（mm）。</summary>
        public double MatchTolerance { get; set; } = BuildingDefaults.MatchTolerance;
        /// <summary>梁の穴を表示するか。</summary>
        public bool ShowHoles { get; set; } = true;
        /// <summary>連接線を表示するか。</summary>
        public bool ShowLinks { get; set; } = true;
        /// <summary>金物（B・BG）を表示するか。</summary>
        public bool ShowFittings { get; set; } = true;
    }

    /// <summary>
    /// 2026年12月8日 金物の表示寸法（mm）。docs/b-bg-fittings.svg の比率と、穴の規則（56 ピッチ、G 端 35）から決めた表示用の値。
    /// </summary>
    public static class FittingDefaults
    {
        public const double BaseWidth = 100;     // 底板の幅（材軸方向）
        public const double BaseThickness = 6;   // 底板の厚さ
        public const double CapWidth = 116;      // 上下の板の幅（材軸方向）
        public const double CapThickness = 8;    // 上下の板の厚さ
        public const double RibThickness = 6;    // 中リブの厚さ
        public const double MaxDepth = 42;       // ウェブ面から外への出（フランジの内側に収める）
        public const double FlangeClearance = 5; // フランジ縁から金物の先までの控え
        public const double BoltPitch = 56;      // 穴の間隔（縦・横とも）
        public const double BoltHeadRadius = 13;
        public const double BoltHeadHeight = 10;
        public const double BoltShankRadius = 8;  // 2026年12月21日 分解表示のボルト軸（M16）
        public const double GEdge = 35;          // 敗方の端面から G 穴まで／G 穴からリブ先端まで
        public const double DefaultGap = 5;      // 勝方のフランジ縁と敗方の端面の隙間（敗方が見つからないとき）
        public const double HostTolerance = 60;  // 取り付く梁を位置から探すときの材軸方向の許容差
    }

    public static class BuildingDefaults
    {
        /// <summary>CSV 出力と同じ既定の鋼材（JwBeam.ToProcessCsv）。</summary>
        public static readonly SteelSize BeamSize = SteelSize.Parse("H-200x100x5.5x8")!;
        /// <summary>2026年12月1日 幅 200 の梁の既定（CSV 出力と同じ）。</summary>
        public static readonly SteelSize Beam200Size = SteelSize.Parse("H-200x200x8x12")!;
        public const double FloorHeight = 2000;
        public const double PostSize = 100;   // □-100
        public const double BraceSize = 50;   // □-50
        public const double LinkRadius = 14;  // 連接線の表示太さ（半径。全体表示でも見えるよう実物より太め）
        public const double MatchTolerance = 150;
        public const double GridTolerance = 50;
    }
}
