using System.Diagnostics;
using JwCore;
using JwShapeCommon.Jwbase;

namespace JwShapeCommon.ColorInference;

/// <summary>
/// 試行解析で切り替える解析設定（色と描き方）。-1 ＝ 未設定。
/// 2026年11月29日 LianjieMethod（連結の解析方式）を追加：連結の端点を梁端部に描く図面と通り芯交点に描く図面があり、
/// 同じ顧客でも図面によって違う（客户 E の 2伏図 は梁端部、図面データ\2階梁伏図 は通り芯交点。違う方式では連結 0 件）。
/// </summary>
/// <summary>
/// 2026年12月4日 AddedHole（追加の穴の色。-1 ＝ なし）を追加：下階柱と同じ × の形で、梁中心線上の × の色の組で区別する（JwwColorInference.CenterCrossGroups）。
/// 試行では切り替えず（TrialRoles に含めない）、開始設定の値を最後まで引き継ぐ。
/// </summary>
public sealed record TrialSettings(int Beam, int Pillar, PillarDrawingMethod PillarMethod, int Cutting, PillarDrawingMethod CuttingMethod,
                                   int DownPillar, int Lianjie, LianjieParsingMethod LianjieMethod = LianjieParsingMethod.OnBeam, int AddedHole = -1)
{
    public static string LianjieMethodName(LianjieParsingMethod m) => m == LianjieParsingMethod.CenterPoint ? "通り芯交点" : "梁端部";

    /// <summary>用途 role の値だけを差し替える。</summary>
    public TrialSettings With(string role, int color, PillarDrawingMethod? method) => role switch
    {
        ColorRoles.Pillar => this with { Pillar = color, PillarMethod = method ?? PillarMethod },
        ColorRoles.Cutting => this with { Cutting = color, CuttingMethod = method ?? CuttingMethod },
        ColorRoles.DownPillar => this with { DownPillar = color },
        ColorRoles.Lianjie => this with { Lianjie = color },
        ColorRoles.Beam => this with { Beam = color },
        ColorRoles.AddedHole => this with { AddedHole = color },
        _ => this,
    };

    public (int Color, PillarDrawingMethod? Method) ValueOf(string role) => role switch
    {
        ColorRoles.Pillar => (Pillar, PillarMethod),
        ColorRoles.Cutting => (Cutting, CuttingMethod),
        ColorRoles.DownPillar => (DownPillar, null),
        ColorRoles.Lianjie => (Lianjie, null),
        ColorRoles.AddedHole => (AddedHole, null),
        _ => (Beam, null),
    };
}

/// <summary>1 回の解析結果の件数。</summary>
public sealed record TrialMetrics(int Beams, int Pillars, int KPillars, int PillarsOnBeam, int Cuttings, int DownPillars, int Lianjie);

/// <summary>試行 1 回分。</summary>
public sealed class TrialResult
{
    public string Role { get; init; } = "";
    public int Color { get; init; }
    public PillarDrawingMethod? Method { get; init; }
    /// <summary>候補の出どころ（顧客設定・推定・推定の候補 など。複数なら「・」で連結）。</summary>
    public string Source { get; init; } = "";
    /// <summary>推定の根拠（推定の候補でなければ空）。</summary>
    public string Evidence { get; init; } = "";
    public TrialSettings Settings { get; init; } = null!;
    public TrialMetrics? Metrics { get; init; }
    public string? Error { get; init; }
    public long ElapsedMs { get; init; }
    /// <summary>試行した時点の画面データ（予覧用。描画オブジェクトは UI スレッドで作る）。</summary>
    public JwCanvas? Canvas { get; init; }
    /// <summary>2026年12月1日 識別した図形の座標（自動解析の過程の表示用）。失敗なら null。</summary>
    public RecognizedShapes? Shapes { get; init; }

    public bool Valid => Error == null && Metrics is { Beams: > 0 };

    /// <summary>
    /// 2026年11月29日 推定から見たこの色の純度による重み（0.2～1）。件数だけで比べると、ハッチング・凡例などで
    /// 同じ形を大量に含む色が勝ってしまうため、評価値（Value）に掛ける。推定が無ければ 1。
    /// </summary>
    public double Weight { get; internal set; } = 1;

    /// <summary>
    /// 総合評価値（大きいほど良い。無効なら -1）。件数 × 重み。柱は梁から外れた柱も数に入れて割り引く
    /// （梁上の柱数 × 梁上の割合）。
    /// </summary>
    public double Value => !Valid ? -1 : Role switch
    {
        ColorRoles.Pillar => Metrics!.PillarsOnBeam * (Metrics.PillarsOnBeam / (double)Math.Max(1, Metrics.Pillars)) * Weight,
        _ => Score.Primary * Weight,
    };

