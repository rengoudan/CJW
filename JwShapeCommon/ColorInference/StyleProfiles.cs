using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JwShapeCommon.ColorInference;

/// <summary>
/// 2026年11月29日 図面の「画法の指紋」：色ごとの図元の使い方と、色ごとの用途の根拠（JwwColorInference.Support）を並べたベクトル。
/// 同じ設計事務所・同じ作図者の図面は、色の使い分けがほぼ同じになるので、指紋のコサイン類似度で「同じ画法か」を判定する。
///   色 lc0～lc14 × [水平垂直線, 斜線, ソリッド, 文字, 梁, 柱, 切断, 下階柱, 連結の根拠] = 135 次元。値は log(1 + 件数)。
/// 件数そのものではなく対数を使うのは、図面の大きさ（階数・範囲）の違いより色の使い分けを比べたいため。
/// </summary>
public static class DrawingFingerprint
{
    static readonly string[] Roles = { ColorRoles.Beam, ColorRoles.Pillar, ColorRoles.Cutting, ColorRoles.DownPillar, ColorRoles.Lianjie };
    const int Kinds = 4;
    public static int Length => (JwwColorInference.MaxColor - JwwColorInference.MinColor + 1) * (Kinds + Roles.Length);

    public static double[] Of(JwwColorInference inference)
    {
        var d = inference.Drawing;
        int per = Kinds + Roles.Length;
        var v = new double[Length];
        int Index(int color, int k) => (color - JwwColorInference.MinColor) * per + k;
        bool InRange(int c) => c >= JwwColorInference.MinColor && c <= JwwColorInference.MaxColor;
        foreach (var s in d.Sens) if (InRange(s.Color)) v[Index(s.Color, s.IsH || s.IsV ? 0 : 1)]++;
        foreach (var s in d.Solids) if (InRange(s.Color)) v[Index(s.Color, 2)]++;
        foreach (var m in d.Mojis) if (InRange(m.Color)) v[Index(m.Color, 3)]++;
        for (int c = JwwColorInference.MinColor; c <= JwwColorInference.MaxColor; c++)
            for (int r = 0; r < Roles.Length; r++)
                v[Index(c, Kinds + r)] = inference.SupportOf(Roles[r], c);
        for (int i = 0; i < v.Length; i++) v[i] = Math.Log(1 + v[i]);
        return v;
    }

