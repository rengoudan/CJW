using JwCore;
using JwShapeCommon.Jwbase;
using System.Drawing;

namespace JwShapeCommon
{
    public static class JwFileConsts
    {
        public static double MaxErrorValue = 5;

        #region csv参数设置

        public static int CsvHxNum = 1;
        public static double CsvHxJianju = 0.0;
        public static int CsvZxNum = 1;
        public static double CsvZxJianju = 0.0;
        public static double CsvYTiaozheng= 0.0;

        /// <summary>
        /// 2026年12月1日 加工 CSV の穴位置（先端からの距離）に小数を許可するか。
        /// false なら整数に四捨五入して出力する（JJ10A の 1789.3 → 1789 など）。appconfig.json の Csv.AllowDecimal、既定 true。
        /// </summary>
        public static bool CsvAllowDecimal = true;
        #endregion

        public static LianjieCompentType LjCompentType = LianjieCompentType.BR8;

        /// <summary>
        /// 设计图角度 梁的宽度，只有上下面
        /// </summary>
        public static double BeamWidth = 100;

        /// <summary>
        /// VPL 链接件的宽度 2026年3月7日增加
        /// 56/2 + 68
        /// </summary>
        public static double VPLCompentWidth = 96;

        /// <summary>
        /// 最少打孔策略
        /// </summary>
        public static bool MinimalStrategy = false;
        /// <summary>
        /// 2026年11月21日 试验开关：识别梁时排除退化矩形（有重复顶点、面积为 0）。默认关闭＝原有行为。
        /// </summary>
        public static bool ExcludeDegenerateRectangles = false;

        /// <summary>
        /// 未除scale的 最小链接件间距
        /// </summary>
        public static double LianjieSpacing = 43;

        /// <summary>
        /// 用来判定角度误差 2026年7月9日
        /// </summary>
        public static double JiaoduWuchazhi = 0.5;

        /// <summary>
        /// 连接头的偏移判断值 单位为mm 11+螺母11  2026年3月7日增加
        /// </summary>
        public static double LianjiePianyiPanding = 22;

        public static JwColor EWaiKongColor;

        public static double PillarCenterMax = 8;

        public static LianjieParsingMethod LianjieParsingMethod = LianjieParsingMethod.OnBeam;

        /// <summary>
        /// 2026年3月7日 增加 柱子识别方式 目前有两种 1.通过图形 2.线围成闭合的形状
        /// </summary>
        public static PillarDrawingMethod PillarDrawingMethod = PillarDrawingMethod.Shape;

        /// <summary>
        /// 2026年6月10日 应要求添加分割绘制解析方式 
        /// </summary>
        public static PillarDrawingMethod SpliteDrawingMethod= PillarDrawingMethod.Shape;

        public static KPillarType Ktype = KPillarType.A900;

        /// <summary>
        /// 2026年12月1日 自動解析：K柱の型（Ktype）を図面から判定する。
        /// 柱の識別後、K柱の2つの正方形の中心間距離×縮尺（900／910）の多数決で決める（JwFileHandle.InferKPillarType）。
        /// false のときは解析設定画面で選んだ Ktype をそのまま使う。
        /// </summary>
        public static bool KtypeAuto = false;

        /// <summary>
        /// 单位为mm 实际的宽度
        /// </summary>
        public static double KWidth = 1000;

        /// <summary>
        /// 同上实际的 单位为mm
        /// </summary>
        public static double KErrorMargin = 60;

        public static System.Drawing.Color[] JwFileColors =new System.Drawing.Color[] { System.Drawing.Color.Red, System.Drawing.Color.Green, System.Drawing.Color.Yellow, System.Drawing.Color.Blue, System.Drawing.Color.White, System.Drawing.Color.Purple, System.Drawing.Color.Orange, System.Drawing.Color.Sienna,System.Drawing.Color.Navy, System.Drawing.Color.LightCoral, Color.LawnGreen, Color.LightBlue, Color.LightGoldenrodYellow, Color.Magenta };

        public static int BRParseColore = 1;

        public static int BRParseStyle = 1;