    /// <summary>連結の試行なら、そのときの連結の解析方式（他の用途は null）。</summary>
    public LianjieParsingMethod? LianjieMethod => Role == ColorRoles.Lianjie ? Settings.LianjieMethod : null;

    /// <summary>候補の表示名（lc1/通り芯交点 など）。</summary>
    public string Label => ParseTrials.Name(Color, Method) + (LianjieMethod is { } m ? "/" + TrialSettings.LianjieMethodName(m) : "");

    /// <summary>採用した設定 chosen がこの候補か。</summary>
    public bool IsAdoptedIn(TrialSettings chosen) =>
        chosen.ValueOf(Role) == (Color, Method) && (LianjieMethod == null || chosen.LianjieMethod == LianjieMethod);

    /// <summary>同じ設定の結果を別の用途の候補として使う。</summary>
    internal TrialResult For(string role, int color, PillarDrawingMethod? method, string source, string evidence) => new()
    {
        Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = Settings,
        Metrics = Metrics, Error = Error, ElapsedMs = ElapsedMs, Canvas = Canvas, Shapes = Shapes, Weight = Weight,
    };

    /// <summary>用途ごとの評価値（大きいほど良い）。無効なら負。</summary>
    public (int Primary, int Secondary) Score => !Valid ? (-1, -1) : Role switch
    {
        // 柱：柱心がすべて梁の上にある柱の数。同数なら柱の総数
        ColorRoles.Pillar => (Metrics!.PillarsOnBeam, Metrics.Pillars),
        ColorRoles.Cutting => (Metrics!.Cuttings, 0),
        ColorRoles.DownPillar => (Metrics!.DownPillars, 0),
        ColorRoles.Lianjie => (Metrics!.Lianjie, 0),
        _ => (Metrics!.Beams, 0),
    };

    /// <summary>この用途について結果を一言で（予覧・ログ用）。</summary>
    public string Summary => Error != null ? $"失敗：{Error}"
        : Metrics is not { } m ? "-"
        : m.Beams == 0 ? "梁なし"
        : Role switch
        {
            ColorRoles.Pillar => $"柱 {m.Pillars}（K柱 {m.KPillars}・梁上 {m.PillarsOnBeam}）",
            ColorRoles.Cutting => $"切断 {m.Cuttings}",
            ColorRoles.DownPillar => $"下階柱 {m.DownPillars}",
            ColorRoles.Lianjie => $"連結 {m.Lianjie}",
            _ => $"梁 {m.Beams}",
        } + (Valid && Weight < 0.99 && Score.Primary > 0 ? $"（純度の重み {Weight:0.00}）" : "");
}

/// <summary>
/// 2026年11月29日 試行解析：用途ごとに考えられる設定（顧客設定・推定・推定の他の候補・同じ色の別の描き方）で
/// 実際に解析してみて、結果が最も良いものを採用する。推定（JwwColorInference）は幾何特徴から候補を挙げるだけで、
/// 「線で描いた柱か、ソリッドで描いた柱か」のような判定は解析結果（梁の上の柱の数など）で決める。
///
/// 手順：開始設定（StartFrom：図面に根拠のある顧客設定＋それ以外は推定）から、梁 → 柱 → 切断 → 下階柱 → 連結 の順に
/// 1 項目ずつ候補を試し、評価値が最大の候補を採用して次の項目へ進む（前の項目は採用済みの値で固定）。同点なら先に挙げた候補
/// （開始設定 → 顧客設定 → 推定 → 他の候補）を優先し、根拠なく設定を変えない。
/// 梁は梁が見つかった最初の候補で決める（開始設定で見つかれば他の色は試さない）。開始設定で未設定の項目は
/// この図面に根拠が無いので試さない。採用した設定でも梁が無ければ、推定だけの設定から試し直す（兜底）。
///
/// 解析設定は JwFileConsts（静的）を使うため、試行は 1 本のスレッドで順に行い、終了時に採用した設定を JwFileConsts に残す。
/// 呼び出し前に JwFileConsts の他の項目（線種・継手の近接距離・K柱の種類など）は確定しておくこと。
/// </summary>
public sealed class ParseTrials
{
    /// <summary>
    /// 試行する項目（この順に決める）。2026年11月29日 梁も試す：顧客設定の梁色が別の図面で通用しないと
    /// 全項目が「梁なし」になり何も出力されなかったため。
    /// </summary>
    public static readonly string[] TrialRoles = { ColorRoles.Beam, ColorRoles.Pillar, ColorRoles.Cutting, ColorRoles.DownPillar, ColorRoles.Lianjie };

