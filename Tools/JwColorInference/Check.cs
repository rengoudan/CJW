using System.Diagnostics;
using JwShapeCommon.ColorInference;
using JwCore;
using JwData;
using JwServices;
using JwShapeCommon;
using JwShapeCommon.Jwbase;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// 推定結果の検証：
///   [A] 推定した色 vs DB の顧客設定（人が設定した色）
///   [B] 推定した色で実際の解析（JwFileHandle）を回した結果 vs 顧客設定で回した結果 vs DB に保存された解析結果
/// </summary>
static class Check
{
    static readonly bool Verbose = Environment.GetEnvironmentVariable("JWINF_VERBOSE") == "1";
    static Check() { if (Verbose) JwLogging.AppLog.Init("JwColorInference"); }
    public sealed record Truth(int Beam, int Pillar, int Split, int DownPillar, int Lianjie, int Text,
        PillarDrawingMethod PillarMethod, PillarDrawingMethod SplitMethod, JwCustDesignConstData Raw, JwProjectSubData Sub, JwProjectMainData Main,
        Dictionary<string, int> DbCounts);

    public static Truth LoadTruth(string db, string project, string floor)
    {
        var copy = Path.Combine(Path.GetTempPath(), $"jwcolor_{Guid.NewGuid():N}.db");
        File.Copy(db, copy);
        try
        {
            using var ctx = new JwDataContext(new DbContextOptionsBuilder<JwDataContext>()
                .UseSqlite($"Data Source={copy}", x => x.UseNetTopologySuite()).Options);
            var main = ctx.JwProjectMainDatas.Single(m => m.ProjectName == project);
            var sub = ctx.JwProjectSubDatas.Single(s => s.FloorName == floor && s.JwProjectMainDataId == main.Id);
            var c = ctx.JwCustDesignConstDatas.Single(x => x.JwCustomerDataId == main.JwCustomerDataId);
            var counts = new Dictionary<string, int>
            {
                ["梁"] = ctx.JwBeamDatas.Count(x => x.JwProjectSubDataId == sub.Id),
                ["柱"] = ctx.JwPillarDatas.Count(x => x.JwProjectSubDataId == sub.Id),
                ["切断"] = ctx.JwCuttings.Count(x => x.JwProjectSubDataId == sub.Id),
                ["下階柱"] = ctx.JwDownPillarDatas.Count(x => x.JwProjectSubDataId == sub.Id),
                ["連結"] = ctx.JwLianjieDatas.Count(x => x.JwProjectSubDataId == sub.Id),
            };
            return new Truth(c.BeamParseColorNumber, c.BeamPillarParseColor, c.BeamSplitParseColor, c.DownPillarColorNumber, c.LianjieColorNumber,
                c.BeamSymbolTextColorNumber, c.PillarDrawingMethod, c.SplitDrawingMethod, c, sub, main, counts);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { File.Delete(copy); } catch { }
        }
    }

