using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using JwCore;
using JwwHelper;

namespace JwShapeCommon
{
    /// <summary>標題欄・製作数表に書く内容。分からない項目は空のままにする（欄は空欄になる）。</summary>
    public class BeamFrameInfo
    {
        public string ProjectName { get; set; } = "";
        public string FloorName { get; set; } = "";
        public string BeamCode { get; set; } = "";
        public DateTime Date { get; set; } = DateTime.Today;
        /// <summary>モジュール（900／910 mm）</summary>
        public int? Module { get; set; }
        /// <summary>工事全体の同じ梁符号の梁：1 本ごとの（階名, 工区）。null なら製作数は空欄。</summary>
        public List<(string Floor, string GongQu)>? SameCodeBeams { get; set; }
    }

    /// <summary>
    /// 2026年12月26日 梁 1 本の JWW 出力（梁画面）に A3 の外枠・標題欄を付ける。
    /// ・外枠・表・固定文字・ロゴは Resources\BeamFrame.jww（実際の梁図から梁と可変の文字を除いたもの）。座標は用紙の mm、用紙の中心が原点。
    /// ・梁の図は DrawToJwwwSingle の結果をそのまま使い、1/20（入らなければ 1/25、1/30…）に拡大して枠の中に置く。DrawToJwwwSingle は変更しない。
    /// </summary>
    public static class BeamFrameDrawing
    {
        /// <summary>縮尺の候補。先頭から順に、枠に入る最初のものを使う。</summary>
        private static readonly int[] Scales = { 20, 25, 30, 40, 50, 60, 75, 100, 150, 200, 300, 500 };

        // 梁の図を置く範囲：外枠の内側で、右下の工区表（上端 -22.3）より上
        private const double AreaLeft = -195, AreaRight = 195, AreaBottom = -18, AreaTop = 132;

        private const string FontName = "ＭＳ ゴシック";

        /// <summary>外枠付きの図を作る。返り値は使った縮尺の分母。</summary>
        public static int Write(JwBeam beam, BeamFrameInfo info, string path)
        {
            // 文字は Jw_cad 自身と同じ Shift-JIS で書く。UTF-16 だと日本語以外の Windows の Jw_cad で標題の文字が化ける
            using var writer = new JwwWriter { WriteAnsiStrings = true };
            using (var s = OpenFrame()) writer.InitHeader(s);
            var reader = new JwwReader();
            using (var s = OpenFrame()) reader.Read(s);

            var (shapes, scale) = PlaceBeam(beam);
            Array.Fill(writer.Header.m_adScale, scale);

            foreach (var d in reader.DataList) writer.AddData(d);
            foreach (var d in TitleTexts(info, scale)) writer.AddData(d);
            foreach (var d in shapes) writer.AddData(d);
            writer.Write(path);
            return scale;
        }

        private static Stream OpenFrame() =>
            typeof(BeamFrameDrawing).Assembly.GetManifestResourceStream("JwShapeCommon.BeamFrame.jww")
            ?? throw new InvalidOperationException("梁図の外枠データ（BeamFrame.jww）が見つかりません。");

        #region 梁の図の拡大・配置

        private static (List<JwwData> Shapes, int Scale) PlaceBeam(JwBeam beam)
        {
            foreach (var scale in Scales)
            {
                // 拡大で座標を書き換えるので、縮尺ごとに作り直す
                var shapes = beam.DrawToJwwwSingle();
                Enlarge(beam, shapes, scale);
                var (x0, y0, x1, y1) = Bounds(shapes);
                if (x1 - x0 > AreaRight - AreaLeft || y1 - y0 > AreaTop - AreaBottom)
                {
                    if (scale != Scales[^1]) continue;
                }
                double dx = (AreaLeft + AreaRight - x0 - x1) / 2, dy = (AreaBottom + AreaTop - y0 - y1) / 2;
                foreach (var d in shapes) Map(d, x => x + dx, (y, _) => y + dy, 1);
                return (shapes, scale);
            }
            throw new InvalidOperationException("unreachable");
        }