    /// <summary>
    /// 顧客設定の色を「この図面で通用する」とみなす根拠の最小数（JwwColorInference.Support）。
    /// 梁は 2 本未満では梁の組とはいえない。
    /// </summary>
    static double MinSupport(string role) => role == ColorRoles.Beam ? 2 : 1;

    /// <summary>顧客設定で「未設定」の項目を、図面の推定で使い始める根拠の最小数（偶然の 1 個では使わない）。</summary>
    const double MinSupportForUnset = 2;

    /// <summary>
    /// 同じく純度の下限。2026年11月29日 純度が低い色（梁の上にある × が全体の 1～2 割未満など）はハッチングを拾っている
    /// 可能性が高いので、顧客が未設定にしている項目を勝手に使い始めない。
    /// </summary>
    const double MinPurityForUnset = 0.3;

    /// <summary>
    /// 2026年11月29日 開始設定を図面に合わせて決める（項目ごと）。
    ///   ・顧客設定なし：推定値（見つからない項目は未設定）
    ///   ・顧客設定の色にこの図面での根拠がある：顧客設定のまま（同じ顧客の図面では設定を変えない）
    ///   ・顧客設定の色にこの図面での根拠が無い：推定値に差し替える（別の画法の図面）
    ///   ・顧客設定が未設定：この図面に十分な根拠があれば推定値を使う（未設定＝「使わない」とは限らない）
    /// 推定できなければ顧客設定（無ければ baseline）のまま。差し替えた理由を notes に返す。
    /// </summary>
    public static TrialSettings StartFrom(TrialSettings? saved, JwwColorInference? inference, TrialSettings baseline, List<string>? notes = null,
                                          string savedLabel = "顧客設定")
    {
        if (inference == null) return saved ?? baseline;
        var s = saved ?? baseline;
        // 2026年12月4日 追加の穴は図面の推定（梁中心線上の × の 2 組）に従う。顧客設定には保存していないので推定をそのまま使う
        if (inference[ColorRoles.AddedHole] is { Color: >= 0 } added) s = s with { AddedHole = added.Color };
        foreach (var role in TrialRoles)
        {
            var top = inference[role];
            bool hasTop = top is { Color: >= 0 };
            var topValue = hasTop ? (top!.Color, MethodOf(top)) : (-1, (PillarDrawingMethod?)null);
            var (sc, _) = s.ValueOf(role);
            if (saved == null)
            {
                s = s.With(role, topValue.Item1, topValue.Item2);
                continue;
            }
            if (!hasTop) continue;
            // 顧客設定の下階柱が、図面では追加の穴の色（同じ × の形）なら、図面の下階柱に差し替える
            if (role == ColorRoles.DownPillar && sc >= 0 && sc == s.AddedHole)
            {
                s = s.With(role, topValue.Item1, topValue.Item2);
                notes?.Add($"{role}：{savedLabel} lc{sc} はこの図面では追加の穴の色のため、推定 {Name(topValue.Item1, topValue.Item2)}（{top!.Evidence}）を使用");
                continue;
            }
            if (sc >= 0)
            {
                if (inference.SupportOf(role, sc) >= MinSupport(role)) continue;
                s = s.With(role, topValue.Item1, topValue.Item2);
                notes?.Add($"{role}：{savedLabel} lc{sc} はこの図面に該当する図形が無いため、推定 {Name(topValue.Item1, topValue.Item2)}（{top!.Evidence}）を使用");
            }
            else if (inference.SupportOf(role, top!.Color) >= MinSupportForUnset && inference.PurityOf(role, top.Color) >= MinPurityForUnset)
            {
                s = s.With(role, topValue.Item1, topValue.Item2);
                notes?.Add($"{role}：{savedLabel}は未設定だが、この図面に図形があるため推定 {Name(topValue.Item1, topValue.Item2)}（{top.Evidence}）を使用");
            }
        }
        return s;
    }

    /// <summary>推定の 1 位だけで作った設定（顧客設定を使わない）。</summary>
    public static TrialSettings FromInference(JwwColorInference inference, TrialSettings baseline) => StartFrom(null, inference, baseline);

    static PillarDrawingMethod? MethodOf(JwwColorInference.Role r) => r.Method == null ? null : Enum.Parse<PillarDrawingMethod>(r.Method);