    public static (int ok, int total) Run(string jww, Truth t, JwwColorInference inf)
    {
        int ok = 0, total = 0;
        Console.WriteLine("  [A] 推定 vs 顧客設定");
        void Cmp(string role, int truth, string? truthMethod = null, bool scored = true)
        {
            var r = inf.Roles.Single(x => x.Name == role);
            // DB の結果が 0 件なら、その色は実質使われていない。柱符号は DB に件数が無いので参考表示のみ
            bool used = scored && (!t.DbCounts.TryGetValue(role, out var n) || n > 0);
            bool same = r.Color == truth;   // 色で判定（描き方の違いは [B] の解析結果で確認する）
            string mark = !scored ? "参考" : !used ? "対象外" : same ? "一致" : "不一致";
            if (used) { total++; if (same) ok++; }
            Console.WriteLine($"    [{mark}] {role,-4} 推定 {Fmt(r.Color)}{(r.Method == null ? "" : "/" + r.Method)}  設定 {Fmt(truth)}{(truthMethod == null ? "" : "/" + truthMethod)}" +
                              $"  確信度 {r.Confidence:0.00}  {r.Evidence}{(used ? "" : $"（DB の解析結果 {role} 0 件）")}");
        }
        Cmp("梁", t.Beam);
        Cmp("柱", t.Pillar, t.PillarMethod.ToString());
        Cmp("切断", t.Split, t.SplitMethod.ToString());
        Cmp("下階柱", t.DownPillar);
        Cmp("連結", t.Lianjie);
        Cmp("柱符号", t.Text, scored: false);

        Console.WriteLine("  [B] 解析結果の件数（DB 保存値 / 顧客設定で今回解析 / 推定色で今回解析）");
        var withTruth = Parse(jww, t, null);
        var withInf = Parse(jww, t, inf);
        foreach (var k in t.DbCounts.Keys)
        {
            string a = withTruth.TryGetValue(k, out var x) ? x.ToString() : "err", b = withInf.TryGetValue(k, out var y) ? y.ToString() : "err";
            Console.WriteLine($"    {(a == b && a != "err" ? "一致  " : "相違  ")}{k,-4} {t.DbCounts[k],4} / {a,4} / {b,4}");
        }
        if (withTruth.ContainsKey("error") || withInf.ContainsKey("error")) Console.WriteLine("    解析中に例外: " + LastError);
        return (ok, total);
    }

    static string Fmt(int c) => c < 0 ? "なし" : c.ToString();
    static string? LastError;

    public static void ApplyConstsPublic(Truth t) => ApplyConsts(t, null);

    static void ApplyConsts(Truth t, JwwColorInference? inf)
    {
        var colors = JwFileConsts.GetJwColors();
        var styles = JwFileConsts.GetJwPenStyles();
        JwColor Col(int n) => colors.SingleOrDefault(x => x.ColorNumber == n) ?? colors[0];
        int R(string role, int truth) => inf == null ? truth : inf.Roles.Single(x => x.Name == role).Color;
        PillarDrawingMethod M(string role, PillarDrawingMethod truth)
        {
            if (inf == null) return truth;
            var m = inf.Roles.Single(x => x.Name == role).Method;
            return m == null ? truth : Enum.Parse<PillarDrawingMethod>(m);
        }
        var c = t.Raw;
        JwFileConsts.BeamParseColor = Col(R("梁", c.BeamParseColorNumber));
        JwFileConsts.BeamSymbolTextColor = Col(R("柱符号", c.BeamSymbolTextColorNumber));
        JwFileConsts.BeamSplitParseColor = Col(R("切断", c.BeamSplitParseColor));
        JwFileConsts.BeamPillarParseColor = Col(R("柱", c.BeamPillarParseColor));
        JwFileConsts.PillarPenStyle = styles.Single(x => x.StyleNumber == c.PillarPenStyle);
        JwFileConsts.SplitPenStyle = styles.Single(x => x.StyleNumber == c.SplitPenStyle);
        JwFileConsts.BRParseColore = R("下階柱", c.DownPillarColorNumber);
        JwFileConsts.LianjieParseColor = Col(R("連結", c.LianjieColorNumber));
        JwFileConsts.NearSpliteMax = c.NearSpliteMax;
        JwFileConsts.Gjianju200 = c.Gap200;
        JwFileConsts.LianjieParsingMethod = c.LianjieParsingMethod;
        JwFileConsts.PillarDrawingMethod = M("柱", c.PillarDrawingMethod);
        JwFileConsts.SpliteDrawingMethod = M("切断", c.SplitDrawingMethod);
        JwFileConsts.LjCompentType = t.Sub.LianjieCompentType;
        JwFileConsts.Ktype = t.Sub.KPillarType;
        JwFileConsts.MinimalStrategy = t.Sub.MinimalStrategy;
        JwFileConsts.EWaiKongColor = colors[0];
    }