    /// <summary>コサイン類似度（0～1。長さが違う・空なら 0）。</summary>
    public static double Similarity(double[] a, double[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        double dot = 0, na = 0, nb = 0;
        for (int i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return na <= 0 || nb <= 0 ? 0 : dot / Math.Sqrt(na * nb);
    }
}

/// <summary>画法 1 件：指紋と、その図面で使った（保存された）解析設定。</summary>
public sealed class StyleProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>顧客（無ければ null）。同じ顧客の画法を優先する。</summary>
    public long? CustomerId { get; set; }
    /// <summary>この画法を覚えた図面のファイル名（表示用）。</summary>
    public string Source { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime LastUsed { get; set; } = DateTime.Now;
    /// <summary>同じ画法の図面で保存された回数。</summary>
    public int Uses { get; set; } = 1;
    public double[] Fingerprint { get; set; } = Array.Empty<double>();
    public TrialSettings Settings { get; set; } = null!;
}

/// <summary>
/// 2026年11月29日 画法の記憶（第三阶段）。解析結果を保存するたびに「図面の指紋 → 使った解析設定」を覚え、
/// 次に開いた図面の指紋に最も近い画法の設定を開始設定にする（顧客設定は 1 顧客 1 件だが、画法は顧客ごとに複数持てる）。
///
/// 保存先は %LocalAppData%\RGBJW\style-profiles.json（ローカル）。SQLite は EnsureCreated で作られており既存の DB に
/// 表を追加できず、リモート DB（SQL Server）にも移行が要るため、まずはファイルにした（共有が必要になったら DB に移す）。
/// 記憶する件数には上限があり、古い（最後に使った日時が古い）ものから捨てる。
/// </summary>
public sealed class StyleProfileStore
{
    /// <summary>
    /// これ以上の類似度なら同じ画法とみなして、その設定を開始設定に使う。2026年11月29日 図面 89 枚で調整：同じ顧客の 1伏図⇔2伏図 が 0.944、
    /// 別の設計事務所どうしの最大が 0.936（同じ工事の写しを除く）。開始設定は図面での確認と試行解析で直されるので、多少の誤りは許容できる。
    /// </summary>
    public const double MatchThreshold = 0.94;
    /// <summary>覚えるとき、これ以上似ている同じ顧客の画法があれば新しく足さずに更新する。</summary>
    public const double SameStyleThreshold = 0.985;
    /// <summary>同じ顧客の画法に足す類似度（顧客が同じなら少し優先）。</summary>
    public const double SameCustomerBonus = 0.01;
    public const int MaxProfiles = 300;

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RGBJW", "style-profiles.json");

    /// <summary>2026年12月24日 今使っているファイル。SQL Server のときは顧客番号がローカルと違うので別のファイルにする（LocalSyncStartup）。</summary>
    public static string CurrentPath { get; set; } = DefaultPath;

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    readonly string _path;
    public List<StyleProfile> Profiles { get; private set; } = new();

    public StyleProfileStore(string? path = null) { _path = path ?? CurrentPath; }

    /// <summary>ファイルから読む（無い・壊れていれば空）。</summary>
    public static StyleProfileStore Load(string? path = null)
    {
        var s = new StyleProfileStore(path);
        try
        {
            if (File.Exists(s._path))
                s.Profiles = JsonSerializer.Deserialize<List<StyleProfile>>(File.ReadAllText(s._path), Json) ?? new();
            s.Profiles.RemoveAll(p => p.Settings == null || p.Fingerprint.Length != DrawingFingerprint.Length);
        }
        catch (Exception ex)
        {
            JwLogging.AppLog.Warn(ex, "画法の記憶を読み込めませんでした {Path}", s._path);
            s.Profiles = new();
        }
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Profiles, Json));
        File.Move(tmp, _path, overwrite: true);
    }

    /// <summary>
    /// 最も似ている画法（同じ顧客なら SameCustomerBonus を足して比べる）。MatchThreshold 未満なら null。
    /// Similarity は加点前の値。
    /// </summary>
    public (StyleProfile Profile, double Similarity)? FindBest(double[] fingerprint, long? customerId)
    {
        var best = Profiles
            .Select(p => (p, sim: DrawingFingerprint.Similarity(p.Fingerprint, fingerprint)))
            .Select(x => (x.p, x.sim, rank: x.sim + (customerId != null && x.p.CustomerId == customerId ? SameCustomerBonus : 0)))
            .OrderByDescending(x => x.rank).ThenByDescending(x => x.p.LastUsed).FirstOrDefault();
        if (best.p == null || best.sim < MatchThreshold) return null;
        return (best.p, best.sim);
    }

    /// <summary>
    /// 図面の画法と、その図面で使った（確定した）設定を覚える。同じ顧客でほぼ同じ指紋（SameStyleThreshold 以上）の画法があれば
    /// 設定を新しいものに更新し、無ければ追加する。上限を超えたら最後に使った日時が古いものから捨てる。
    /// </summary>
    public StyleProfile Remember(double[] fingerprint, long? customerId, TrialSettings settings, string source)
    {
        var same = Profiles
            .Where(p => p.CustomerId == customerId)
            .Select(p => (p, sim: DrawingFingerprint.Similarity(p.Fingerprint, fingerprint)))
            .Where(x => x.sim >= SameStyleThreshold)
            .OrderByDescending(x => x.sim).Select(x => x.p).FirstOrDefault();
        if (same != null)
        {
            same.Settings = settings;
            same.Fingerprint = fingerprint;
            same.Source = source;
            same.LastUsed = DateTime.Now;
            same.Uses++;
            return same;
        }
        var p = new StyleProfile { CustomerId = customerId, Source = source, Fingerprint = fingerprint, Settings = settings };
        Profiles.Add(p);
        if (Profiles.Count > MaxProfiles)
            Profiles = Profiles.OrderByDescending(x => x.LastUsed).Take(MaxProfiles).ToList();
        return p;
    }
}