    /// <summary>開始設定では梁が見つからず、推定だけの設定から試し直した理由（試し直していなければ null）。</summary>
    public string? FallbackReason { get; private set; }

    /// <summary>開始設定の解析がこれ以上かかる図面では、候補の試行を省く（大きな図面で待たせない）。</summary>
    public const long MaxMsPerTrial = 8000;

    public TrialSettings Start { get; private set; } = null!;
    /// <summary>採用した設定（予覧で別の候補を選んだら呼び出し側が更新する）。</summary>
    public TrialSettings Chosen { get; set; } = null!;
    public List<TrialResult> Results { get; } = new();
    /// <summary>試行を省いた理由（省かなければ null）。</summary>
    public string? SkippedReason { get; private set; }

    public IEnumerable<TrialResult> ResultsOf(string role) => Results.Where(r => r.Role == role);

    /// <param name="saved">顧客設定（無ければ null）</param>
    /// <param name="inference">推定（失敗なら null）</param>
    public static ParseTrials Run(JwProjectPathModel model, TrialSettings start, TrialSettings? saved, JwwColorInference? inference,
                                  IProgress<string>? progress = null, string savedLabel = "顧客設定", IProgress<AutoParseEvent>? events = null)
    {
        var t = RunFrom(model, start, saved, inference, progress, savedLabel, events);
        // 2026年11月29日 兜底：採用した設定でも梁が 0 本（＝何も出力されない）なら、推定だけの設定から試し直す。
        // 試行を省いた場合（大きな図面・時間切れ・梁の候補がすべて失敗）は試し直さない（推定の梁の色も試し済みか、時間がかかりすぎるため）
        if (!t.ChosenValid && inference != null && t.SkippedReason == null)
        {
            var inferred = FromInference(inference, start);
            if (inferred != start && inferred.Beam >= 0)
            {
                JwLogging.AppLog.Info("試行解析：開始設定 {Start} では梁が見つからないため、推定だけの設定 {Inferred} から試し直します", start, inferred);
                progress?.Report("開始設定では梁が見つからないため、図面の推定から試し直しています");
                events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：開始設定では梁が見つからないため、図面の推定から試し直しています"));
                var retry = RunFrom(model, inferred, null, inference, progress, savedLabel, events);
                if (retry.ChosenValid || retry.SkippedReason != null)
                {
                    retry.FallbackReason = $"{savedLabel}（梁 {Name(start.Beam, null)}）ではこの図面の梁が見つからないため、図面の推定から解析しました";
                    retry.Start = start;
                    retry.Results.InsertRange(0, t.Results);
                    return retry;
                }
                Apply(t.Chosen);
                ReportChosen(t.Chosen, events);
            }
        }
        return t;
    }

    /// <summary>採用した設定で解析したときに梁が見つかったか。</summary>
    bool ChosenValid { get; set; }

