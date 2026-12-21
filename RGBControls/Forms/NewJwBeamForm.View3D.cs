using JwBeam3D;
using JwBeam3D.Building;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年11月21日 梁の 3D 表示（2D 図と切り替え）。
    /// 3D は画面下部の CSV プレビュー（uiTextBox1）をそのまま解析して描画するため、
    /// 表示中の CSV・3D・加工機へ渡すデータが常に一致する。
    /// 3D コントロールは初めて「3D」を選んだときに生成する（WPF の初期化を必要時まで遅らせる）。
    /// </summary>
    public partial class NewJwBeamForm
    {
        private Beam3DControl? _beam3D;
        private RadioButton? _radio2D;
        private RadioButton? _radio3D;

        private void InitViewSwitch()
        {
            if (_radio2D != null) return;

            _radio2D = MakeViewRadio("2D 図", true);
            _radio3D = MakeViewRadio("3D 表示", false);
            _radio3D.CheckedChanged += (s, e) => ApplyViewMode();

            var strip = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 40,
                Padding = new Padding(8, 4, 8, 0),
                WrapContents = false,
            };
            strip.Controls.Add(_radio2D);
            strip.Controls.Add(_radio3D);
            panel6.Controls.Add(strip);
            strip.SendToBack(); // Dock=Top を先に確定させ、残りを図に使う
            InitAddHole(strip); // 2026年12月4日 穴追加（NewJwBeamForm.AddHole.cs）

            uiTextBox1.TextChanged += (s, e) => { if (_radio3D.Checked) _beam3D?.ShowCsv(uiTextBox1.Text); };
        }

        private static RadioButton MakeViewRadio(string text, bool isChecked) => new()
        {
            Text = text,
            Checked = isChecked,
            Appearance = Appearance.Button,
            AutoSize = false,
            Size = new Size(110, 32),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0, 0, 6, 0),
            FlatStyle = FlatStyle.Flat,
        };

        private void ApplyViewMode()
        {
            bool show3D = _radio3D?.Checked == true;
            if (show3D && !RGBControls.Classes.LicenseGate.Require(JwLicense.Features.View3D)) // 2026年12月8日 ライセンス
            {
                _radio2D!.Checked = true; // 2D に戻す（_radio3D の CheckedChanged でもう一度ここに来る）
                return;
            }
            if (show3D && _beam3D == null)
            {
                // 2D 図と同じく、CSV 1 行（縦穴数1）を EllipseSpacing ピッチの 2 穴で表示する
                _beam3D = new Beam3DControl { Dock = DockStyle.Fill, PairPitch = JwShapeCommon.JwFileConsts.EllipseSpacing };
                panel6.Controls.Add(_beam3D);
            }
            if (_beam3D != null)
            {
                _beam3D.Visible = show3D;
                if (show3D)
                {
                    _beam3D.BringToFront();
                    _beam3D.ShowCsv(uiTextBox1.Text);
                    _ = ShowBeamFittingsAsync();
                }
            }
            if (_singleBeamShow != null) _singleBeamShow.Visible = !show3D;
        }

        // 2026年12月21日 3D にこの梁の金物（B・BG）を建物全体の 3D と同じ形で出す。階のデータは保存済みのもの（階ごとに 1 回だけ読む）
        private BuildingFloor? _fitFloor;
        private string? _fitFloorSubId;
        private int _fitRequest;

        private async Task ShowBeamFittingsAsync()
        {
            if (_beam3D == null) return;
            int req = ++_fitRequest;
            string? subId = beamData?.JwProjectSubDataId;
            try
            {
                if (string.IsNullOrEmpty(subId))
                {
                    _beam3D.SetFittings(null, null, "金物：この梁はまだ保存されていないため表示できません");
                }
                else
                {
                    if (_fitFloorSubId != subId)
                    {
                        var service = _jwProjectMainService;
                        var sub = await service.FindSubData(s => s.Id == subId);
                        if (sub != null)
                        {
                            await service.LoadSubCollectionAsync(sub);
                            _fitFloor = RGBControls.Classes.Building3DMapper.ToFloor(sub, withHoles: false);
                        }
                        else _fitFloor = null;
                        _fitFloorSubId = subId;
                    }
                    if (req != _fitRequest) return; // 読み込み中に梁が切り替わった
                    _beam3D.SetFittings(_fitFloor, _jwbeam.Id, _fitFloor == null ? "金物：階のデータを読めません" : null);
                }
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "梁の 3D：金物を読み込めません {Beam}", _jwbeam?.BeamCode);
                _beam3D.SetFittings(null, null, "金物を読み込めませんでした");
            }
            if (req == _fitRequest && _radio3D?.Checked == true) _beam3D.ShowCsv(uiTextBox1.Text);
        }
    }
}