    /// <summary>
    /// 2026年11月29日 試行解析（ParseTrials）の確認：顧客設定から始める場合と、顧客設定なし（推定から始める）場合。
    /// </summary>
    public static void Trial(string jww, Truth t, JwwColorInference inf)
    {
        var c = t.Raw;
        var saved = new TrialSettings(c.BeamParseColorNumber, c.BeamPillarParseColor, c.PillarDrawingMethod, c.BeamSplitParseColor, c.SplitDrawingMethod,
                                      c.DownPillarColorNumber, c.LianjieColorNumber, c.LianjieParsingMethod);
        var model = new JwProjectPathModel { Path = jww, MainData = t.Main, FloorName = t.Sub.FloorName };
        foreach (var (title, useSaved) in new[] { ("顧客設定から開始", true), ("顧客設定なし（推定から開始）", false) })
        {
            ApplyConsts(t, useSaved ? null : inf);
            var notes = new List<string>();
            // 顧客設定から始める場合も、画面と同じく図面に根拠の無い項目は推定値に差し替える（ParseTrials.StartFrom）
            var start = useSaved ? ParseTrials.StartFrom(saved, inf, ParseTrials.FromConsts(), notes) : ParseTrials.FromConsts();
            ParseTrials.Apply(start);
            var sw = Stopwatch.StartNew();
            var trials = ParseTrials.Run(model, start, useSaved ? saved : null, inf, Verbose ? new ConsoleProgress() : null);
            Console.WriteLine($"  [{title}] 開始 {Fmt(start)} → 採用 {Fmt(trials.Chosen)}  （{trials.Results.Count} 回 {sw.ElapsedMilliseconds}ms）{trials.SkippedReason}{trials.FallbackReason}");
            foreach (var n in notes) Console.WriteLine($"    ※ {n}");
            foreach (var r in trials.Results)
            {
                bool adopted = r.IsAdoptedIn(trials.Chosen);
                Console.WriteLine($"    {(adopted ? "★" : "　")} {r.Role,-4} {r.Label,-18} {r.Summary,-28} {r.ElapsedMs,5}ms  {r.Source}");
            }
        }
    }

    static string Fmt(TrialSettings s) => $"梁 {s.Beam} 柱 {ParseTrials.Name(s.Pillar, s.PillarMethod)} 切断 {ParseTrials.Name(s.Cutting, s.CuttingMethod)} 下階柱 {ParseTrials.Name(s.DownPillar, null)} 連結 {ParseTrials.Name(s.Lianjie, null)}/{TrialSettings.LianjieMethodName(s.LianjieMethod)}";

    static Dictionary<string, int> Parse(string jww, Truth t, JwwColorInference? inf)
    {
        ApplyConsts(t, inf);
        try
        {
            var h = new JwFileHandle(new JwProjectPathModel { Path = jww, MainData = t.Main, FloorName = t.Sub.FloorName });
            h.ReadJwFile();
            h.FollowTheStep();
            h.CreateCanvas();
            h.CreateData();
            return new Dictionary<string, int>
            {
                ["梁"] = h._beamdatas.Count, ["柱"] = h._beampillarDatas.Count, ["切断"] = h._cuttingDatas.Count,
                ["下階柱"] = h._downPillarDatas.Count, ["連結"] = h._lianjieDatas.Count,
            };
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();
            return new Dictionary<string, int> { ["error"] = 1 };
        }
    }
}

/// <summary>試行解析の進み具合を標準エラーに出す（環境変数 JWINF_VERBOSE=1 のとき。止まった試行を特定する用）。</summary>
sealed class ConsoleProgress : IProgress<string>
{
    public void Report(string value) => Console.Error.WriteLine($"      … {value}");
}

