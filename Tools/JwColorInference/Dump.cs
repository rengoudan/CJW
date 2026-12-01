using JwShapeCommon.ColorInference;


/// <summary>図面の図元を色ごとに集計して表示する（特徴量設計のための観察用）。</summary>
static class Dump
{
    public static void Run(InferenceDrawing d)
    {
        Console.WriteLine($"== {Path.GetFileName(d.Path)}  scale 1/{d.Scale}  sen {d.Sens.Count} solid {d.Solids.Count} moji {d.Mojis.Count} blockRef {d.BlockRefs}");
        var colors = d.Sens.Select(s => s.Color).Concat(d.Solids.Select(s => s.Color)).Concat(d.Mojis.Select(m => m.Color)).Distinct().OrderBy(c => c);
        foreach (var c in colors)
        {
            var ss = d.Sens.Where(s => s.Color == c).ToList();
            var so = d.Solids.Where(s => s.Color == c).ToList();
            var mo = d.Mojis.Where(m => m.Color == c).ToList();
            int h = ss.Count(s => s.IsH), v = ss.Count(s => s.IsV);
            string lens = ss.Count == 0 ? "" : $" len p10/50/90 {Pct(ss.Select(s => s.Len), .1):0.#}/{Pct(ss.Select(s => s.Len), .5):0.#}/{Pct(ss.Select(s => s.Len), .9):0.#}";
            string sol = so.Count == 0 ? "" : $" | solid {so.Count} (tri {so.Count(x => x.IsTriangle)}) size p50 {Pct(so.Select(x => x.Size), .5):0.##}";
            string mj = mo.Count == 0 ? "" : $" | moji {mo.Count} e.g. {string.Join(" ", mo.Select(m => m.Text).Distinct().Take(6))}";
            Console.WriteLine($"  color {c,3}: sen {ss.Count} (H {h} V {v} D {ss.Count - h - v}){lens}{sol}{mj}");
        }
    }

    public static double Pct(IEnumerable<double> xs, double p) => JwwColorInference.Pct(xs, p);
    static double PctOld(IEnumerable<double> xs, double p)
    {
        var a = xs.OrderBy(x => x).ToArray();
        return a.Length == 0 ? 0 : a[(int)Math.Min(a.Length - 1, Math.Floor(p * a.Length))];
    }
}
