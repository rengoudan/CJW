using JwCore;
using JwShapeCommon;
using JwShapeCommon.ColorInference;
using JwShapeCommon.Model;
using System.Text;

/// <summary>
/// 2026年12月1日 梁の幅対応の確認用（beams コマンド）。DB なしで、推定色＋試行解析で採用した設定で解析し、
/// 梁ごとの幅・端部・孔・接触を決まった順で出力する（変更前後の出力を diff して比較する）。
/// </summary>
static class BeamDump
{
    public static void Run(string jww, string? outPath)
    {
        var colors = JwFileConsts.GetJwColors();
        var styles = JwFileConsts.GetJwPenStyles();
        JwFileConsts.EWaiKongColor = colors[0];
        JwFileConsts.BeamSymbolTextColor = colors[0];
        JwFileConsts.PillarPenStyle = styles[0];
        JwFileConsts.SplitPenStyle = styles[0];
        var inf = JwwColorInference.Infer(jww);
        var sym = inf.Roles.SingleOrDefault(r => r.Name == "柱符号");
        if (sym != null && sym.Color >= 0) JwFileConsts.BeamSymbolTextColor = colors.Single(c => c.ColorNumber == sym.Color);
        var start = ParseTrials.FromInference(inf, ParseTrials.FromConsts());
        ParseTrials.Apply(start);
        var model = new JwProjectPathModel { Path = jww, MainData = new JwProjectMainData(), FloorName = "T" };
        var trials = ParseTrials.Run(model, start, null, inf, null);
        ParseTrials.Apply(trials.Chosen);

        var h = new JwFileHandle(model);
        h.ReadJwFile();
        h.FollowTheStep();
        h.CreateCanvas();
        h.CreateData();

        var sb = new StringBuilder();
        string F(double v) => Math.Round(v * JwFileConsts.JwScale, 1).ToString("0.0");
        sb.AppendLine($"# {Path.GetFileName(jww)} beams={h.Beams.Count} touches={h.Touchs.Count} links={h.AllLinkPart.Count}");
        foreach (var b in h.Beams.OrderBy(b => b.DirectionType).ThenBy(b => Math.Round(b.Center, 3)).ThenBy(b => Math.Round(b.StartCenter, 3)))
        {
            sb.AppendLine($"B {b.DirectionType} c={F(b.Center)} sc={F(b.StartCenter)} ec={F(b.EndCenter)} len={b.Length:0.0} W={Desc(b)} " +
                          $"st={b.StartTelosType} et={b.EndTelosType} gtb={(int)b.BaiFangGTBDistance} code={b.BeamCode}");
            foreach (var hole in b.Holes.OrderBy(x => Math.Round(x.Location.X, 4)).ThenBy(x => Math.Round(x.Location.Y, 4)))
                sb.AppendLine($"   H {hole.FirstCreateFrom} ({F(hole.Location.X)},{F(hole.Location.Y)})");
        }
        foreach (var t in h.Touchs.OrderBy(t => Math.Round(t.JieChuPoint.X, 4)).ThenBy(t => Math.Round(t.JieChuPoint.Y, 4)))
            sb.AppendLine($"T ({F(t.JieChuPoint.X)},{F(t.JieChuPoint.Y)}) win={Desc(t.WinnerBeam)} lose={Desc(t.LoserBeam)} " +
                          $"g=({F(t.BFJwHoleG.Location.X)},{F(t.BFJwHoleG.Location.Y)})");
        foreach (var bd in h._beamdatas.OrderBy(x => x.BeamCode))
            sb.AppendLine($"D {bd.BeamCode} len={bd.Length:0.0} {WidthOfData(bd)}");

        // 幅ごとに 1 本：CSV と単独梁プレビュー（DrawToJwwwSingle）の縦の範囲
        foreach (var b in h.Beams.Where(b => !b.IsParentBeam && b.StartTelosType == KongzuType.G).GroupBy(b => b.WidthType).Select(g => g.First()))
        {
            try
            {
                b.holeorder();
                sb.AppendLine($"== CSV W={(int)b.WidthType} {b.BeamCode}");
                sb.Append(b.ToProcessCsv());
                var ys = b.DrawToJwwwSingle().OfType<JwwHelper.JwwSen>().SelectMany(s => new[] { s.m_start_y, s.m_end_y }).ToList();
                sb.AppendLine($"== preview W={(int)b.WidthType} lines y {ys.Min():0.##}..{ys.Max():0.##}");
            }
            catch (Exception ex) { sb.AppendLine($"== W={(int)b.WidthType} {b.BeamCode} error {ex.Message}"); }
        }

        if (outPath != null) File.WriteAllText(outPath, sb.ToString());
        Console.Write(sb.ToString().Split('\n')[0] + "\n");
        var widths = h.Beams.GroupBy(Desc).Select(g => $"{g.Key}:{g.Count()}");
        Console.WriteLine("  widths " + string.Join(" ", widths));
    }

    // 変更前は幅のプロパティが無いので、反射で読む（あれば）
    static string Desc(JwBeam b)
    {
        var p = typeof(JwBeam).GetProperty("SectionWidth") ?? (System.Reflection.MemberInfo?)typeof(JwBeam).GetField("SectionWidth") as System.Reflection.PropertyInfo;
        var f = typeof(JwBeam).GetField("SectionWidth");
        object? v = p?.GetValue(b) ?? f?.GetValue(b);
        return v == null ? "?" : Convert.ToDouble(v).ToString("0");
    }

    static string WidthOfData(JwBeamData d)
    {
        var p = typeof(JwBeamData).GetProperty("SectionWidth");
        return p == null ? "" : "W=" + Convert.ToDouble(p.GetValue(d)).ToString("0");
    }
}