        /// <summary>梁の識別範囲の基準値（「識別範囲エラー」の補正を足す前の値）</summary>
        public const double DefaultMaxBeamScope = 100;

        /// <summary>
        /// 梁の識別範囲 = DefaultMaxBeamScope + 解析設定画面の「識別範囲エラー」。
        /// 2026年11月29日 以前は確定のたびに現在値へ足していたため、設定画面を開いて確定するたびに値が増え続けていた。
        /// 注意：現時点では解析処理のどこからも参照されていない。
        /// </summary>
        public static double MaxBeamScope = DefaultMaxBeamScope;

        /// <summary>
        /// 文字中点 和所标识对象中间距离最大偏差值
        /// </summary>
        public static double TextParseMaxDistance = 100;

        public static double TextParseChuizhiMaxDistance = 100;

        public static double Lianghoudu = 5.5;


        #region G端口
        public static double Gjubian = 35;

        /// <summary>
        /// 2026年8月28日 无论是35 还是27 间距都是5
        /// </summary>
        public static double Gjianju = 5;

        /// <summary>
        /// 2026年12月1日 勝方が 200mm 梁のときの勝方と敗方の隙間（mm）。解析設定で変更できる。既定は 100mm 勝方と同じ 5。
        /// </summary>
        public static double Gjianju200 = 5;

        /// <summary>
        /// 旧：勝方 100mm 前提の「勝方中心線 → 敗方端面」の距離（50 + 5）。
        /// 2026年12月1日 以降は勝方の幅で決まる <see cref="WinnerGOffset"/> を使う。
        /// </summary>
        public static double GBianjuZhongxin = 55;

        /// <summary>
        /// 2026年12月1日 梁の幅の区分を判定する許容差（mm）。測った幅が 100±この値 / 200±この値 に入らない梁は警告する。
        /// </summary>
        public static double BeamWidthTolerance = 15;

        /// <summary>
        /// 2026年12月1日 幅が 100 / 200 のどちらでもない矩形（隣り合う梁の線で囲まれた矩形など）を梁から除外する。
        /// </summary>
        public static bool ExcludeUnknownWidthBeams = true;

        /// <summary>測った幅（mm）を 100 / 200 の区分に分ける（近い方）。</summary>
        public static BeamWidthType ClassifyBeamWidth(double widthMm) =>
            widthMm >= 150 ? BeamWidthType.W200 : BeamWidthType.W100;

        /// <summary>測った幅が区分の公称値から許容差以内か</summary>
        public static bool IsKnownBeamWidth(double widthMm) =>
            Math.Abs(widthMm - (int)ClassifyBeamWidth(widthMm)) <= BeamWidthTolerance;

        /// <summary>勝方と敗方の隙間（mm）：勝方 200 は設定値、それ以外は従来の Gjianju</summary>
        public static double WinnerGap(BeamWidthType winner) =>
            winner == BeamWidthType.W200 ? Gjianju200 : Gjianju;

        /// <summary>
        /// 2026年12月1日 G 端：勝方の中心線から敗方の端面までの距離（mm）= 勝方の公称幅/2 + 隙間。
        /// 勝方 100 → 50 + 5 = 55（従来の GBianjuZhongxin と同じ）、勝方 200 → 100 + 5 = 105。
        /// 公称幅を使うのは、図面の測定誤差（99.99 など）で孔位置がずれないようにするため。
        /// </summary>
        public static double WinnerGOffset(BeamWidthType winner) => (int)winner / 2.0 + WinnerGap(winner);

        /// <summary>
        /// 2026年12月1日 解析時に付ける梁の大まかな型（具体的な型番は予算作成時に選び、BeamXHName に書き戻す）
        /// </summary>
        public static string GenericBeamName(BeamWidthType t) => t == BeamWidthType.W200 ? "H-200x200" : "H-200x100";

        //public static double
        #endregion


        /// <summary>
        /// B构建 孔间距
        /// </summary>
        public static double Kongjing = 56;

        public static double PianchaLianjieValue = 84;

