using JwCore;

namespace JwShapeCommon
{
    /// <summary>
    /// B/BG 统计与最终修正。
    ///
    /// 业务规则（梁符号）：
    ///   · 端部记号：B 端（含 Center）= "B"、G 端 = "G"、J 端 = "J"；两端组合规范化为 B 在前、G 在 J 前
    ///     （BB→B、GG→G、JJ 保持 JJ、GB→BG、JB→BJ、JG→GJ）。
    ///   · 芯々长 XXLength = (终点中心 − 起点中心) × 比例；以 K 柱宽度的一半为模数：
    ///     整除 → "{记号}{倍数}A"，有余数 → "{记号}{倍数}+{余数}"。
    ///   · 2026年4月18日：同一初始符号的梁按形状签名再分组；只有一种形状时去掉末尾 A，
    ///     多种形状时按组依次加后缀（含 "+" 的用 GetSuffixK，否则用 GetSuffix）。
    /// </summary>
    public partial class JwFileHandle
    {
        public List<JwLinkPart> AllLinkPart = new List<JwLinkPart>();

        /// <summary>部材总数</summary>
        public int GouJianZongshu { get; set; }

        public int BBCount { get; set; }

        public int BGCount { get; set; }

        private void CountLinkParts()
        {
            GouJianZongshu = AllLinkPart.Count;
            BBCount = AllLinkPart.Count(t => t.GouJianType == GouJianType.B);
            BGCount = AllLinkPart.Count(t => t.GouJianType == GouJianType.BG);
            JwLogging.AppLog.Debug("B/BG 集計 all={All} B={B} BG={BG}", GouJianZongshu, BBCount, BGCount);
        }

        /// <summary>
        /// 修正梁的绝对位置、长度并生成梁符号。
        /// 2026年4月20日 只有是 G 或者 J 才进行修正，其他的按照实际测量值进行计算（待修改）
        /// </summary>
        private void Revision()
        {
            int module = (int)JwFileConsts.Ktype / 2;
            foreach (var beam in Beams)
            {
                if (beam.DirectionType == BeamDirectionType.Horizontal)
                {
                    beam.AbsolutePD = Math.Round(beam.TopLeft.X, 6);
                    double span = beam.TopRight.X - beam.TopLeft.X;
                    beam.WidthScale = Math.Round(span * JwFileConsts.JwScale, 0);
                    beam.Width = Math.Round(span, 2);
                }
                else if (beam.DirectionType == BeamDirectionType.Vertical)
                {
                    beam.AbsolutePD = Math.Round(beam.BottomLeft.Y, 6);
                    double span = beam.TopLeft.Y - beam.BottomLeft.Y;
                    beam.HeightScale = Math.Round(span * JwFileConsts.JwScale, 0);
                    beam.Height = Math.Round(span, 2);
                }

                double centerToCenter = beam.EndCenter - beam.StartCenter;
                beam.XXLength = Math.Round(Math.Round(centerToCenter, 2) * JwFileConsts.JwScale, 0);
                beam.Length = Math.Max(beam.HeightScale, beam.WidthScale);
                beam.InitialBeamCode = InitialBeamCode(beam, module);
            }
            AssignBeamCodes(Beams);
        }

        /// <summary>2026年12月10日 败方接 200 胜方时，梁符号计算用芯长的扣减量（mm）</summary>
        private const double Winner200CodeDeduction = 50;

        private static string InitialBeamCode(JwBeam beam, int module)
        {
            string prefix = NormalizePrefix(EndMark(beam.StartTelosType), EndMark(beam.EndTelosType));
            // 2026年12月10日 败方接在 200 胜方上（任一 G 端）时，梁符号用的芯长减 50mm（两端都是也只减一次）。
            // 只影响梁符号，beam.XXLength 本身不变（描画・CSV・长度不受影响）。
            bool on200Winner = (beam.StartTelosType == KongzuType.G && beam.StartWinnerIs200)
                            || (beam.EndTelosType == KongzuType.G && beam.EndWinnerIs200);
            double codeLength = on200Winner ? beam.XXLength - Winner200CodeDeduction : beam.XXLength;
            double rest = codeLength % module;
            int units = (int)codeLength / module;
            return rest == 0
                ? string.Format("{0}{1}A", prefix, units)
                : string.Format("{0}{1}+{2}", prefix, units, Math.Round(rest, 0));
        }

        private static string EndMark(KongzuType type) => type == KongzuType.Center ? "B" : type.ToString();

        private static string NormalizePrefix(string start, string end)
        {
            if (start == end)
            {
                return start == "J" ? "JJ" : start;
            }
            var pair = start + end;
            return pair switch
            {
                "GB" => "BG",
                "JB" => "BJ",
                "JG" => "GJ",
                _ => pair
            };
        }

        private static void AssignBeamCodes(List<JwBeam> beams)
        {
            foreach (var group in beams.GroupBy(t => t.InitialBeamCode).ToList())
            {
                if (group.Count() == 1)
                {
                    group.First().BeamCode = group.Key;
                    continue;
                }

                var bySignature = group.GroupBy(b => b.GetBeamSignature()).ToList();
                string baseCode = group.Key.EndsWith("A") ? group.Key[..^1] : group.Key;
                if (bySignature.Count == 1)
                {
                    foreach (var b in bySignature[0]) b.BeamCode = baseCode;
                    continue;
                }

                bool hasRest = baseCode.Contains("+");
                for (int i = 0; i < bySignature.Count; i++)
                {
                    string code = baseCode + (hasRest ? JwExtend.GetSuffixK(i) : JwExtend.GetSuffix(i));
                    foreach (var b in bySignature[i]) b.BeamCode = code;
                }
            }
        }
    }
}
