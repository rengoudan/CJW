using JwCore;
using JwShapeCommon;
using JwShapeCommon.ColorInference;
using JwShapeCommon.Model;

/// <summary>
/// 2026年12月1日 自動解析の確認用（auto コマンド）。DB なしで、推定色＋試行解析で採用した設定で解析し、
/// 継手（切断標記）・切断梁・連結の件数と、継手の近接距離の調整・連結の解析方式の切り替えを表示する。
/// 比較のため、同じ設定で IsAutoParse=false（調整なし）の解析結果も出す。
/// </summary>
static class AutoCheck
{
    public static void Run(string jww, double? near)
    {
        var colors = JwFileConsts.GetJwColors();
        var styles = JwFileConsts.GetJwPenStyles();
        JwFileConsts.EWaiKongColor = colors[0];
        JwFileConsts.BeamSymbolTextColor = colors[0];
        JwFileConsts.PillarPenStyle = styles[0];
        JwFileConsts.SplitPenStyle = styles[0];
        // 顧客設定が無い図面の自動解析と同じ初期値（AutoParseSettings.NewCustomerNearSpliteMax = 5）
        JwFileConsts.NearSpliteMax = near ?? 5;
        Console.WriteLine($"# {Path.GetFileName(jww)}  継手の近接距離（設定値） {JwFileConsts.NearSpliteMax}");

        var inf = JwwColorInference.Infer(jww);
        var sym = inf.Roles.SingleOrDefault(r => r.Name == "柱符号");
        if (sym != null && sym.Color >= 0) JwFileConsts.BeamSymbolTextColor = colors.Single(c => c.ColorNumber == sym.Color);
        var start = ParseTrials.FromInference(inf, ParseTrials.FromConsts());
        ParseTrials.Apply(start);
        var model = new JwProjectPathModel { Path = jww, MainData = new JwProjectMainData(), FloorName = "T" };
        var trials = ParseTrials.Run(model, start, null, inf, null);
        Console.WriteLine($"試行解析の採用設定 {trials.Chosen}  試行 {trials.Results.Count}回  省略 {trials.SkippedReason ?? "なし"}");
        foreach (var r in trials.Results.Where(r => r.Role is ColorRoles.Cutting or ColorRoles.Lianjie))
            Console.WriteLine($"   試行 {r.Role} {r.Label}（{r.Source}）→ {r.Summary}");

        foreach (bool auto in new[] { false, true })
        {
            ParseTrials.Apply(trials.Chosen);
            var logs = new List<string>();
            void OnLog(object? s, ShowParseLogArgs e) { if (e.Msg.Contains("継手") || e.Msg.Contains("連結")) logs.Add(e.Msg); }
            GlobalEvent.GetGlobalEvent().ShowParseLogEvent += OnLog;
            var h = new JwFileHandle(model) { IsAutoParse = auto };
            try
            {
                h.ReadJwFile();
                h.FollowTheStep();
            }
            finally { GlobalEvent.GetGlobalEvent().ShowParseLogEvent -= OnLog; }

            Console.WriteLine();
            Console.WriteLine($"== IsAutoParse={auto}");
            Console.WriteLine($"   継手 {h.Directeds.Count}個  切断された梁 {h.ParentQieGeBeam.Count}本  切断梁（子梁） {h.Beams.Count(b => b.IsQiegeBeam)}本  梁 {h.Beams.Count}本");
            if (auto) Console.WriteLine($"   使った継手の近接距離 {h.NearSpliteMaxUsed}（設定値 {JwFileConsts.NearSpliteMax}）");
            Console.WriteLine($"   連結 {h.LianjieSingles.Count}件  方式 設定={JwFileConsts.LianjieParsingMethod} 使用={h.LianjieMethodUsed?.ToString() ?? "なし"}");
            foreach (var l in logs) Console.WriteLine($"   log: {l}");
        }
    }
}