        /// <summary>
        /// 2026年12月10日 連結（BR8）取付点の位置（mm）。[勝方, 敗方]（0 = 幅 100、1 = 幅 200）。
        ///   LianjieSide：勝方の中心線 → 取付点（勝方の幅方向）
        ///   LianjieAlong：敗方の孔組中心（G 孔）→ 連結孔・取付点（勝方の長さ方向）
        /// 「連結の設定」（LianjieOffsetForm）で変更、appconfig.json（LianjieOffsets）に保存、起動時に読み込む。
        /// 既定の 100/100 は従来と同じ（Side = EllipseSpacing/2 = 28、Along = PianchaLianjieValue = 84）。
        /// </summary>
        public static readonly double[,] LianjieSideDefault = { { 28, 28 }, { 78, 78 } };
        public static readonly double[,] LianjieAlongDefault = { { 84, 134 }, { 84, 134 } };
        public static double[,] LianjieSide = (double[,])LianjieSideDefault.Clone();
        public static double[,] LianjieAlong = (double[,])LianjieAlongDefault.Clone();

        /// <summary>
        /// 2026年12月16日 同じ位置の両側に敗方があり幅が 100 と 200 のとき、連結孔は敗方 200 の LianjieAlong を優先する。
        /// 100 側にしか連結がない場合の扱い：true（既定）= 敗方 200 の値、false = 敗方 100 の値。
        /// 「連結の設定」で変更（appconfig.json LianjieOffsets.Opposite200Always）。
        /// </summary>
        public const bool LianjieOpposite200AlwaysDefault = true;
        public static bool LianjieOpposite200Always = LianjieOpposite200AlwaysDefault;

        /// <summary>
        /// 2026年12月16日 両側の敗方を「同じ位置」とみなす中心線の差（mm、この値未満）。0 = 同じ位置とみなさない（敗方 200 を優先しない）。
        /// 同じ位置なら、両側とも敗方 200 の中心線から敗方 200 の LianjieAlong だけ離した位置に連結孔をあける。
        /// 「連結の設定」で変更（appconfig.json LianjieOffsets.SamePositionTolerance）。
        /// </summary>
        public const double LianjieSamePositionToleranceDefault = 10;
        public static double LianjieSamePositionTolerance = LianjieSamePositionToleranceDefault;

        /// <summary>
        /// 2026年12月10日 敗方の G 端が 200×200 の勝方に接するとき、梁符号用の芯長から差し引く量（mm）。
        /// 片端だけ該当 → OneEnd（既定 50）、両端とも該当 → BothEnds（既定 100）。
        /// 「連結の設定」で変更（appconfig.json LianjieOffsets.Winner200CodeDeductionOneEnd / BothEnds）。
        /// </summary>
        public const double Winner200CodeDeductionOneEndDefault = 50;
        public const double Winner200CodeDeductionBothEndsDefault = 100;
        public static double Winner200CodeDeductionOneEnd = Winner200CodeDeductionOneEndDefault;
        public static double Winner200CodeDeductionBothEnds = Winner200CodeDeductionBothEndsDefault;

        /// <summary>
        /// 2026年12月10日 200×200 勝方の連結端点孔の CSV 行（Y 座以降）。Manual = false なら従来どおり自動。
        /// 「連結の設定」で変更（appconfig.json LianjieOffsets.Winner200Csv*）。
        /// </summary>
        public static LianjieCsvTail Winner200LianjieCsv = new();

        private static int WidthIndex(BeamWidthType? t) => t == BeamWidthType.W200 ? 1 : 0;

        /// <summary>勝方中心線から連結取付点までの距離（mm）</summary>
        public static double LianjieSideMm(BeamWidthType? winner, BeamWidthType? loser) =>
            LianjieSide[WidthIndex(winner), WidthIndex(loser)];

        /// <summary>敗方の孔組中心から連結孔・取付点までの距離（mm）</summary>
        public static double LianjieAlongMm(BeamWidthType? winner, BeamWidthType? loser) =>
            LianjieAlong[WidthIndex(winner), WidthIndex(loser)];

