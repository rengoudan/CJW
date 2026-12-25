using JwCore;
using JwServices;
using JwShapeCommon;
using RGBControls.Classes;
using RGBJWMain.Controls;
using System.Data;
using System.Text;

namespace RGBJWMain.Forms
{
    public partial class NewJwBeamForm : AntdUI.Window
    {
        private JwBeam _jwbeam;

        public bool IsNewBeam = false;

        private JwProjectMainService _jwProjectMainService => ServiceFactory.GetInstance().CreateJwProjectMainService();

        public NewJwBeamForm()
        {
            InitializeComponent();
        }

        private JwBeamData beamData;

        public NewJwBeamForm(JwBeam jwbeam)
        {

            //this.Name = this._jwbeam.BeamCode;

            InitializeComponent();
            this._jwbeam = jwbeam;
            beamData = _jwProjectMainService.FindBeamDataById(jwbeam.Id);

            this.pageHeader1.Text = string.Format("梁閲覧-{0}", this._jwbeam.BeamCode);
            this.uiComboBox1.Visible = false;
            this.button1.Visible = false;
            beamShow();
        }

        public NewJwBeamForm(JwBeam jwbeam, JwCanvas canvas)
        {

            //this.Name = this._jwbeam.BeamCode;

            InitializeComponent();
            this._jwbeam = jwbeam;
            beamData = _jwProjectMainService.FindBeamDataById(jwbeam.Id);


            this.uiComboBox1.Visible = false;
            this.button1.Visible = false;
            this._jwCanvas = canvas;
            beamShow();
        }

        JwCanvas _jwCanvas;

        private void beamShow()
        {
            if (_jwCanvas != null)
            {
                this.pageHeader1.Text = string.Format("梁閲覧-{0},階-{1},工区-{2}", this._jwbeam.BeamCode, this._jwCanvas.FloorName, this._jwbeam.GongQu);
            }
            else
            {
                this.pageHeader1.Text = string.Format("梁閲覧-{0}", this._jwbeam.BeamCode);
            }
            this.pageHeader1.Text += ManualHoleSuffix(); // 2026年12月4日 手動追加穴のある梁（NewJwBeamForm.AddHole.cs）

            this.panel6.Controls.Remove(_singleBeamShow);
            // 2026年12月17日 プレビューは表示専用の内容（芯・面ごとの穴・部材長）で作る。JWW 出力は従来どおり DrawToJwwwSingle
            var model = BeamPreviewModel.Create(this._jwbeam);
            _singleBeamShow = model != null ? new SingleBeamShow(model) : new SingleBeamShow(this._jwbeam.DrawToJwwwSingle());
            AttachManualHolePicking(_singleBeamShow); // 手動追加の穴をクリックして調整（NewJwBeamForm.AddHole.cs）
            _singleBeamShow.Dock = DockStyle.Fill;
            this.panel6.Controls.Add(_singleBeamShow);
            panel6.ResumeLayout(false);
            ResumeLayout(false);
        }

        SingleBeamShow _singleBeamShow;

        private void NewJwBeamForm_Shown(object sender, EventArgs e)
        {
            if (this._jwbeam != null)
            {
                //this.newSingleBeamControl1.ShowBeam = this._jwbeam;
                var csvshow = this._jwbeam.ToProcessCsv(GetFloorName(), "", 1);
                this.uiTextBox1.Text = csvshow;
                InitViewArea(); // 2026年12月22日 2D（上）・3D（下）を同時表示（NewJwBeamForm.View3D.cs）
                if (!string.IsNullOrEmpty(this._jwbeam.GongQu))
                {
                    this.select7.SelectedValue = this._jwbeam.GongQu;
                }

            }
        }

