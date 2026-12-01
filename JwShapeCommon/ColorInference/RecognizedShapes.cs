using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon.ColorInference;

/// <summary>軸に平行な矩形（図面座標）。</summary>
public readonly record struct ShapeRect(double X1, double Y1, double X2, double Y2)
{
    public bool Contains(double x, double y, double tol) => x >= X1 - tol && x <= X2 + tol && y >= Y1 - tol && y <= Y2 + tol;
    public double Area => (X2 - X1) * (Y2 - Y1);
}

/// <summary>2026年12月1日 梁 1 本の情報（表示用）。長さ・幅は mm。端部は G/B/BG など。</summary>
public sealed record BeamInfo(string Code, double LengthMm, int WidthMm, string Start, string End, bool IsChild, bool Horizontal,
                              bool MissingEndHole, bool DroppedGExtra, bool LianjieBlocked, string DroppedAt)
{
    public bool NeedsCheck => DroppedGExtra || LianjieBlocked || MissingEndHole;
}

/// <summary>2026年12月1日 要確認・注意の 1 項目と対象の梁（RecognizedShapes.BeamInfos の番号）。</summary>
public sealed record ShapeWarning(string Kind, string Message, int[] Beams);

/// <summary>
/// 2026年12月1日 梁の芯芯寸法 1 つ（解析画面の寸法と同じ：GridDimension.SplitLayers）。
/// Horizontal＝水平梁の寸法（X 方向。A, B は X）、そうでなければ垂直梁の寸法（Y 方向。A, B は Y）。
/// High＝図の上側（水平）・右側（垂直）、そうでなければ下側・左側。Layer＝図から数えた段（0 が内側）。
/// </summary>
public sealed record DimensionSpan(bool Horizontal, bool High, int Layer, double A, double B, string Text);

/// <summary>
/// 2026年12月1日 1 回の解析で識別できた図形（自動解析の過程の表示用。図面座標）。
/// 色で強調するだけでは「同じ色のどの線が梁になったか」が分からないので、試行の解析結果から図形をそのまま取り出す。
/// 解析の途中のオブジェクトを UI スレッドへ渡さないよう、座標だけをコピーする。
/// </summary>
public sealed class RecognizedShapes
{
    /// <summary>梁（切断後の子梁と切断されていない梁）。</summary>
    public List<ShapeRect> Beams { get; } = new();

    /// <summary>
    /// 2026年12月1日 梁ごとの情報（Beams と同じ順・同じ数。推定の梁など情報が無い場合は空）。
    /// 解析画面の縮図で梁を指したときの表示と、要確認の梁の位置の表示に使う。
    /// </summary>
    public List<BeamInfo> BeamInfos { get; } = new();

    /// <summary>切断された元の梁（切断梁の生成の表示用）。</summary>
    public List<ShapeRect> ParentBeams { get; } = new();

    /// <summary>要確認・注意（対象の梁は BeamInfos の番号）。</summary>
    public List<ShapeWarning> Warnings { get; } = new();

    /// <summary>梁の芯芯寸法（withDimensions で取り出したときだけ）。</summary>
    public List<DimensionSpan> Dimensions { get; } = new();

    /// <summary>梁 i の芯芯（寸法の強調用。水平梁は X、垂直梁は Y の Start ≦ End）。BeamInfos と同じ順。</summary>
    public List<(double Start, double End)> BeamSpans { get; } = new();
    /// <summary>柱（K柱は 2 つの柱の箱）。</summary>
    public List<ShapeRect> Pillars { get; } = new();
    /// <summary>柱の本数（K柱も 1 本。Pillars は箱の数）。</summary>
    public int PillarCount { get; set; }
    /// <summary>切断の三角形（継手）。</summary>
    public List<CPoint[]> Cuttings { get; } = new();
    /// <summary>下階柱の × の 2 本の線。</summary>
    public List<(CPoint A, CPoint B)> DownPillars { get; } = new();
    /// <summary>連結（取付点から取付点まで）。</summary>
    public List<(CPoint A, CPoint B)> Lianjie { get; } = new();

    /// <summary>用途ごとの件数（表示用）。</summary>
    public int CountOf(string role) => role switch
    {
        ColorRoles.Beam => Beams.Count,
        ColorRoles.Pillar => PillarCount,
        ColorRoles.Cutting => Cuttings.Count,
        ColorRoles.DownPillar => DownPillars.Count / 2,
        ColorRoles.Lianjie => Lianjie.Count,
        _ => 0,
    };

    static CPoint P(JWPoint p) => new(p.X, p.Y);

    static bool TryRect(JwSquareBase s, out ShapeRect r)
    {
        r = default;
        if (s.TopLeft == null || s.BottomRight == null) return false;
        double x1 = Math.Min(s.TopLeft.X, s.BottomRight.X), x2 = Math.Max(s.TopLeft.X, s.BottomRight.X);
        double y1 = Math.Min(s.TopLeft.Y, s.BottomRight.Y), y2 = Math.Max(s.TopLeft.Y, s.BottomRight.Y);
        if (!(x2 > x1 || y2 > y1) || double.IsNaN(x1 + x2 + y1 + y2)) return false;
        r = new ShapeRect(x1, y1, x2, y2);
        return true;
    }

