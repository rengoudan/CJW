using JwShapeCommon.ColorInference;
// ============================================================================================
// JwColorInference — 色設定なしで jww の「色 → 用途」を推定するプロトタイプ（開発用）
//
//   JwColorInference dump  <a.jww> [...]                    色ごとの図元統計
//   JwColorInference infer <a.jww> [...]                    推定結果のみ表示
//   JwColorInference check --db <jwdata.db> --case <工事名>/<階名>=<図面.jww> [--case ...]
//                                                           推定 vs DB の顧客設定、推定色での解析結果 vs DB
// ============================================================================================
using System.Diagnostics;
using System.Text;

static class Program
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        if (args.Length >= 2 && args[0] == "dump")
        {
            foreach (var f in args.Skip(1)) Dump.Run(InferenceDrawing.Read(f));
            return 0;
        }
        if (args.Length == 3 && args[0] == "segs")
        {
            var d = InferenceDrawing.Read(args[1]);
            int c = int.Parse(args[2]);
            foreach (var x in d.Sens.Where(x => x.Color == c).Take(40)) Console.WriteLine($"  sen ({x.A.X:0.###},{x.A.Y:0.###})-({x.B.X:0.###},{x.B.Y:0.###}) len {x.Len:0.###}");
            foreach (var x in d.Solids.Where(x => x.Color == c).Take(20)) Console.WriteLine($"  solid {string.Join(" ", x.Pts.Select(p => $"({p.X:0.###},{p.Y:0.###})"))}");
            return 0;
        }
        if (args.Length >= 2 && args[0] == "infer")
        {
            foreach (var f in args.Skip(1)) Print(Infer(f));
            return 0;
        }
        // profile --db <db> --learn <工事>/<階>=<図面> [...] --open <工事>/<階>=<図面> [...]：画法の記憶の確認
        if (args.Length >= 3 && args[0] == "profile")
        {
            string? db = null;
            var learn = new List<(string, string, string)>(); var open = new List<(string, string, string)>();
            (string, string, string) Case(string s) { var eq = s.Split('=', 2); var pf = eq[0].Split('/', 2); return (pf[0], pf[1], eq[1]); }
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "--db") db = args[i + 1];
                else if (args[i] == "--learn") learn.Add(Case(args[i + 1]));
                else if (args[i] == "--open") open.Add(Case(args[i + 1]));
            }
            if (db == null || open.Count == 0) return Usage();
            ProfileSim.Run(db, learn, open);
            return 0;
        }
        // style <a.jww> [...]：画法の指紋の近さ（各図面の最も近い図面と、同じフォルダ／別フォルダの類似度の分布）
        if (args.Length >= 2 && args[0] == "style")
        {
            var items = new List<(string file, string group, double[] fp)>();
            foreach (var f in args.Skip(1))
            {
                try { items.Add((f, Path.GetFileName(Path.GetDirectoryName(f)) ?? "", DrawingFingerprint.Of(Infer(f)))); }
                catch (Exception ex) { Console.WriteLine($"  読めない {Path.GetFileName(f)}: {ex.GetType().Name}"); }
            }
            var same = new List<double>(); var other = new List<double>();
            foreach (var a in items)
            {
                var near = items.Where(b => b.file != a.file).Select(b => (b, sim: DrawingFingerprint.Similarity(a.fp, b.fp)))
                                .OrderByDescending(x => x.sim).Take(2).ToList();
                Console.WriteLine($"  {Path.GetFileName(a.file),-40} [{a.group}]  → " +
                    string.Join("  ", near.Select(x => $"{x.sim:0.000} {Path.GetFileName(x.b.file)} [{x.b.group}]")));
            }
            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count; j++)
                {
                    double sim = DrawingFingerprint.Similarity(items[i].fp, items[j].fp);
                    (items[i].group == items[j].group ? same : other).Add(sim);
                    if (items[i].group != items[j].group && sim >= 0.9)
                        Console.WriteLine($"  別フォルダで類似 {sim:0.000}: {Path.GetFileName(items[i].file)} [{items[i].group}] ⇔ {Path.GetFileName(items[j].file)} [{items[j].group}]");
                }
            string Dist(List<double> xs) => xs.Count == 0 ? "-" :
                $"n={xs.Count} min {xs.Min():0.000} p10 {JwwColorInference.Pct(xs, 0.1):0.000} p50 {JwwColorInference.Pct(xs, 0.5):0.000} p90 {JwwColorInference.Pct(xs, 0.9):0.000} max {xs.Max():0.000}";
            Console.WriteLine($"同じフォルダ: {Dist(same)}");
            Console.WriteLine($"別フォルダ  : {Dist(other)}");
            foreach (var th in new[] { 0.9, 0.93, 0.95, 0.97, 0.98 })
                Console.WriteLine($"  しきい値 {th:0.00}: 同じフォルダで一致 {same.Count(x => x >= th)}/{same.Count}  別フォルダで一致（誤り） {other.Count(x => x >= th)}/{other.Count}");
            return 0;
        }
        // parse --db <db> --case <工事名>/<階名>=<図面.jww> [--set 梁=1 --set 連結=1 ...] [--timeout 秒]
        // beams <a.jww> <out.txt>：梁の幅・端部・孔・接触を出力（変更前後の比較用）
        if (args.Length == 3 && args[0] == "beams") { BeamDump.Run(args[1], args[2]); return 0; }
        // auto <a.jww> [近接距離]：自動解析（推定＋試行解析＋IsAutoParse）の継手・切断梁・連結の結果
        if (args.Length >= 2 && args[0] == "auto") { AutoCheck.Run(args[1], args.Length >= 3 ? double.Parse(args[2]) : null); return 0; }
        if (args.Length >= 3 && args[0] == "parse")
        {
            string? db = null; string? cs = null; int timeout = 60;
            var sets = new Dictionary<string, int>();
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "--db") db = args[i + 1];
                else if (args[i] == "--case") cs = args[i + 1];
                else if (args[i] == "--timeout") timeout = int.Parse(args[i + 1]);
                else if (args[i] == "--set") { var kv = args[i + 1].Split('=', 2); sets[kv[0]] = int.Parse(kv[1]); }
            }
            if (db == null || cs == null) return Usage();
            var eq = cs.Split('=', 2); var pf = eq[0].Split('/', 2);
            ParseOne.Run(eq[1], Check.LoadTruth(db, pf[0], pf[1]), sets, timeout);
            return 0;
        }
        if (args.Length >= 3 && args[0] == "trial")
        {
            string? db = null;
            var cases = new List<(string project, string floor, string jww)>();
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "--db") db = args[i + 1];
                else if (args[i] == "--case") { var eq = args[i + 1].Split('=', 2); var pf = eq[0].Split('/', 2); cases.Add((pf[0], pf[1], eq[1])); }
            }
            if (db == null || cases.Count == 0) return Usage();
            foreach (var (project, floor, jww) in cases)
            {
                var inf = Infer(jww);
                Check.Trial(jww, Check.LoadTruth(db, project, floor), inf);
            }
            return 0;
        }
        if (args.Length >= 3 && args[0] == "check")
        {
            string? db = null;
            var cases = new List<(string project, string floor, string jww)>();
            for (int i = 1; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "--db") db = args[i + 1];
                else if (args[i] == "--case")
                {
                    var eq = args[i + 1].Split('=', 2);
                    var pf = eq[0].Split('/', 2);
                    cases.Add((pf[0], pf[1], eq[1]));
                }
            }
            if (db == null || cases.Count == 0) return Usage();
            int ok = 0, total = 0;
            foreach (var (project, floor, jww) in cases)
            {
                var inf = Infer(jww);
                var truth = Check.LoadTruth(db, project, floor);
                Console.WriteLine($"   （DB: 工事「{project}」階「{floor}」）");
                var (o, t) = Check.Run(jww, truth, inf);
                ok += o; total += t;
            }
            Console.WriteLine($"\n結果: 用途の色 {ok}/{total} 一致");
            return ok == total ? 0 : 1;
        }
        return Usage();
    }

    static int Usage()
    {
        Console.WriteLine("usage: JwColorInference dump|infer <a.jww> [...]");
        Console.WriteLine("       JwColorInference check --db <jwdata.db> --case <工事名>/<階名>=<図面.jww> [...]");
        Console.WriteLine("       JwColorInference trial --db <jwdata.db> --case <工事名>/<階名>=<図面.jww> [...]   試行解析で採用する設定");
        return 2;
    }

    static JwwColorInference Infer(string path)
    {
        var sw = Stopwatch.StartNew();
        var d = InferenceDrawing.Read(path);
        var inf = new JwwColorInference(d);
        inf.Run();
        Console.WriteLine($"\n== {Path.GetFileName(path)}  （推定 {sw.ElapsedMilliseconds}ms）");
        return inf;
    }

    static void Print(JwwColorInference inf)
    {
        foreach (var r in inf.Roles)
            Console.WriteLine($"  {r.Name,-4} 色 {(r.Color < 0 ? "なし" : r.Color.ToString()),3}{(r.Method == null ? "" : "/" + r.Method),-6} 確信度 {r.Confidence:0.00}  {r.Evidence}");
    }
}
