using JwBeam3D;
using JwBeam3D.Building;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年11月21日 梁の 3D 表示。
    /// 3D は右側の CSV プレビュー（uiTextBox1）をそのまま解析して描画するため、
    /// 表示中の CSV・3D・加工機へ渡すデータが常に一致する。
    /// 2026年12月22日 2D／3D の切り替えをやめ、2D（上）・3D（下）を同時に表示する。3D は窓を開いたとき（Shown）に生成する。
    /// </summary>
    public partial class NewJwBeamForm
    {
        private Beam3DControl? _beam3D;
        private bool _viewAreaReady;

        private void InitViewArea()
        {
            if (_viewAreaReady) return;
            _viewAreaReady = true;

            InitAddHole(viewBar); // 2026年12月4日 穴追加（NewJwBeamForm.AddHole.cs）

            if (RGBControls.Classes.LicenseGate.Has(JwLicense.Features.View3D)) // 2026年12月8日 ライセンス
            {
                // 2D 図と同じく、CSV 1 行（縦穴数1）を EllipseSpacing ピッチの 2 穴で表示する
                _beam3D = new Beam3DControl { Dock = DockStyle.Fill, PairPitch = JwShapeCommon.JwFileConsts.EllipseSpacing };
                panel3D.Controls.Add(_beam3D);
                uiTextBox1.TextChanged += (s, e) => Update3D();
            }
            else
            {
                panel3D.Controls.Add(new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = SystemColors.GrayText,
                    Text = "3D 表示は現在のライセンスではご利用いただけません。",
                });
            }
            Update3D();
        }

        // 2026年12月22日 同じ内容（CSV・梁）なら描き直さない（CSV の更新と梁の切り替えの両方から呼ばれるため）
        private string? _shownCsv;
        private string? _shownBeamId;
        private int _fitRequest;

        /// <summary>
        /// 表示中の梁の 3D を描き直す。
        /// 2026年12月22日 梁はすぐ描く（金物の読み込みを待たない）。階データが読み込み済みなら金物も一緒に、
        /// まだなら読み込み後に金物だけ足す（カメラはそのまま）。
        /// </summary>
        private void Update3D()
        {
            if (_beam3D == null) return;
            string csv = uiTextBox1.Text;
            string? beamId = _jwbeam?.Id;
            if (csv == _shownCsv && beamId == _shownBeamId) return;
            bool beamChanged = beamId != _shownBeamId;
            _shownCsv = csv;
            _shownBeamId = beamId;

            int req = ++_fitRequest;
            string? subId = beamData?.JwProjectSubDataId;
            if (string.IsNullOrEmpty(subId))
            {
                _beam3D.SetFittings(null, null, "金物：この梁はまだ保存されていないため表示できません");
            }
            else if (RGBControls.Classes.FittingFloorCache.TryGet(subId, out var floor))
            {
                ApplyFittings(floor);
            }
            else
            {
                // 前の梁の金物を残さない（同じ梁の描き直しなら、読み込みが終わるまで今の金物を使う）
                if (beamChanged) _beam3D.SetFittings(null, null, "金物を読み込み中…");
                _ = LoadFittingsAsync(subId, req);
            }
            _beam3D.ShowCsv(csv);
        }

        private void ApplyFittings(BuildingFloor? floor) =>
            _beam3D?.SetFittings(floor, _jwbeam.Id, floor == null ? "金物：階のデータを読めません" : null);

        // 2026年12月21日 3D にこの梁の金物（B・BG）を建物全体の 3D と同じ形で出す。階のデータは保存済みのもの（FittingFloorCache）
        private async Task LoadFittingsAsync(string subId, int req)
        {
            BuildingFloor? floor;
            try
            {
                floor = await RGBControls.Classes.FittingFloorCache.GetAsync(subId);
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "梁の 3D：金物を読み込めません {Beam}", _jwbeam?.BeamCode);
                if (req == _fitRequest && !IsDisposed)
                {
                    _beam3D?.SetFittings(null, null, "金物を読み込めませんでした");
                    _beam3D?.RefreshKeepCamera();
                }
                return;
            }
            if (req != _fitRequest || IsDisposed || _beam3D == null) return; // 読み込み中に梁が切り替わった・窓が閉じた
            ApplyFittings(floor);
            _beam3D.RefreshKeepCamera();
        }
    }
}
