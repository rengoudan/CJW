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
        // 2026年12月10日 連結（BR8）の取付点と連結孔（勝方・敗方の幅も出す）
        string Pt(JWPoint? p) => p == null ? "-" : $"({F(p.X)},{F(p.Y)})";
        string Ep(JwPointBeam? e) => e == null ? "-" : $"{Pt(e.RealPoint)} hole={Pt(e.Hole?.Location)} hb={Desc(e.Hole?.Beam)} p={Pitch(e.Hole)}";
        foreach (var lj in h.LianjieSingles.Where(l => l.IsCreateSuccess)
                     .OrderBy(l => Math.Round(l.Start?.RealPoint?.X ?? 0, 3)).ThenBy(l => Math.Round(l.Start?.RealPoint?.Y ?? 0, 3)))
            sb.AppendLine($"L len={lj.Length:0} S={Ep(lj.Start)} E={Ep(lj.End)}");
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

        // 2026年12月10日 連結孔のある 200 幅の梁（勝方 200）の CSV と伏図（下F）の孔
        foreach (var b in h.Beams.Where(b => !b.IsParentBeam && b.WidthType == BeamWidthType.W200
                                             && b.Holes.Any(x => x.FirstCreateFrom == HoleCreateFrom.Lianjie)))
        {
            try
            {
                b.holeorder();
                sb.AppendLine($"== CSV200 {b.DirectionType} c={F(b.Center)}");
                sb.Append(b.ToProcessCsv());
                foreach (var e in b.DrawBeamWithHoleToJww(false).OfType<JwwHelper.JwwEnko>().OrderBy(e => Math.Round(e.m_start_y, 3)).ThenBy(e => Math.Round(e.m_start_x, 3)))
                    sb.AppendLine($"   F ({F(e.m_start_x)},{F(e.m_start_y)})");
            }
            catch (Exception ex) { sb.AppendLine($"== CSV200 error {ex.Message}"); }
        }

        // 2026年12月10日 階の CSV の序号：CSV 対象外の梁があっても連続していること（2 本目を対象外にして確認）
        try
        {
            var canvas = h.jwCanvas ?? h.CreateCanvas();
            canvas.JwProjectSubData ??= new JwProjectSubData { FloorName = "T" };
            var csvBeams = canvas.Beams.Where(b => !b.IsParentBeam).ToList();
            foreach (var b in canvas.Beams) b.holeorder();
            if (csvBeams.Count > 1) csvBeams[1].HasCsv = false;
            var nums = canvas.ToProcessCsv().Split("\r\n")
                .Where(l => l.Length > 5 && l[..4].All(char.IsDigit) && l[4] == ',').Select(l => l[..4]).ToList();
            sb.AppendLine($"== SEQ beams={canvas.Beams.Count} rows={nums.Count} {string.Join(" ", nums)}");
            // 一括出力「まとめる／続ける」：同じ階を 2 回つないで、連番が続き・ファイル頭が 1 回だけであること
            var joined = canvas.ToProcessCsv(1, true, out int n1) + canvas.ToProcessCsv(n1, false, out int n2);
            var jn = joined.Split("\r\n").Where(l => l.Length > 5 && l[..4].All(char.IsDigit) && l[4] == ',').Select(l => int.Parse(l[..4])).ToList();
            bool seqOk = jn.SequenceEqual(Enumerable.Range(1, jn.Count));
            sb.AppendLine($"== SEQ2 next={n1},{n2} rows={jn.Count} first={jn.FirstOrDefault()} last={jn.LastOrDefault()} continuous={seqOk} headers={joined.Split("\r\n").Count(l => l == "CBF V2.0")}");
        }
        catch (Exception ex) { sb.AppendLine($"== SEQ error {ex.Message}"); }

        if (outPath != null) File.WriteAllText(outPath, sb.ToString());
        Console.Write(sb.ToString().Split('\n')[0] + "\n");
        var widths = h.Beams.GroupBy(Desc).Select(g => $"{g.Key}:{g.Count()}");
        Console.WriteLine("  widths " + string.Join(" ", widths));
    }

    // 変更前は幅のプロパティが無いので、反射で読む（あれば）
    // 変更前は PairPitch が無いので反射で読む
    static string Pitch(JwHole? h)
    {
        var p = h == null ? null : typeof(JwHole).GetProperty("PairPitch");
        return p == null ? "-" : Convert.ToDouble(p.GetValue(h)).ToString("0");
    }

    static string Desc(JwBeam? b)
    {
        if (b == null) return "-";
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