        /// <summary>
        /// 2026年12月1日 G 端上下（翼缘）的追加孔列与 K柱・下階柱的翼缘孔列的最小中心距（mm）。
        /// 小于此值时去掉 G 端的追加孔列（优先保留柱的上下孔），该梁作为「要確認」提示。0 = 不去掉。
        /// 可在「穴の設定」（HoleFlagRuleForm）中修改，保存在 appconfig.json（HoleRules.GExtraPillarMinGap），启动时读入。
        /// </summary>
        public static double GExtraPillarMinGap = GExtraPillarMinGapDefault;

        /// <summary>2026年12月1日 GExtraPillarMinGap の既定値（mm）</summary>
        public const double GExtraPillarMinGapDefault = 45;

        /// <summary>
        /// jww
        /// 转换过来的 读取到小数点第几位 0的话 不做改变
        /// </summary>
        public static int PickPrecision = 6;

        /// <summary>
        /// 现实里的 孔直径  需要 按比例计算
        /// </summary>
        public static double EllipseDiameter = 17;

        /// <summary>
        /// 现实里的孔距 同上
        /// </summary>
        public static double EllipseSpacing = 56;

        //标准间隙 图 8厘米？  程序里需要除 jwscale
        public static double JwJianxi = 120;

        public static double GoujianWidth = 100;

        public static double GoujianHeight = 48;

        /// <summary>
        /// 切割标识距离
        /// </summary>
        public static double NearSpliteMax = 1;

        /// <summary>
        /// jw 设计图纸 标注的缩放比例 默认为100
        /// </summary>
        public static double JwScale = 100;

        /// <summary>
        /// 获取保留小数点的位数
        /// </summary>
        public static int JiangjingduInt
        {
            get
            {
               return  (int)Math.Log(JwFileConsts.JwScale, 10);
            }
        }

        /// <summary>
        /// 2026年11月29日 梁の幅・高さを丸める桁数（JiangjingduInt - 2、Math.Round が受け付ける 0～15 に収める）。
        /// 縮尺が 1/100 より大きい図面（1/50 など）では JiangjingduInt - 2 が負になり「梁線の変換」で例外になっていた。
        /// </summary>
        public static int SizeRoundDigits => Math.Clamp(JiangjingduInt - 2, 0, 15);

        /// <summary>
        /// 识别梁的 颜色编号
        /// </summary>
        public static int BeamParseColorNumber = 0;

        /// <summary>
        /// 梁xia
        /// </summary>
        public static JwColor BeamParseColor;

        /// <summary>
        /// 梁的分割标识符
        /// </summary>
        public static JwColor BeamSplitParseColor;

        /// <summary>
        /// 柱子 识别颜色
        /// </summary>
        public static JwColor BeamPillarParseColor;

        public static JwPenStyle PillarPenStyle;

        public static JwPenStyle SplitPenStyle;

        /// <summary>
        /// 施工链接部件
        /// </summary>
        public static JwColor LianjieParseColor;

        /// <summary>
        /// 识别梁旁边的类型 文字颜色编号
        /// </summary>
        public static int BeamSymbolTextColorNumber = 0;

        public static JwColor BeamSymbolTextColor;

        public static List<JwColor> JwColors;

        public static List<JwColor> GetJwColors()
        {
            if(JwColors == null)
            {
                JwColors=new List<JwColor>();
                for (int i = -1; i < 15; i++)
                {
                    string s;
                    if (i == -1)
                    {
                        s = "線⾊番号";
                    }
                    else
                    {
                        s = string.Format("lc{0}", i);
                    }
                    
                    JwColors.Add(new JwColor { JwColorName = s, ColorNumber = i });
                }
            }
            return JwColors;
        }


        public static List<JwPenStyle> JwPenStyles;

        public static List<JwPenStyle> GetJwPenStyles()
        {
            if(JwPenStyles == null)
            {
                JwPenStyles=new List<JwPenStyle>();
                for(int i = -1;i < 15; i++)
                {
                    string s;
                    if (i == -1)
                    {
                        s = "線種番号";
                    }
                    else
                    {
                        s = string.Format("ls{0}", i);
                    }
                    JwPenStyles.Add(new JwPenStyle { JwPenStyleName=s,StyleNumber = i });
                }
            }
            return JwPenStyles;
        }

    }
}