        /// <summary>
        /// 元の図は 1/JwScale。梁方向・穴・板厚は実寸 ÷ JwScale だが、面の幅・面の間隔・寸法線の位置・文字は 1/100 相当の固定値なので、
        /// JwScale が 100 以外の階では倍率を分ける（分けないと面の幅と穴の間隔の比が狂う）。
        /// </summary>
        private static void Enlarge(JwBeam beam, List<JwwData> shapes, int scale)
        {
            double real = JwFileConsts.JwScale / scale;
            if (beam.DirectionType == BeamDirectionType.QingXie)
            {
                // 斜めの梁は伏図と同じ図。符号の文字（2×3mm）は用紙上の大きさなので拡大しない
                foreach (var d in shapes) Map(d, x => x * real, (y, _) => y * real, d is JwwMoji ? 1 : real);
                return;
            }

            double layout = 100d / scale;
            double length = beam.Length / JwFileConsts.JwScale;
            var (top, web, bottom) = beam.SinglePreviewFaceY();
            double[] centers = { top, web, bottom };
            // 面の中の横線：フランジはウェブ厚の隠れ線が中心から、ウェブはフランジ厚の隠れ線が上下の端から
            double[] lineAnchors = { top, 0, -2, bottom };
            double hidden = JwFileConsts.Lianghoudu / JwFileConsts.JwScale + 1e-6;

            double X(double x) =>
                x < 0 ? x * layout : x > length ? length * real + (x - length) * layout : x * real;
            double Around(double y, double[] anchors, double limit)
            {
                double a = anchors.MinBy(c => Math.Abs(c - y));
                return Math.Abs(a - y) <= limit ? a * layout + (y - a) * real : y * layout;
            }
            double Y(double y, JwwData d) => d switch
            {
                JwwEnko => Around(y, centers, double.MaxValue),
                JwwSen s when s.m_start_y == s.m_end_y => Around(y, lineAnchors, hidden),
                _ => y * layout,
            };

            foreach (var d in shapes)
            {
                double size = d is JwwEnko ? real : layout;
                // 端部記号（B・G など）の大きさは実寸 200mm ÷ JwScale
                if (d is JwwMoji) size = real;
                // 芯が部材の外にある端（G 端など）の線・寸法は実寸の位置のまま
                Map(d, d is JwwMoji ? X : x => x * real, Y, size);
            }
        }

        private static void Map(JwwData d, Func<double, double> fx, Func<double, JwwData, double> fy, double size)
        {
            switch (d)
            {
                case JwwSen s:
                    double y0 = fy(s.m_start_y, s), y1 = fy(s.m_end_y, s);
                    (s.m_start_x, s.m_end_x, s.m_start_y, s.m_end_y) = (fx(s.m_start_x), fx(s.m_end_x), y0, y1);
                    break;
                case JwwEnko e:
                    (e.m_start_x, e.m_start_y, e.m_dHankei) = (fx(e.m_start_x), fy(e.m_start_y, e), e.m_dHankei * size);
                    break;
                case JwwTen t:
                    (t.m_start_x, t.m_start_y) = (fx(t.m_start_x), fy(t.m_start_y, t));
                    break;
                case JwwMoji m:
                    (m.m_start_x, m.m_start_y) = (fx(m.m_start_x), fy(m.m_start_y, m));
                    m.m_dSizeX *= size; m.m_dSizeY *= size; m.m_dKankaku *= size;
                    SetTextEnd(m);
                    break;
                case JwwSunpou s:
                    Map(s.m_Sen, fx, (y, _) => fy(y, s), size);
                    Map(s.m_Moji, fx, (y, _) => fy(y, s), size);
                    break;
            }
        }

        private static (double X0, double Y0, double X1, double Y1) Bounds(List<JwwData> shapes)
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            void Add(double x, double y) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            void AddText(JwwMoji m)
            {
                Add(m.m_start_x, m.m_start_y); Add(m.m_end_x, m.m_end_y);
                if (m.m_degKakudo == 0) Add(m.m_start_x, m.m_start_y + m.m_dSizeY);
                else Add(m.m_start_x - m.m_dSizeY, m.m_start_y);
            }
            foreach (var d in shapes)
            {
                switch (d)
                {
                    case JwwSen s: Add(s.m_start_x, s.m_start_y); Add(s.m_end_x, s.m_end_y); break;
                    case JwwEnko e: Add(e.m_start_x - e.m_dHankei, e.m_start_y - e.m_dHankei); Add(e.m_start_x + e.m_dHankei, e.m_start_y + e.m_dHankei); break;
                    case JwwTen t: Add(t.m_start_x, t.m_start_y); break;
                    case JwwMoji m: AddText(m); break;
                    case JwwSunpou s: Add(s.m_Sen.m_start_x, s.m_Sen.m_start_y); Add(s.m_Sen.m_end_x, s.m_Sen.m_end_y); AddText(s.m_Moji); break;
                }
            }
            return (x0, y0, x1, y1);
        }

        #endregion

        #region 標題欄・製作数

        private static List<JwwData> TitleTexts(BeamFrameInfo info, int scale)
        {
            var list = new List<JwwData>();
            // 物件名（左の欄の中央）と階名（右寄せ）。長い名前は欄に収まるまで文字を小さくする
            double nameRight = -23;
            if (info.FloorName.Trim() is { Length: > 0 } floor)
            {
                var m = Text($"({floor})", 5, -80, -22.83, -125.35, Align.Right);
                list.Add(m);
                nameRight = m.m_start_x - 3;
            }
            Put(info.ProjectName, 5, -182, nameRight, -125.48, Align.Center, -110.58);
            Put(info.BeamCode, 5, -182, -23, -134.45, Align.Center, -110.58);
            Put(info.Date.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture), 4.5, 65, 108, -131.27, Align.Center, 87.83);
            Put($"S = 1/{scale}", 4.5, 111, 153, -131.39, Align.Center, 133.28);
            if (info.Module is { } module) Put($"{module}ｍｍ", 4.5, 156, 199, -131.39, Align.Center, 178.78);

