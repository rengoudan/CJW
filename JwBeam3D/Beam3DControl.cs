using System;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace JwBeam3D
{
    /// <summary>
    /// WinForms から使う 3D 表示コントロール。CSV（V2.2）文字列を渡すと、その内容どおりに描画する。
    /// 画面の CSV と 3D が常に同じデータになるよう、CSV を唯一の入力にしている。
    /// </summary>
    public sealed class Beam3DControl : UserControl
    {
        private readonly Beam3DView _view = new();

        public Beam3DControl()
        {
            Controls.Add(new ElementHost { Dock = DockStyle.Fill, Child = _view });
        }

        private static bool _warmedUp;

        /// <summary>
        /// 2026年12月22日 WPF・HelixToolkit の初回読み込み（アセンブリの読み込み・JIT・WPF の初期化）を前もって済ませる。
        /// 原来程序启动后第一次打开梁画面时，3D 要多等 1 秒以上。主画面を表示した後、UI スレッドで 1 回だけ呼ぶ。
        /// 見えない 3D コントロールを 1 つ作って捨てるだけ（表示・データには影響しない）。
        /// </summary>
        public static void Warmup()
        {
            if (_warmedUp) return;
            _warmedUp = true;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using var c = new Beam3DControl { Size = new System.Drawing.Size(200, 150), Visible = true };
                c.CreateControl(); // ElementHost のハンドル作成で WPF（HwndSource）も初期化される
                c.ShowCsv(null);   // 描画経路（メッセージ表示）も一度通す
                JwLogging.AppLog.Info("3D 表示の事前読み込み {Ms}ms", sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                // 事前読み込みに失敗しても、実際に 3D を開いたときに通常どおり読み込むだけ
                JwLogging.AppLog.Warn(ex, "3D 表示の事前読み込みに失敗");
            }
        }

        /// <summary>
        /// 縦穴数 1 の CSV 行を 2 穴（Y と Y+PairPitch）で表示するときのピッチ mm。0 なら CSV どおり 1 穴。
        /// 2D 図と合わせるため、呼び出し側から JwFileConsts.EllipseSpacing を渡す。
        /// </summary>
        public double PairPitch { get; set; }

        /// <summary>
        /// 2026年12月21日 この梁の金物（B・BG）を建物全体の 3D と同じ形で表示する。floor は階のデータ（実寸 mm、穴は不要）、
        /// beamId は表示中の梁。floor が null なら金物を出さず、note を情報パネルに出す。次の ShowCsv から反映。
        /// </summary>
        public void SetFittings(Building.BuildingFloor? floor, string? beamId, string? note = null)
        {
            var beam = floor?.Beams.FirstOrDefault(b => b.Id == beamId);
            if (floor == null || beam == null)
            {
                _view.SetFittings(null, null, note ?? (floor != null ? "金物：この梁は階のデータに見つかりません（分割前の親梁など）" : null));
                return;
            }
            var (local, localBeam) = Building.FittingGeometry.ToBeamLocal(floor, beam);
            _view.SetFittings(local, localBeam, note);
        }

        /// <summary>2026年12月22日 今の梁をカメラはそのままで描き直す（SetFittings の後、金物をすぐ反映するとき）。</summary>
        public void RefreshKeepCamera() => _view.RefreshKeepCamera();

        /// <summary>B・BG にマウスを合わせたとき、金物の分解とボルトの着脱を再生するか。</summary>
        public bool FittingDemoEnabled { get => _view.FittingDemoEnabled; set => _view.FittingDemoEnabled = value; }

        /// <summary>CSV を解析して表示する。複数製品が含まれる場合は先頭の 1 本を表示。</summary>
        public void ShowCsv(string? csv)
        {
            if (string.IsNullOrWhiteSpace(csv))
            {
                _view.ShowMessage("CSV データがありません。");
                return;
            }
            try
            {
                var product = ProcessCsvParser.Parse(csv).FirstOrDefault();
                if (product == null)
                {
                    _view.ShowMessage("CSV に製品データ（START～END）がありません。");
                    return;
                }
                if (product.Size == null || !product.Size.IsH)
                {
                    _view.ShowMessage($"3D 表示は H形鋼のみ対応しています（鋼材サイズ「{product.SizeRaw}」）。");
                    return;
                }
                _view.Show(product, BeamGeometry.Place(product, PairPitch));
            }
            catch (Exception ex)
            {
                // 3D 表示の失敗で画面全体を止めない（ログには残す）
                JwLogging.AppLog.Warn(ex, "3D表示に失敗");
                _view.ShowMessage("3D 表示に失敗しました: " + ex.Message);
            }
        }
    }
}