    /// <summary>
    /// 解析を終えた JwFileHandle から取り出す（失敗した項目は飛ばす）。
    /// withDimensions なら梁の芯芯寸法も（重複を除く処理が梁の数の 2 乗なので、最後のステップだけで取り出す）。
    /// </summary>
    public static RecognizedShapes From(JwFileHandle h, bool withDimensions = false)
    {
        var s = new RecognizedShapes();
        try
        {
            var beams = h.Beams.Count > 0 ? h.Beams.Where(b => !b.IsParentBeam) : h._tempBeams;
            if (withDimensions && h.Beams.Count > 0)
            {
                var list = beams.ToList();
                foreach (var (dir, horizontal) in new[] { (BeamDirectionType.Horizontal, true), (BeamDirectionType.Vertical, false) })
                {
                    var (high, low) = GridDimension.SplitLayers(list, dir);
                    for (int i = 0; i < high.Count; i++)
                        foreach (var (a, b) in high[i].Spans) s.Dimensions.Add(new DimensionSpan(horizontal, true, i, a, b, GridDimension.Text(a, b)));
                    for (int i = 0; i < low.Count; i++)
                        foreach (var (a, b) in low[i].Spans) s.Dimensions.Add(new DimensionSpan(horizontal, false, i, a, b, GridDimension.Text(a, b)));
                }
            }
            var blocked = new HashSet<JwBeam>(h.LianjieShiftBlockedBeams, ReferenceEqualityComparer.Instance);
            var gdrop = new List<int>();
            var missing = new List<int>();
            var ljBlocked = new List<int>();
            foreach (var b in beams)
            {
                if (!TryRect(b, out var r)) continue;
                int i = s.Beams.Count;
                s.Beams.Add(r);
                bool g = b.HasDroppedGExtraHole, miss = b.MissingEndHole, lj = blocked.Contains(b);
                s.BeamInfos.Add(new BeamInfo(b.BeamCode ?? "", Math.Round(b.Length), (int)Math.Round(b.SectionWidth),
                    b.StartTelosType.ToString(), b.EndTelosType.ToString(), b.IsQiegeBeam, b.DirectionType == BeamDirectionType.Horizontal,
                    miss, g, lj, g ? string.Join("/", b.DroppedGExtraHoles.Select(x => Math.Round(x))) : ""));
                s.BeamSpans.Add((Math.Min(b.StartCenter, b.EndCenter), Math.Max(b.StartCenter, b.EndCenter)));
                if (g) gdrop.Add(i);
                if (miss) missing.Add(i);
                if (lj) ljBlocked.Add(i);
            }
            foreach (var b in h.ParentQieGeBeam)
                if (TryRect(b, out var r)) s.ParentBeams.Add(r);
            if (gdrop.Count > 0)
                s.Warnings.Add(new ShapeWarning("要確認", $"G 端の追加穴を削除した梁 {gdrop.Count} 本（柱の穴と {JwFileConsts.GExtraPillarMinGap}mm 未満）", gdrop.ToArray()));
            if (ljBlocked.Count > 0)
                s.Warnings.Add(new ShapeWarning("要確認", $"連結穴を柱の先へ移せなかった梁 {ljBlocked.Count} 本（移すと梁の範囲外）", ljBlocked.ToArray()));
            if (missing.Count > 0)
                s.Warnings.Add(new ShapeWarning("注意", $"終端穴が見つからない梁 {missing.Count} 本（終端の加工は出力されません）", missing.ToArray()));

            double bw = s.Beams.Count == 0 ? 0 : s.Beams.Select(r => Math.Min(r.X2 - r.X1, r.Y2 - r.Y1)).OrderBy(x => x).ElementAt(s.Beams.Count / 2);
            var pillars = h.Pillars ?? new List<JwPillar>();
            s.PillarCount = pillars.Count;
            foreach (var p in pillars)
            {
                bool added = false;
                foreach (var block in p.Blocks ?? new List<JwBlock>())
                    if (TryRect(block, out var r)) { s.Pillars.Add(r); added = true; }
                if (added) continue;
                if (TryRect(p, out var pr)) { s.Pillars.Add(pr); continue; }
                // 箱が無い柱は柱心に梁幅の正方形
                double half = Math.Max(bw, 1e-6) / 2;
                foreach (var c in new[] { p.PointA, p.PointB }.Where(c => c != null))
                    s.Pillars.Add(new ShapeRect(c!.X - half, c.Y - half, c.X + half, c.Y + half));
            }

            foreach (var d in h.Directeds)
                if (d.Points is { Count: >= 3 } pts) s.Cuttings.Add(pts.Select(P).ToArray());

            foreach (var m in h.DownPillarMarksForPreview)
            {
                if (m.Line1?.Pone != null && m.Line1.Ptwo != null) s.DownPillars.Add((P(m.Line1.Pone), P(m.Line1.Ptwo)));
                if (m.Line2?.Pone != null && m.Line2.Ptwo != null) s.DownPillars.Add((P(m.Line2.Pone), P(m.Line2.Ptwo)));
            }

            foreach (var lj in h.LianjieSingles)
                if (lj.Start?.RealPoint != null && lj.End?.RealPoint != null) s.Lianjie.Add((P(lj.Start.RealPoint), P(lj.End.RealPoint)));
        }
        catch (Exception ex)
        {
            // 表示用なので、取り出せなかった分は諦める（解析結果には影響しない）
            JwLogging.AppLog.Warn(ex, "識別した図形を表示用に取り出せませんでした");
        }
        return s;
    }
}