            if (info.SameCodeBeams is { Count: > 0 } beams)
            {
                // 製作数の合計（工区・階が表に無い梁も含む）
                var total = Text(beams.Count.ToString(), 10, 155.5, 172, -99.3, Align.Center, 163.7);
                total.m_nPenColor = 5;
                total.m_nMojiShu = 10;
                list.Add(total);

                var rows = beams.GroupBy(b => FloorRow(b.Floor)).ToDictionary(g => g.Key, g => g.ToList());
                for (int row = 0; row < 6; row++)
                {
                    if (!rows.TryGetValue(row, out var inRow)) continue;
                    Put(inRow.Count.ToString(), 5, 181, 191.45, -76.8 - 8 * row, Align.Right);
                    if (row >= 3) continue; // 工区表は 1F～3F
                    for (int col = 0; col < 3; col++)
                    {
                        int n = inRow.Count(b => GongQuColumn(b.GongQu) == col);
                        if (n > 0) Put(n.ToString(), 4, 155.2 + 15.175 * col, 162 + 15.175 * col, -36.39 - 8 * row, Align.Right);
                    }
                }
            }
            return list;

            void Put(string text, double size, double left, double right, double y, Align align, double? center = null)
            {
                if (!string.IsNullOrWhiteSpace(text)) list.Add(Text(text.Trim(), size, left, right, y, align, center));
            }
        }

        /// <summary>
        /// 製作数表の行：0～3＝1F～4F、4＝RF、5＝小屋、-1＝表に無い階（合計にだけ数える）。
        /// 階名は図面のファイル名なので「2F(H200)」「3FA(元図)」なども前方の階で判定する。土台は 1F に数える（元の梁図と同じ）。
        /// </summary>
        public static int FloorRow(string? floorName)
        {
            var s = (floorName ?? "").Normalize(NormalizationForm.FormKC).ToUpperInvariant();
            if (s.Contains("小屋")) return 5;
            var m = Regex.Match(s, @"(?<![0-9A-Z])([0-9]+|R)\s*(F|階)");
            if (m.Success)
            {
                if (m.Groups[1].Value == "R") return 4;
                return int.TryParse(m.Groups[1].Value, out var n) && n is >= 1 and <= 4 ? n - 1 : -1;
            }
            return s.Contains("土台") ? 0 : -1;
        }

        /// <summary>工区表の列：A・B・C＝1・2・3 工区。それ以外と未設定は -1（合計にだけ数える）。</summary>
        public static int GongQuColumn(string? gongQu) => (gongQu ?? "").Trim().ToUpperInvariant() switch
        {
            "A" => 0, "B" => 1, "C" => 2, _ => -1,
        };

        private enum Align { Center, Right }

        private static JwwMoji Text(string text, double size, double left, double right, double y, Align align, double? center = null)
        {
            var m = new JwwMoji
            {
                m_nPenColor = 2, m_strFontName = FontName, m_string = text,
                m_dSizeX = size, m_dSizeY = size, m_dKankaku = size >= 10 ? 1 : 0.5,
            };
            double width = TextWidth(m);
            if (width > right - left)
            {
                double k = (right - left) / width;
                m.m_dSizeX *= k; m.m_dSizeY *= k; m.m_dKankaku *= k;
                width = right - left;
            }
            double x = align == Align.Right ? right - width : (center ?? (left + right) / 2) - width / 2;
            m.m_start_x = Math.Max(left, Math.Min(x, right - width));
            m.m_start_y = y;
            SetTextEnd(m);
            return m;
        }

        private static void SetTextEnd(JwwMoji m)
        {
            double w = TextWidth(m), a = m.m_degKakudo * Math.PI / 180;
            m.m_end_x = m.m_start_x + w * Math.Cos(a);
            m.m_end_y = m.m_start_y + w * Math.Sin(a);
        }

        /// <summary>Jw_cad の文字列の幅：半角は幅も文字間隔も半分、最後の文字の後ろの間隔は無し。</summary>
        private static double TextWidth(JwwMoji m)
        {
            double w = 0;
            for (int i = 0; i < m.m_string.Length; i++)
            {
                char c = m.m_string[i];
                double half = c < 0x80 || (c >= 0xFF61 && c <= 0xFF9F) ? 0.5 : 1;
                w += half * m.m_dSizeX + (i < m.m_string.Length - 1 ? half * m.m_dKankaku : 0);
            }
            return w;
        }

        #endregion
    }
}