/// <summary>
/// 2026年11月29日 指定した色で 1 回解析する（parse コマンド）。解析中は 2 秒ごとに JwFileHandle の主なリストの件数を出し、
/// 解析が終わらないときにどこで増え続けているかを見る。
/// </summary>
static class ParseOne
{
    public static void Run(string jww, Check.Truth t, Dictionary<string, int> overrides, int timeoutSec)
    {
        Check.ApplyConstsPublic(t);
        var s = ParseTrials.FromConsts();
        foreach (var (role, color) in overrides) s = s.With(role, color, null);
        ParseTrials.Apply(s);
        if (overrides.TryGetValue("連結方式", out var ljm)) JwFileConsts.LianjieParsingMethod = (LianjieParsingMethod)ljm;
        if (overrides.TryGetValue("連結種類", out var ljt)) JwFileConsts.LjCompentType = (LianjieCompentType)ljt;
        if (overrides.TryGetValue("柱方式", out var pm)) JwFileConsts.PillarDrawingMethod = (PillarDrawingMethod)pm;
        Console.WriteLine($"   連結方式 {JwFileConsts.LianjieParsingMethod} 連結種類 {JwFileConsts.LjCompentType} 柱方式 {JwFileConsts.PillarDrawingMethod}");
        Console.WriteLine($"== {Path.GetFileName(jww)}  {s}");
        var h = new JwFileHandle(new JwProjectPathModel { Path = jww, MainData = t.Main, FloorName = t.Sub.FloorName });
        h.ReadJwFile();
        Exception? error = null;
        var sw = Stopwatch.StartNew();
        var th = new Thread(() => { try { h.FollowTheStep(); } catch (Exception ex) { error = ex; } }) { IsBackground = true };
        th.Start();
        string[] names = { "_tempBeams", "Mians", "_beamXians", "Touchs", "AllLinkPart", "Pillars", "Directeds", "_lianjieSens", "LianjieSingles" };
        while (!th.Join(2000))
        {
            Console.WriteLine($"  {sw.Elapsed.TotalSeconds,5:0}s  " + string.Join("  ", names.Select(n => $"{n}={Count(h, n)}")));
            if (sw.Elapsed.TotalSeconds > timeoutSec) { Console.WriteLine("  タイムアウト"); return; }
        }
        Console.WriteLine($"  完了 {sw.ElapsedMilliseconds}ms {(error == null ? "" : "例外 " + error.Message)}  " + string.Join("  ", names.Select(n => $"{n}={Count(h, n)}")));
        var m = ParseTrials.Measure(h);
        Console.WriteLine($"  {m}");
    }

    static string Count(object o, string name)
    {
        var f = (System.Reflection.MemberInfo?)o.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                ?? o.GetType().GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        object? v = f switch { System.Reflection.FieldInfo fi => fi.GetValue(o), System.Reflection.PropertyInfo pi => pi.GetValue(o), _ => null };
        try { return v is System.Collections.ICollection c ? c.Count.ToString() : v == null ? "-" : "?"; } catch { return "!"; }
    }
}