        private async void uiSymbolButton1_Click(object sender, EventArgs e)
        {
            if (_jwbeam != null)
            {
                var _jwDrawShape = new NewJwBeamJwDraw(_jwbeam);
                //JwBeamJwDraw jwDraw = new JwBeamJwDraw(_beam);
                _jwDrawShape.CreateBeam();
                var lst = _jwbeam.DrawToJwwwSingle();
                if (lst.Count > 0)
                {
                    // 2026年12月5日 作業フォルダがあれば「作業フォルダ\階\jww\梁図」へ（同名は上書き確認）。無ければ従来どおり選ぶ
                    string? foldPath = null;
                    var wf = await ProjectWorkFolder.ResolveForBeamAsync(this, _jwCanvas?.JwProjectSubData, _jwbeam.Id);
                    if (wf != null)
                    {
                        foldPath = ProjectWorkFolder.BeamDir(wf.Value.Work, wf.Value.Floor);
                        if (!ProjectWorkFolder.ConfirmOverwrite(this, Path.Combine(foldPath, string.Format("{0}.jww", _jwbeam.BeamCode)))) return;
                    }
                    else
                    {
                        FolderBrowserDialog dialog = new FolderBrowserDialog();
                        dialog.Description = "";
                        if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BeamJw) == DialogResult.OK)
                            foldPath = dialog.SelectedPath;
                    }
                    if (foldPath != null)
                    {
                        if (!Directory.Exists(foldPath))
                        {
                            Directory.CreateDirectory(foldPath);
                        }
                        string wjm = string.Format("{0}.jww", _jwbeam.BeamCode);
                        // 2026年12月26日 A3 の外枠・標題欄を付けて出力する（図の中身は従来と同じ DrawToJwwwSingle。BeamFrameDrawing で拡大・配置）
                        try
                        {
                            BeamFrameDrawing.Write(_jwbeam, GetBeamFrameInfo(), Path.Combine(foldPath, wjm));
                        }
                        catch (Exception ex)
                        {
                            JwLogging.AppLog.Error(ex, "梁 JWW の出力に失敗 {Beam}", _jwbeam.BeamCode);
                            UiMsg.ShowError("JWW の出力に失敗しました。\n" + ex.Message);
                            return;
                        }
                        var msgshow = string.Format("{0}は正常に保存されました", _jwbeam.BeamCode) + (wf != null ? "：" + foldPath : "");
                        UiMsg.ShowSuccess(msgshow);
                    }
                }
            }
        }

        /// <summary>
        /// 標題欄の内容。保存済みの梁は DB から（製作数は工事全体の同じ梁符号）、解析直後で未保存の梁は図から分かる項目だけ（ほかは空欄）。
        /// </summary>
        private BeamFrameInfo GetBeamFrameInfo() =>
            (IsNewBeam ? null : _jwProjectMainService.GetBeamFrameInfo(_jwbeam.Id, _jwbeam.BeamCode))
            ?? new BeamFrameInfo
            {
                BeamCode = _jwbeam.BeamCode,
                FloorName = GetFloorName(),
                Module = _jwCanvas != null && (int)_jwCanvas.KPillarType > 0 ? (int)_jwCanvas.KPillarType : null,
            };

        /// <summary>
        /// 确认工区
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void button2_Click(object sender, EventArgs e)
        {
            //var st = select7.SelectedValue;
            if (select7.SelectedValue != null)
            {
                if (IsNewBeam)
                {
                    if (GlobalEvent.GetGlobalEvent().UpdateNewGongQuEvent != null)
                    {
                        var args = new UpdateCodeArgs()
                        {
                            Id = this._jwbeam.Id,
                            NewCode = this.select7.SelectedValue.ToString()
                        };
                        GlobalEvent.GetGlobalEvent().UpdateNewGongQuEvent(this, args);
                        _jwbeam.GongQu = args.NewCode;
                    }
                }
                else
                {
                    if (GlobalEvent.GetGlobalEvent().UpdateCodeEvent != null)
                    {
                        var args = new UpdateCodeArgs()
                        {
                            Id = this._jwbeam.Id,
                            NewCode = this.select7.SelectedValue.ToString()
                        };
                        await GlobalEvent.GetGlobalEvent().UpdateCodeEvent.InvokeAsync(this, args);
                        //GlobalEvent.GetGlobalEvent().UpdateCodeEvent(this, args);
                        _jwbeam.GongQu = args.NewCode;
                    }
                }
                if (GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent != null)
                {
                    GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent(this, EventArgs.Empty);
                }
            }
            else
            {
                this.SuccessModal("1つ選択してください");
            }
        }

        private async void uiSymbolButton2_Click(object sender, EventArgs e)
        {
            if (this._jwbeam != null)
            {
                await ExportCsv(this._jwbeam);
            }
        }

        /// <summary>
        /// 階名：JwCanvas.ToProcessCsv と同じ JwProjectSubData.FloorName を優先、無ければ canvas / 梁データの階
        /// </summary>
        private string GetFloorName()
        {
            var name = _jwCanvas?.JwProjectSubData?.FloorName;
            if (string.IsNullOrEmpty(name)) name = _jwCanvas?.FloorName;
            if (string.IsNullOrEmpty(name)) name = beamData?.FloorName;
            return name ?? "";
        }

        private async Task ExportCsv(JwBeam data)
        {

            // 2026年12月2日 楼层加工 CSV（JwCanvas.ToProcessCsv）と同じく階を渡す。符号は不要、連番は 1
            var csvstr = data.ToProcessCsv(GetFloorName(), "", 1);
            if (!string.IsNullOrEmpty(csvstr))
            {
                // 2026年12月5日 作業フォルダがあれば「作業フォルダ\階\csv」へ（同名は上書き確認）
                var wf = await ProjectWorkFolder.ResolveForBeamAsync(this, _jwCanvas?.JwProjectSubData, data.Id);
                if (wf != null)
                {
                    var dir = ProjectWorkFolder.FloorDir(wf.Value.Work, wf.Value.Floor, ProjectWorkFolder.Kind.Csv);
                    var file = Path.Combine(dir, string.Format("{0}-3015-2.csv", data.BeamCode));
                    if (!ProjectWorkFolder.ConfirmOverwrite(this, file)) return;
                    Directory.CreateDirectory(dir);
                    System.IO.File.WriteAllText(file, csvstr, Encoding.GetEncoding("Shift-JIS"));
                    this.SuccessModal("CSVへのエクスポートが完了しました：" + file);
                    return;
                }
                SaveFileDialog saveDataSend = new SaveFileDialog();
                // Environment.SpecialFolder.MyDocuments 表示在我的文档中
                saveDataSend.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);   // 获取文件路径
                saveDataSend.Filter = "*.csv|csv file";   // 设置文件类型为文本文件
                saveDataSend.DefaultExt = ".csv";   // 默认文件的拓展名
                saveDataSend.FileName = string.Format("{0}-3015-2.csv", data.BeamCode);   // 文件默认名
                if (RGBControls.Classes.ExportFolders.Show(saveDataSend, RGBControls.Classes.ExportFolders.Csv) == DialogResult.OK)   // 显示文件框，并且选择文件
                {
                    string fName = saveDataSend.FileName;   // 获取文件名
                                                            // 参数1：写入文件的文件名；参数2：写入文件的内容
                    byte[] bs = Encoding.GetEncoding("UTF-8").GetBytes(csvstr);
                    bs = Encoding.Convert(Encoding.GetEncoding("UTF-8"), Encoding.Default, bs);
                    string q = Encoding.Default.GetString(bs);
                    System.IO.File.WriteAllText(fName, q, Encoding.GetEncoding("Shift-JIS"));   // 向文件中写入内容
                    AntdUI.Modal.open(new AntdUI.Modal.Config(this.ParentForm, "完了", "CSVへのエクスポートが完了しました。", AntdUI.TType.Success)
                    {
                        OnButtonStyle = (id, btn) =>
                        {
                            btn.BackExtend = "135, #6253E1, #04BEFE";
                        },
                        CancelText = null,
                        OkText = "YES"
                    });
                }
            }

        }

        private async void button1_Click(object sender, EventArgs e)
        {
            if (IsNewBeam)
            {

            }
            else
            {
                this._jwbeam.BaiFangGTBDistance = (BaiFangGTBDistanceType)this.uiComboBox1.SelectedItem;
                this._jwbeam.holeorder();
                beamShow();
                var csvshow = this._jwbeam.ToProcessCsv();
                this.uiTextBox1.Text = csvshow;
                //更新数据库
                await _jwProjectMainService.UpdateBeamBFDistance(this._jwbeam.Id, (BaiFangGTBDistanceType)this.uiComboBox1.SelectedItem);
            }
        }

        /// <summary>工区の候補（A〜Z）を入れる。Designer の Items は使わず、DataSource で入れて SelectedValue で扱えるようにする。</summary>
        private void InitGongQuOptions()
        {
            select7.DataSource = Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).ToList();
            select7.SelectedIndex = -1; // 初期は未選択（DataSource を入れると先頭が選ばれるため戻す）
        }

        private void NewJwBeamForm_Load(object sender, EventArgs e)
        {
            InitGongQuOptions();
            if (this._jwbeam != null)
            {
                if (this._jwbeam.HasBFG)
                {
                    //this.select1.Visible= true;
                    this.uiComboBox1.Visible = true;
                    this.button1.Visible = true;
                    var lst = Enum.GetValues(typeof(BaiFangGTBDistanceType));
                    //lst.Select(new SelectItem()
                    this.uiComboBox1.DataSource = lst;
                    this.uiComboBox1.SelectedItem = this._jwbeam.BaiFangGTBDistance;
                    //this.select1.Items = new BaseCollection(lst);
                }
                if (string.IsNullOrEmpty(this._jwbeam.GongQu))
                {
                    this.select7.SelectedValue = null;
                }
                else
                {
                    this.select7.SelectedValue = this._jwbeam.GongQu;
                }
                //if (this._jwbeam.HasCsv)
                //{

                //}
                this.switch1.Checked = this._jwbeam.HasCsv;
                switch1.CheckedChanged += switch1_CheckedChanged;
                InitGDistanceSwitch(); // 2026年11月23日 29/35 を選んだ時点で反映（NewJwBeamForm.GDistance.cs）
            }
        }

        private async void switch1_CheckedChanged(object sender, AntdUI.BoolEventArgs e)
        {
            this._jwbeam.HasCsv = e.Value;
            await _jwProjectMainService.ChangeBeamHasCsv(this._jwbeam.Id, e.Value);
            // 2026年11月23日 CSV 出力なしの梁は図で灰色になるので、上の画面の図・梁一覧を描き直す
            GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// xiugailiangfuhao
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void button3_Click(object sender, EventArgs e)
        {
            // 2026年12月10日 土台梁符号と同じ符号（同じ基準で土台の最大以下の尾字母）なら確認する
            if (_jwCanvas?.JwProjectSubData is { } sub && sub.JwProjectMainDataId > 0)
            {
                var dodai = await _jwProjectMainService.GetDodaiBeamCodesAsync(sub.JwProjectMainDataId);
                var reserved = BeamCodeRules.BuildReserved(dodai);
                if (BeamCodeRules.TrySplit(this.input19.Text, out var b, out var l)
                    && reserved.TryGetValue(b, out var max) && BeamCodeRules.LetterRank(l) <= max
                    && !RGBControls.Classes.UiMsg.ShowAsk($"「{BeamCodeRules.Normalize(this.input19.Text)}」は土台梁符号（{b}{BeamCodeRules.LettersOf(max)} まで）と重なります。このまま変更しますか？"))
                    return;
            }
            if (IsNewBeam)
            {
                this._jwbeam.BeamCode = this.input19.Text;
            }
            else
            {
                this._jwbeam.BeamCode = this.input19.Text;
                await _jwProjectMainService.ChangeBeamCode(this._jwbeam.Id, this.input19.Text);
            }
            this.pageHeader1.Text = string.Format("梁閲覧-{0}", this._jwbeam.BeamCode);
            this.SuccessModal("操作が成功しました。");
        }
    }
}