    static ParseTrials RunFrom(JwProjectPathModel model, TrialSettings start, TrialSettings? saved, JwwColorInference? inference,
                               IProgress<string>? progress, string savedLabel, IProgress<AutoParseEvent>? events = null)
    {
        string? M(PillarDrawingMethod? m) => m?.ToString();
        void Ev(AutoParseState state, string role, int color, PillarDrawingMethod? method, string msg) =>
            events?.Report(new AutoParseEvent(AutoParsePhase.Trial, state, role, color, M(method), msg));
        var t = new ParseTrials { Start = start };
        var current = start;
        bool first = true;
        var cache = new Dictionary<TrialSettings, TrialResult>();
        var clock = Stopwatch.StartNew();
        bool outOfTime = false;
        foreach (var role in TrialRoles)
        {
            if (outOfTime) break;
            var cands = CandidatesOf(role, start, saved, inference, savedLabel);
            if (cands.Count == 0) continue;
            var tried = new List<TrialResult>();
            // 連結の解析方式（梁端部／通り芯交点）：今の方式で 0 件なら解析の中（JwFileHandle.ParseLianjie）で
            // もう一方の方式に切り替えるので、ここでは今の方式だけ試す。結果の Settings には実際に使った方式が入る
            var expanded = cands.Select(c => (c.Color, c.Method, Lj: current.LianjieMethod, c.Source, c.Evidence)).ToList();
            foreach (var (color, method, lj, source, evidence) in expanded)
            {
                var settings = current.With(role, color, method) with { LianjieMethod = lj };
                string label = Name(color, method) + (role == ColorRoles.Lianjie ? "/" + TrialSettings.LianjieMethodName(lj) : "");
                if (!first && !cache.ContainsKey(settings) && clock.Elapsed > TotalTrialBudget)
                {
                    t.SkippedReason = $"試行の合計時間が {TotalTrialBudget.TotalSeconds:0} 秒を超えたため、残りの候補の試行を省きました";
                    outOfTime = true;
                    break;
                }
                progress?.Report($"{role}：{label} を試しています（{source}）");
                Ev(AutoParseState.Trying, role, color, method, $"試行：{role} {label} を試しています（{source}）");
                // 同じ設定（前の項目の採用値で、この項目が開始設定のままの場合など）は解析し直さない
                var r = cache.TryGetValue(settings, out var hit)
                    ? hit.For(role, color, method, source, evidence)
                    : TrialWithTimeout(model, role, settings, color, method, source, evidence, first ? FirstTrialTimeout : TrialTimeout);
                cache[settings] = r;
                r.Weight = WeightOf(inference, role, color);
                tried.Add(r);
                t.Results.Add(r);
                JwLogging.AppLog.Info("試行解析 {Role} {Value}（{Source}）→ {Summary} {Ms}ms", role, label, source, r.Summary, r.ElapsedMs);
                events?.Report(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Result, role, color, M(method),
                    $"　→ {r.Label}：{r.Summary}（{r.ElapsedMs / 1000.0:0.0} 秒）") { Shapes = r.Shapes });
                if (first)
                {
                    first = false;
                    if (r.ElapsedMs > MaxMsPerTrial)
                    {
                        // 大きな図面：候補を試さない。開始設定で梁が無ければ推定だけの設定にする（試さずに）
                        t.SkippedReason = r.Metrics == null && r.ElapsedMs >= (long)FirstTrialTimeout.TotalMilliseconds
                            ? $"図面が大きく、1 回目の解析が {FirstTrialTimeout.TotalSeconds:0} 秒で終わらないため、候補の試行を省きました"
                            : $"図面が大きい（1 回の解析 {r.ElapsedMs / 1000.0:0.#} 秒）ため、候補の試行を省きました";
                        // 連結は解析の中で別の方式に切り替わることがあるので、実際に使った方式（r.Settings）を採用する
                        t.Chosen = r.Valid ? start with { LianjieMethod = r.Settings.LianjieMethod } : start;
                        t.ChosenValid = r.Valid;
                        if (!r.Valid && inference != null && FromInference(inference, start) is { Beam: >= 0 } inf && inf != start)
                        {
                            t.Chosen = inf;
                            t.FallbackReason = $"{savedLabel}（梁 {Name(start.Beam, null)}）ではこの図面の梁が見つからないため、図面の推定値を使いました（大きな図面のため試行は省略）";
                        }
                        Apply(t.Chosen);
                        events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：" + t.SkippedReason));
                        if (t.FallbackReason != null) events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：" + t.FallbackReason));
                        ReportChosen(t.Chosen, events);
                        return t;
                    }
                }
                // 梁：通用する設定（開始設定 → 顧客設定 → 推定の順）が見つかったら他の色は試さない。
                // 梁らしくない色で解析すると終わらないことがあるので、必要なとき（開始設定で梁が無いとき）だけ試す
                if (role == ColorRoles.Beam && r.Valid) break;
            }
            // 梁の候補がすべて失敗（梁 0 本・例外・時間切れ）なら、他の項目を試しても結果はすべて梁なしになるので省く
            if (role == ColorRoles.Beam && tried.Count > 0 && !tried.Any(r => r.Valid))
            {
                t.SkippedReason ??= "どの候補でもこの図面の梁が見つからないため、他の項目の試行を省きました";
                break;
            }
            var best = role == ColorRoles.Beam ? BestBeam(tried) : Best(tried);
            // 開始設定で未設定の項目は、件数が 0 の候補では使い始めない
            if (best != null && (current.ValueOf(role).Color >= 0 || best.Score.Primary > 0))
                current = current.With(role, best.Color, best.Method) with { LianjieMethod = best.Settings.LianjieMethod };
            ReportRole(current, role, events);
        }
        t.Chosen = current;
        t.ChosenValid = cache.TryGetValue(current, out var fin) ? fin.Valid : cache.Values.Any(r => r.Valid);
        Apply(current);
        if (t.SkippedReason != null) events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：" + t.SkippedReason));
        return t;
    }

    /// <summary>用途 role の採用値を進捗として伝える。</summary>
    static void ReportRole(TrialSettings s, string role, IProgress<AutoParseEvent>? events)
    {
        if (events == null) return;
        var (c, m) = s.ValueOf(role);
        string label = Name(c, m) + (role == ColorRoles.Lianjie && c >= 0 ? "/" + TrialSettings.LianjieMethodName(s.LianjieMethod) : "");
        events.Report(new AutoParseEvent(AutoParsePhase.Trial, c >= 0 ? AutoParseState.Adopted : AutoParseState.NotFound, role, c, m?.ToString(),
            c >= 0 ? $"試行：{role} は {label} を採用" : $"試行：{role} は未設定のまま"));
    }

    static void ReportChosen(TrialSettings s, IProgress<AutoParseEvent>? events)
    {
        foreach (var role in TrialRoles) ReportRole(s, role, events);
    }

    /// <summary>重み＝0.2 + 0.8 × 純度（推定が無ければ 1）。純度 0 の色でも件数が十分あれば選ばれる余地を残す。</summary>
    static double WeightOf(JwwColorInference? inference, string role, int color) =>
        inference == null || color < 0 ? 1 : 0.2 + 0.8 * inference.PurityOf(role, color);

    /// <summary>最良の候補がこれだけ上回らなければ、先の候補（開始設定）を変えない。</summary>
    const double KeepStartRatio = 0.95;

    /// <summary>
    /// 総合評価値（Value）が最大のもの（同点なら件数、さらに同点なら先の候補）。
    /// 2026年11月29日 先の候補（開始設定）が有効で、最良の 95% 以上の評価なら開始設定のまま（根拠なく設定を変えない）。
    /// 有効な結果が無ければ null（現状のまま）。
    /// </summary>
    static TrialResult? Best(List<TrialResult> tried)
    {
        var best = tried.Where(r => r.Valid).OrderByDescending(r => r.Value).ThenByDescending(r => r.Score.Primary)
                        .ThenByDescending(r => r.Score.Secondary).ThenBy(r => tried.IndexOf(r)).FirstOrDefault();
        var first = tried.FirstOrDefault();
        if (best != null && first != null && !ReferenceEquals(best, first) && first.Valid && first.Value >= best.Value * KeepStartRatio
            && first.Score.Primary > 0)
            return first;
        return best;
    }

    /// <summary>
    /// 梁：本数が最多の候補の半分以上あるもののうち、先の候補（開始設定 → 顧客設定 → 推定）。
    /// 梁の本数は多ければ良いとは限らない（壁などの細長い矩形も拾う）ので、通用する設定は根拠なく変えない。
    /// </summary>
    static TrialResult? BestBeam(List<TrialResult> tried)
    {
        var valid = tried.Where(r => r.Valid).ToList();
        if (valid.Count == 0) return null;
        int max = valid.Max(r => r.Metrics!.Beams);
        return valid.First(r => r.Metrics!.Beams * 2 >= max);
    }

    /// <summary>
    /// 用途の候補（重複なし、優先順）：開始設定 → 顧客設定 → 推定の候補（得点順）→ 柱・切断は挙がった色の別の描き方。
    /// 開始設定（StartFrom で図面に合わせ済み）が未設定なら、この図面に根拠が無いので試さない。
    /// </summary>
    static List<(int Color, PillarDrawingMethod? Method, string Source, string Evidence)> CandidatesOf(
        string role, TrialSettings start, TrialSettings? saved, JwwColorInference? inference, string savedLabel)
    {
        if (start.ValueOf(role).Color < 0) return new();
        // 梁：開始設定以外は、この図面で梁幅の矩形を作る色だけ試す（梁らしくない色で解析すると終わらないことがある）
        if (role == ColorRoles.Beam && inference != null)
        {
            var all = CandidatesOfCore(role, start, saved, inference, savedLabel);
            return all.Where((c, i) => i == 0 || inference.SupportOf(role, c.Color) >= MinSupport(role)).ToList();
        }
        return CandidatesOfCore(role, start, saved, inference, savedLabel);
    }

    static List<(int Color, PillarDrawingMethod? Method, string Source, string Evidence)> CandidatesOfCore(
        string role, TrialSettings start, TrialSettings? saved, JwwColorInference? inference, string savedLabel)
    {
        bool hasMethod = role is ColorRoles.Pillar or ColorRoles.Cutting;
        var list = new List<(int Color, PillarDrawingMethod? Method, List<string> Sources, string Evidence)>();
        void Add(int color, PillarDrawingMethod? method, string source, string evidence = "")
        {
            if (color < 0) return;
            if (!hasMethod) method = null;
            int i = list.FindIndex(x => x.Color == color && x.Method == method);
            if (i >= 0)
            {
                if (!list[i].Sources.Contains(source)) list[i].Sources.Add(source);
                if (list[i].Evidence == "" && evidence != "") list[i] = list[i] with { Evidence = evidence };
            }
            else list.Add((color, method, new List<string> { source }, evidence));
        }

        var (sc, sm) = start.ValueOf(role);
        bool startIsSaved = saved != null && saved.ValueOf(role) == (sc, sm);
        Add(sc, sm, startIsSaved ? savedLabel : "推定");
        if (saved != null) { var (c, m) = saved.ValueOf(role); Add(c, m, savedLabel); }
        var cands = inference?.Candidates.GetValueOrDefault(role) ?? new();
        var top = inference?[role];
        foreach (var c in cands)
        {
            var m = c.Method == null ? (PillarDrawingMethod?)null : Enum.Parse<PillarDrawingMethod>(c.Method);
            bool isTop = top != null && top.Color == c.Color && top.Method == c.Method;
            Add(c.Color, m, isTop ? "推定" : "推定の候補", c.Evidence);
        }
        if (hasMethod)
        {
            foreach (var color in list.Select(x => x.Color).Distinct().ToList())
                foreach (var m in new[] { PillarDrawingMethod.Line, PillarDrawingMethod.Shape })
                    Add(color, m, "別の描き方");
        }
        // 2026年12月4日 下階柱の候補から追加の穴の色を外す（同じ × の形なので、件数の多い方の色で誤って試さない）
        if (role == ColorRoles.DownPillar && start.AddedHole >= 0) list.RemoveAll(x => x.Color == start.AddedHole);
        return list.Select(x => (x.Color, x.Method, string.Join("・", x.Sources), x.Evidence)).ToList();
    }

    /// <summary>候補 1 回の解析の上限（開始設定の 1 回目を除く）。通常は 1 秒前後。</summary>
    public static readonly TimeSpan TrialTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 2026年11月29日 開始設定の 1 回目の上限。超えたら（MaxMsPerTrial も超えるので）候補を試さず開始設定のまま進む。
    /// 図面 89 枚の試行で、梁が 2 万本を超える図面（梁の接触が 30 万件）は 1 回目が 4 分以上終わらなかった。
    /// </summary>
    public static readonly TimeSpan FirstTrialTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 2026年11月29日 試行全体の目安。これを過ぎたら次の候補は試さず、それまでに採用した設定で進む
    /// （通常の図面は 20～30 回 × 1 秒前後。1 回が数秒かかる図面で候補が多いと数分待たせていた）。
    /// </summary>
    public static readonly TimeSpan TotalTrialBudget = TimeSpan.FromSeconds(90);

    /// <summary>
    /// 2026年11月29日 上限時間つきの試行。2伏図.jww で lc1 を梁色にすると矩形が 15613 個でき「梁の識別」が
    /// 終わらなかった（FindRectangles の矩形数上限で解消済み）。同様の未知のケースに備え、時間内に終わらなければ失敗として次の候補へ進む。
    /// 上限を過ぎたら JwFileHandle.Cancellation で中止を伝え、スレッドが抜けるのを少し待つ（次の試行の Apply が
    /// 静的な JwFileConsts を書き換える前に止めるため）。中止を確認しない処理の途中なら、そのスレッドは背景で放置する。
    /// </summary>
    static TrialResult TrialWithTimeout(JwProjectPathModel model, string role, TrialSettings s, int color, PillarDrawingMethod? method,
                                        string source, string evidence, TimeSpan timeout)
    {
        TrialResult? result = null;
        using var cts = new CancellationTokenSource();
        var thread = new Thread(() => result = Trial(model, role, s, color, method, source, evidence, cts.Token)) { IsBackground = true, Name = "ParseTrial" };
        thread.Start();
        if (thread.Join(timeout) && result != null) return result;
        cts.Cancel();
        bool stopped = thread.Join(TimeSpan.FromSeconds(5));
        JwLogging.AppLog.Warn("試行解析 {Role} {Value} が {Sec} 秒で終わらないため中止（停止 {Stopped}）file={File}",
            role, Name(color, method), timeout.TotalSeconds, stopped, Path.GetFileName(model.Path));
        return new TrialResult
        {
            Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = s,
            Error = $"解析が {timeout.TotalSeconds:0} 秒で終わらないため中止", ElapsedMs = (long)timeout.TotalMilliseconds,
        };
    }

    static TrialResult Trial(JwProjectPathModel model, string role, TrialSettings s, int color, PillarDrawingMethod? method, string source, string evidence,
                             CancellationToken cancellation = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            Apply(s);
            var h = new JwFileHandle(model) { Cancellation = cancellation, IsAutoParse = true };
            h.ReadJwFile();
            h.FollowTheStep();
            var canvas = h.BuildCanvas();
            var m = Measure(h);
            // 連結を別の方式で識別できた場合は、その方式を採用候補の設定にする
            if (h.LianjieMethodUsed is { } used && used != s.LianjieMethod) s = s with { LianjieMethod = used };
            return new TrialResult
            {
                Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = s,
                Metrics = m, ElapsedMs = sw.ElapsedMilliseconds, Canvas = h.HasCanvas ? canvas : null,
                Shapes = RecognizedShapes.From(h),
            };
        }
        catch (Exception ex)
        {
            return new TrialResult
            {
                Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = s,
                Error = ex is ParseStepException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}", ElapsedMs = sw.ElapsedMilliseconds,
            };
        }
    }

    public static TrialMetrics Measure(JwFileHandle h)
    {
        var pillars = h.Pillars ?? new List<JwPillar>();
        int onBeam = pillars.Count(p =>
        {
            var centers = p.BaseType == PillarBaseType.KPillar ? new[] { p.PointA, p.PointB } : new[] { p.PointA };
            return centers.All(c => c != null && h._tempBeams.Any(b => b.Contains(c)));
        });
        // 図面範囲外として除外した柱も総数に含める（梁から外れた柱の割引＝採用する設定を変えない）
        return new TrialMetrics(h.Beams.Count(b => !b.IsParentBeam), pillars.Count + h.ExcludedPillarCount, h.KPillarCount, onBeam,
                                h.Directeds.Count, h.DownPillarMarkCount, h.LianjieSingles.Count);
    }

    /// <summary>試行で切り替える項目だけを JwFileConsts に反映する。</summary>
    public static void Apply(TrialSettings s)
    {
        var colors = JwFileConsts.GetJwColors();
        JwColor Col(int n) => colors.FirstOrDefault(x => x.ColorNumber == n) ?? colors[0];
        JwFileConsts.BeamParseColor = Col(s.Beam);
        JwFileConsts.BeamPillarParseColor = Col(s.Pillar);
        JwFileConsts.PillarDrawingMethod = s.PillarMethod;
        JwFileConsts.BeamSplitParseColor = Col(s.Cutting);
        JwFileConsts.SpliteDrawingMethod = s.CuttingMethod;
        JwFileConsts.BRParseColore = s.DownPillar;
        JwFileConsts.LianjieParseColor = Col(s.Lianjie);
        JwFileConsts.LianjieParsingMethod = s.LianjieMethod;
        if (s.AddedHole >= 0) ApplyAddedHole(s.AddedHole); // -1（推定なし）は今の設定のまま（ApplyAddedHole は利用者が明示したときに呼ぶ）
    }

    /// <summary>
    /// 2026年12月4日 追加の穴の色を JwFileConsts に反映する。-1 ＝ なし：画面のコンボに「なし」が無いため、
    /// 色番号が一致しない色（-1）を入れて、追加の穴の図形を 1 つも拾わないようにする。
    /// </summary>
    public static void ApplyAddedHole(int color)
    {
        if (color < 0)
        {
            JwFileConsts.EWaiKongColor = new JwColor { JwColorName = "なし", ColorNumber = -1 };
            return;
        }
        JwFileConsts.EWaiKongColor = JwFileConsts.GetJwColors().FirstOrDefault(x => x.ColorNumber == color)
                                     ?? new JwColor { JwColorName = $"lc{color}", ColorNumber = color };
    }

    /// <summary>今の JwFileConsts の値（解析設定画面で確定した直後に呼ぶ）。</summary>
    public static TrialSettings FromConsts() => new(
        JwFileConsts.BeamParseColor?.ColorNumber ?? -1,
        JwFileConsts.BeamPillarParseColor?.ColorNumber ?? -1, JwFileConsts.PillarDrawingMethod,
        JwFileConsts.BeamSplitParseColor?.ColorNumber ?? -1, JwFileConsts.SpliteDrawingMethod,
        JwFileConsts.BRParseColore,
        JwFileConsts.LianjieParseColor?.ColorNumber ?? -1, JwFileConsts.LianjieParsingMethod,
        JwFileConsts.EWaiKongColor?.ColorNumber ?? -1);

    public static string Name(int color, PillarDrawingMethod? method) =>
        (color < 0 ? "未設定" : $"lc{color}") + (method is { } m ? "/" + (m == PillarDrawingMethod.Line ? "線" : "ソリッド") : "");
}