/// <summary>
/// 2026年11月29日 画法の記憶（第三阶段）の確認：--learn の図面を「その工事の顧客設定で保存した」として一時ファイルの記憶に入れ、
/// --open の図面を「--as の工事の図面として開いた」ときに、似た画法が見つかるか・試行解析で採用する設定がどうなるかを出す。
/// </summary>
static class ProfileSim
{
    public static void Run(string db, List<(string project, string floor, string jww)> learn, List<(string project, string floor, string jww)> open)
    {
        var path = Path.Combine(Path.GetTempPath(), $"style-profiles-{Guid.NewGuid():N}.json");
        try
        {
            var store = new StyleProfileStore(path);
            foreach (var (project, floor, jww) in learn)
            {
                var t = Check.LoadTruth(db, project, floor);
                var c = t.Raw;
                var settings = new TrialSettings(c.BeamParseColorNumber, c.BeamPillarParseColor, c.PillarDrawingMethod, c.BeamSplitParseColor, c.SplitDrawingMethod,
                                                 c.DownPillarColorNumber, c.LianjieColorNumber, c.LianjieParsingMethod);
                var fp = DrawingFingerprint.Of(JwwColorInference.Infer(jww));
                var p = store.Remember(fp, t.Main.JwCustomerDataId, settings, Path.GetFileName(jww));
                Console.WriteLine($"  覚える {Path.GetFileName(jww)}（{project}/{floor}・顧客 {t.Main.JwCustomerDataId}）→ {p.Uses} 回目 {Fmt(settings)}");
            }
            store.Save();
            store = StyleProfileStore.Load(path);
            Console.WriteLine($"  記憶 {store.Profiles.Count} 件");
            foreach (var (project, floor, jww) in open)
            {
                var t = Check.LoadTruth(db, project, floor);
                var inf = JwwColorInference.Infer(jww);
                var fp = DrawingFingerprint.Of(inf);
                var match = store.FindBest(fp, t.Main.JwCustomerDataId);
                var nearest = store.Profiles.Select(p => (p, sim: DrawingFingerprint.Similarity(p.Fingerprint, fp))).OrderByDescending(x => x.sim).FirstOrDefault();
                Console.WriteLine($"== 開く {Path.GetFileName(jww)}（{project} の図面として・顧客 {t.Main.JwCustomerDataId}）");
                Console.WriteLine(match is { } m
                    ? $"  似た画法あり：{m.Profile.Source}（類似 {m.Similarity:0.000}）{Fmt(m.Profile.Settings)}"
                    : $"  似た画法なし（最も近い {nearest.p?.Source} {nearest.sim:0.000}）");
                Check.ApplyConstsPublic(t);
                var c = t.Raw;
                var saved = new TrialSettings(c.BeamParseColorNumber, c.BeamPillarParseColor, c.PillarDrawingMethod, c.BeamSplitParseColor, c.SplitDrawingMethod,
                                              c.DownPillarColorNumber, c.LianjieColorNumber, c.LianjieParsingMethod);
                var basis = match?.Profile.Settings ?? saved;
                string label = match != null ? "画法の記憶" : "顧客設定";
                var notes = new List<string>();
                var start = ParseTrials.StartFrom(basis, inf, ParseTrials.FromConsts() with { }, notes, label);
                ParseTrials.Apply(start);
                var model = new JwProjectPathModel { Path = jww, MainData = t.Main, FloorName = t.Sub.FloorName };
                var sw = Stopwatch.StartNew();
                var trials = ParseTrials.Run(model, start, basis, inf, null, label);
                foreach (var n in notes) Console.WriteLine($"    ※ {n}");
                int changed = trials.Results.Count(r => !r.IsAdoptedIn(start) && r.IsAdoptedIn(trials.Chosen));
                Console.WriteLine($"  開始 {Fmt(start)}");
                Console.WriteLine($"  採用 {Fmt(trials.Chosen)}（試行 {trials.Results.Count} 回 {sw.ElapsedMilliseconds}ms・開始から変えた項目 {changed}）");
                foreach (var r in trials.Results.Where(r => r.IsAdoptedIn(trials.Chosen)).GroupBy(r => r.Role).Select(g => g.First()))
                    Console.WriteLine($"    ★ {r.Role,-4} {r.Label,-18} {r.Summary}  {r.Source}");
            }
        }
        finally { try { File.Delete(path); } catch { } }
    }

    static string Fmt(TrialSettings s) => $"梁 {s.Beam} 柱 {ParseTrials.Name(s.Pillar, s.PillarMethod)} 切断 {ParseTrials.Name(s.Cutting, s.CuttingMethod)} 下階柱 {ParseTrials.Name(s.DownPillar, null)} 連結 {ParseTrials.Name(s.Lianjie, null)}/{TrialSettings.LianjieMethodName(s.LianjieMethod)}";
}
