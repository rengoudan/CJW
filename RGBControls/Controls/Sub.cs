using JwCore;
using JwServices;
using JwShapeCommon;
using NPOI.HPSF;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using RGBControls.Classes;
using RGBControls.Forms;
using System.Text;

namespace RGBControls.Controls
{
    public partial class Sub : UserControl
    {

        private JwProjectSubData _subdata;

        public JwProjectSubData SubData
        {
            get { return _subdata; }
            set
            {
                _subdata = value;
                if (_subdata != null)
                {
                    this.pageHeader1.Text = _subdata.FloorName;
                    //this.pageHeader1.Description = "解析されたデータからさまざまな処理図または関連する CSV ファイルをエクスポートします。";
                    //this.pageHeader1.Refresh();
                }
            }
        }

        public Sub()
        {
            InitializeComponent();
        }

        public Sub(JwProjectSubData subdata)
        {
            InitializeComponent();
            SubData = subdata;
            inittable();
            SetupNeedCheckUi(); // 2026年11月22日 Sub.NeedCheck.cs
            SetupGongquBatch(); // 2026年12月2日 範囲選択で工区を一括設定（Sub.GongquBatch.cs）
            SetupLayout(); // 2026年12月15日 一覧の高さ配分・ボタン・CSV 欄（Sub.Layout.cs）
            //this.Resize += Sub_Resize;
            GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent += GlobalEvent_RefreshShowBeamsEvent;

        }

        private void GlobalEvent_RefreshShowBeamsEvent(object? sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return; // 閉じた後に届いた通知は無視（Sub.Refresh.cs で購読も解除）
            // 2026年12月15日 連続した通知（穴の追加・工区の一括設定など）を 1 回の更新にまとめる。
            // 原来每次通知都同步 Refresh 整个图并重建梁一览，打开多个楼层时会明显卡顿。
            if (_refreshPending) return;
            _refreshPending = true;
            BeginInvoke(new Action(() =>
            {
                _refreshPending = false;
                if (IsDisposed) return;
                this.jwCanvasControl1.Invalidate(true);
                RefreshBeamList(); // 2026年11月23日 梁一覧の工区なども更新（Sub.Refresh.cs）
            }));
        }

        private bool _refreshPending;

        private void inittable()
        {
            this.liangtable.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("BeamCode", "梁番号"),
                                new AntdUI.Column("FloorName", "階"),
                                new AntdUI.Column("GongQu", "工区"),
                                new AntdUI.Column("Length", "長さ"),
                                new AntdUI.Column("XXLength", "コア長"),
                                new AntdUI.Column("StartTelosType", "終了タイプ"),
                                new AntdUI.Column("EndTelosType", "終了タイプ"),
                                new AntdUI.Column("IsQiegeBeam", "分割"),
                                new AntdUI.Column("SectionWidth", "梁の幅"),
                                new AntdUI.Column("BeamXHName", "梁のモデル"),
                                new AntdUI.Column("Id", "ID"),
                                //new AntdUI.Column("ParsedQuantity", "解析数")

            };

            this.zhutable.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("PillarCode", "番号"),
                                new AntdUI.Column("TaggTitle", "TaggTitle"), // 2026年12月1日 2 列目へ移動
                                new AntdUI.Column("BaseType", "タイプ"),
                                new AntdUI.Column("CenterLocation", "中心点"),
                                new AntdUI.Column("Length", "長さ"),
                                new AntdUI.Column("DirectionType", "方向"),
                                //new AntdUI.Column("ParsedQuantity", "解析数")

            };
            this.lianjietable.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("Length","長さ(mm)"),
                new AntdUI.Column("Start","開始座標点"),
                new AntdUI.Column("End","終了座標点"),
                new AntdUI.Column("CreateFrom","から"),
                new AntdUI.Column("Id","Id"),
            };
            this.bbgtable.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("BujianName","金物"),
                new AntdUI.Column("GouJianType","タイプ"),
                new AntdUI.Column("Directed","方向"),
                new AntdUI.Column("BeamId","梁ID"),
                new AntdUI.Column("CreateFrom","起源"),
            };
            var alllength = _subdata.JwLianjieDatas.Sum(t => t.Length);
            var headertitle = string.Format("{0}設計図分析完了。梁{1}。単柱{2}-K柱{3}。B金物{4},BG金物{5}。接続部品数量{6},接続部品長さ{7}。"
                , _subdata.FloorName, _subdata.BeamCount, _subdata.SinglePillarCount, _subdata.KPillarCount
                , _subdata.BCount, _subdata.BGCount, _subdata.JwLianjieDatas.Count, alllength);
            this.pageHeader1.Description = headertitle;
        }


        private void Sub_Resize(object? sender, EventArgs e)
        {
            this.Invalidate();
            this.jwCanvasControl1.Invalidate();
        }

        JwCanvas _thisCanvas;

        private void Sub_Load(object sender, EventArgs e)
        {
            try
            {
                if (_subdata != null)
                {
                    _thisCanvas = _subdata.DataToCanvas();
                    JwFileConsts.JwScale = _subdata.Scale;
                    JwCanvasDraw canvasDraw = new JwCanvasDraw(_thisCanvas);
                    this.jwCanvasControl1.ViewKey = "floor"; // 2026年11月23日 階画面の表示モードを記憶
                    this.jwCanvasControl1.CanvasDraw = canvasDraw;
                    //this.jwShowBeams1.ShowBeams = true;
                    //this.jwShowBeams1.ShowDownB = true;
                    //this.jwShowBeams1.ShowFuzhu = true;
                    //this.jwShowBeams1.ShowGoujian = true;
                    //this.jwShowBeams1.ShowGoujiantext = false;
                    //this.jwShowBeams1.ShowPillar = true;

                    ApplyBeamFilter(); // 2026年11月22日 梁番号順（「要確認のみ」なら絞り込み）
                    if (StartWithNeedCheck) BeginInvoke(new Action(FocusFirstNeedCheck));

                    this.zhutable.DataSource = _subdata.JwPillarDatas;

                    this.lianjietable.DataSource = _subdata.JwLianjieDatas;

                    this.bbgtable.DataSource = _subdata.JwLinkPartDatas;
                    // 2026年12月15日 CSV の表示は画面が出てから作る（内容は同じ。先に図と一覧を表示する）
                    var scale = _subdata.Scale;
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed) return;
                        JwFileConsts.JwScale = scale; // 間に別の階を開いても、この階の縮尺で作る（従来と同じ）
                        ShowProcessCsv();
                    }));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("階データの表示に失敗しました: " + ex.Message);
            }

        }

        /// <summary>2026年12月15日 梁製造CSV の表示（内容は ToProcessCsv のまま）。</summary>
        private void ShowProcessCsv()
        {
            try
            {
                if (_thisCanvas == null) return;
                textBox1.Text = _thisCanvas.ToProcessCsv();
            }
            catch (Exception ex)
            {
                textBox1.Text = "";
                JwLogging.AppLog.Warn(ex, "梁製造CSV の表示に失敗しました");
            }
        }

        /// <summary>
        /// 梁クリック：2026年12月1日 原来的双击（全局事件高亮）改为单击，使用预览图的强调（移動・拡大して点滅）
        /// </summary>
        private void liangtable_CellClick(object sender, AntdUI.TableClickEventArgs e)
        {
            if (e.RowIndex <= 0) return; // 0 は見出し
            if (liangtable[e.RowIndex - 1].record is not JwBeamData beam) return;
            jwCanvasControl1.FocusBeamById(beam.Id);
        }

        /// <summary>2026年12月1日 柱をクリックしたら、この画面の図で柱を強調し TaggTitle を表示する。</summary>
        private void zhutable_CellClick(object sender, AntdUI.TableClickEventArgs e)
        {
            if (e.RowIndex <= 0) return; // 0 は見出し
            if (zhutable[e.RowIndex - 1].record is not JwPillarData pillar) return;
            var tagg = string.IsNullOrEmpty(pillar.TaggTitle) ? "(Tagg なし)" : pillar.TaggTitle;
            jwCanvasControl1.FocusPillar(pillar.Id, $"{pillar.PillarCode}  Tagg: {tagg}");
        }

        private void zhutable_CellDoubleClick(object sender, AntdUI.TableClickEventArgs e)
        {
            if (e.RowIndex > 0)
            {
                var pillar = zhutable[e.RowIndex - 1].record as JwPillarData;
                if (pillar != null)
                {
                    if (GlobalEvent.GetGlobalEvent().ControlSelectedSquareEvent != null)
                    {
                        GlobalEvent.GetGlobalEvent().ControlSelectedSquareEvent(this, new ControlSelectedSquareArgs
                        {
                            Id = pillar.Id,
                            DrawShapeType = JwCore.DrawShapeType.Pillar
                        });
                    }
                }
            }
        }

        /// <summary>
        /// 接続線クリック：2026年12月1日 原来的双击（全局事件高亮）改为单击，与梁相同的预览强调（移動・拡大して点滅）
        /// </summary>
        private void lianjietable_CellClick(object sender, AntdUI.TableClickEventArgs e)
        {
            if (e.RowIndex <= 0) return; // 0 は見出し
            if (lianjietable[e.RowIndex - 1].record is not JwLianjieData lj) return;
            jwCanvasControl1.FocusLianjieById(lj.Id);
        }

        private void bbgtable_CellDoubleClick(object sender, AntdUI.TableClickEventArgs e)
        {
            if (e.RowIndex > 0)
            {
                var beam = bbgtable[e.RowIndex - 1].record as JwLinkPartData;
                if (beam != null)
                {
                    if (GlobalEvent.GetGlobalEvent().ControlSelectedSquareEvent != null)
                    {
                        GlobalEvent.GetGlobalEvent().ControlSelectedSquareEvent(this, new ControlSelectedSquareArgs
                        {
                            Id = beam.Id,
                            DrawShapeType = JwCore.DrawShapeType.LinkPart
                        });
                    }
                }

            }
        }

        private async void button1_Click(object sender, EventArgs e)
        {
            if (AntdUI.Modal.open(this.ParentForm, "確認", "この階のすべての梁図をJWで出力しますか？") == DialogResult.OK)
            {
                await Progress(async () => { await SaveSubBeams(_subdata); });
                if (!string.IsNullOrEmpty(_nowsavefold))
                {
                    this.ParentForm.SuccessModal("梁図を出力しました：" + _nowsavefold);
                    //UiMsg.ShowSuccess("梁図を出力しました：" + _nowsavefold);
                    GlobalEvent.GetGlobalEvent().RefreshDataEvent?.Invoke(this, EventArgs.Empty); // 2026年12月5日 階の「出力先」リンク
                }
            }
        }

        private async void button2_Click(object sender, EventArgs e)
        {
            if (_subdata != null)
            {
                await Progress(async () => { await SaveSubTopCanvas(_subdata); });
            }
        }

        private async void button3_Click(object sender, EventArgs e)
        {
            if (_subdata != null)
            {
                await Progress(async () => { await SaveSubBottomCanvas(_subdata); });
                //SaveSubBottomCanvas(selectedsubData);
            }
        }

        private async void button4_Click(object sender, EventArgs e)
        {
            if (_subdata != null)
            {
                if(_subdata.JwLianjieDatas.Count==0)
                {
                    UiMsg.ShowWarning("接続部品データがありません。");
                    return;
                }
                await Progress(async () => { await SaveSubCanvasLines(_subdata); });
                //SaveSubCanvasLines(selectedsubData);
            }
        }

        // 2026年11月21日 改为真正等待任务完成（见 SpinRunner）。async lambda 会优先匹配 Func<Task> 重载。
        private Task Progress(Func<Task> work) => SpinRunner.RunAsync(this.ParentForm, work);

        #region 各类jww及施工图导出

        private string _nowsavefold = "";

        /// <summary>
        /// 2026年12月5日 工事の作業フォルダ「作業フォルダ\階\種類」（作成済み）。
        /// null：作業フォルダなし（従来どおり選ぶ）、""：同名ファイルの上書きを断った。
        /// </summary>
        private string? ResolveFloorDir(ProjectWorkFolder.Kind kind, string fileName)
        {
            var work = ProjectWorkFolder.Resolve(this.ParentForm, _subdata?.JwProjectMainData);
            if (work == null) return null;
            var dir = ProjectWorkFolder.FloorDir(work, _subdata!.FloorName, kind);
            if (!ProjectWorkFolder.ConfirmOverwrite(this.ParentForm, Path.Combine(dir, fileName))) return "";
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>2026年12月5日 作業フォルダへ出力した後：完了表示と、工事一覧（階の「出力先」リンク）の更新。</summary>
        private void AfterWorkFolderExport(string path)
        {
            this.ParentForm.SuccessModal("出力しました：" + path);
            GlobalEvent.GetGlobalEvent().RefreshDataEvent?.Invoke(this, EventArgs.Empty);
        }

        private async Task SaveSubBeams(JwProjectSubData data)
        {
            _nowsavefold = "";
            var maindata = _subdata.JwProjectMainData;
            string subpath;
            // 2026年12月5日 作業フォルダがあれば「作業フォルダ\階\jww\梁図」へ（既存なら上書き確認）。無ければ従来どおり選ぶ
            var work = ProjectWorkFolder.Resolve(this.ParentForm, maindata);
            if (work != null)
            {
                subpath = ProjectWorkFolder.BeamDir(work, data.FloorName);
                if (!ProjectWorkFolder.PrepareBeamDir(this.ParentForm, subpath)) return;
                _nowsavefold = subpath;
            }
            else
            {
                System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = "";
                if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BeamJw) != DialogResult.OK) return;
                //this.ShowProcessForm(200);
                string foldPath = dialog.SelectedPath + "\\" + maindata.ProjectName;
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }
                else
                {
                    Directory.Delete(foldPath, true);
                    Directory.CreateDirectory(foldPath);
                }
                _nowsavefold = foldPath;

                subpath = foldPath + "\\" + data.FloorName;
                if (!Directory.Exists(subpath))
                {
                    Directory.CreateDirectory(subpath);
                }
            }
            {
                //this.dbContext.Entry(sub).Collection(e => e.jwho).Load();
                JwCanvas jwCanvas = data.DataToCanvas();
                if (jwCanvas.Beams.Count > 0)
                {
                    var gbeams = jwCanvas.Beams.GroupBy(t => t.BeamCode).ToList();
                    foreach (var b in gbeams)
                    {
                        var bm = b.First();
                        string sl = "";
                        if (b.ToList().Count > 1)
                        {
                            sl = "(" + b.ToList().Count.ToString() + ")";
                        }
                        string wjm = string.Format("{0}{1}.jww", b.Key, sl);
                        NewJwBeamJwDraw jwDraw = new NewJwBeamJwDraw(bm);
                        jwDraw.CreateBeam();
                        if (jwDraw.Sens.Count > 0)
                        {
                            using var a = new JwwHelper.JwwWriter();

                            //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                            //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                            //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                            var headerpath = string.Format("template{0}.jww", data.Biaochi);
                            a.InitHeader(headerpath);
                            //a.InitHeader("template.jww");
                            foreach (var s in jwDraw.Datas)
                            {
                                a.AddData(s);
                            }

                            //foreach(var b in jwDraw.Biaozhu)
                            //{
                            //    a.AddData(b);
                            //}
                            a.Write(subpath + "\\" + wjm);
                        }
                    }
                }
            }
        }

        private async Task SaveSubTopCanvas(JwProjectSubData data)
        {
            var dir = ResolveFloorDir(ProjectWorkFolder.Kind.Jww, ProjectWorkFolder.TopFileName(data)); // 2026年12月5日
            if (dir == "") return;
            string foldPath;
            if (dir != null) foldPath = dir;
            else
            {
                System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = "";
                if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BanzukeTop) != DialogResult.OK) return;
                foldPath = dialog.SelectedPath;// + "\\" + data.FloorName;
            }
            {
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }

                //await JwProjectMainService.LoadSubCollectionAsync(data);
                //if (data.JwBeamDatas.Count > 0)
                //{
                //    foreach (var bd in data.JwBeamDatas)
                //    {
                //        await JwProjectMainService.LoadBeamCollectionAsync(bd);
                //    }
                //}
                JwCanvas jwCanvas = data.DataToCanvas();
                jwCanvas.BindDrawOtherEvent();
                var lst = jwCanvas.DrawShigong(true);
                using var a = new JwwHelper.JwwWriter();
                //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                var headerpath = string.Format("template{0}.jww", data.Biaochi);
                a.InitHeader(headerpath);
                //a.InitHeader("template150.jww");
                //a.Header.m_adScale = 160;
                foreach (var s in lst)
                {
                    a.AddData(s);
                }
                //foreach(var b in jwDraw.Biaozhu+
                //)
                //{
                //    a.AddData(b);
                //}
                var filename= string.Format("{0} 上F孔伏図", data.FloorName);
                a.Write(foldPath + "\\" + filename + ".jww");
                if (dir != null) AfterWorkFolderExport(foldPath + "\\" + filename + ".jww");
            }
        }

        private async Task SaveSubBottomCanvas(JwProjectSubData data)
        {
            var dir = ResolveFloorDir(ProjectWorkFolder.Kind.Jww, ProjectWorkFolder.BottomFileName(data)); // 2026年12月5日
            if (dir == "") return;
            string foldPath;
            if (dir != null) foldPath = dir;
            else
            {
                System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = "";
                if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BanzukeBottom) != DialogResult.OK) return;
                foldPath = dialog.SelectedPath;// + "\\" + data.FloorName;
            }
            {
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }

                //await JwProjectMainService.LoadSubCollectionAsync(data);
                //if (data.JwBeamDatas.Count > 0)
                //{
                //    foreach (var bd in data.JwBeamDatas)
                //    {
                //        await JwProjectMainService.LoadBeamCollectionAsync(bd);
                //    }
                //}
                JwCanvas jwCanvas = data.DataToCanvas();
                jwCanvas.BindDrawOtherEvent();
                var lst = jwCanvas.DrawShigong(false);
                using var a = new JwwHelper.JwwWriter();
                //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                var headerpath = string.Format("template{0}.jww", data.Biaochi);
                a.InitHeader(headerpath);
                //a.InitHeader("template.jww");
                foreach (var s in lst)
                {
                    a.AddData(s);
                }
                //foreach(var b in jwDraw.Biaozhu+
                //)
                //{
                //    a.AddData(b);
                //}
                var filename = string.Format("{0} 下F孔伏図", data.FloorName);
                a.Write(foldPath + "\\" + filename + ".jww");
                if (dir != null) AfterWorkFolderExport(foldPath + "\\" + filename + ".jww");
            }
        }
        private async Task SaveSubCanvasLines(JwProjectSubData data)
        {
            string flname = ProjectWorkFolder.BraceFileName(data);
            var dir = ResolveFloorDir(ProjectWorkFolder.Kind.Jww, flname); // 2026年12月5日
            if (dir == "") return;
            string foldPath;
            if (dir != null) foldPath = dir;
            else
            {
                System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = "";
                if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.Brace) != DialogResult.OK) return;
                foldPath = dialog.SelectedPath + "\\" + data.FloorName;
            }
            {
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }
                //await JwProjectMainService.LoadSubCollectionAsync(data);
                //if (data.JwBeamDatas.Count > 0)
                //{
                //    foreach (var bd in data.JwBeamDatas)
                //    {
                //        await JwProjectMainService.LoadBeamCollectionAsync(bd);
                //    }
                //}
                JwCanvas jwCanvas = data.DataToCanvas();
                jwCanvas.BindDrawOtherEvent();
                var lst = jwCanvas.DrawLinesToJww();
                using var a = new JwwHelper.JwwWriter();
                //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                var headerpath = string.Format("template{0}.jww", data.Biaochi);
                a.InitHeader(headerpath);
                //a.InitHeader("template.jww");
                foreach (var s in lst)
                {
                    a.AddData(s);
                }
                //foreach(var b in jwDraw.Biaozhu)
                //{
                //    a.AddData(b);
                //}
                a.Write(foldPath + "\\" + flname);
                if (dir != null) AfterWorkFolderExport(foldPath + "\\" + flname);
            }
        }



        #endregion

        public JwqitaService jwqitaService => ServiceFactory.GetInstance().CreateJwqitaService();

        public JwProjectMainService jwProjectMainService => ServiceFactory.GetInstance().CreateJwProjectMainService();

        private async void button5_Click(object sender, EventArgs e)
        {
            AntdEditOption option = new AntdEditOption();
            option.AutoLabelWidth = true;
            option.Text = "認識されません。手動で追加してください";
            option.AddDouble("Length", "長さ", 0, true);

            AntdEditForm frm = new AntdEditForm(option);
            frm.Render();
            frm.CheckedData += Frm_CheckedData;//校验
            frm.ShowDialog();
            if (frm.IsOK)
            {
                JwLianjieData lianjieData = new JwLianjieData(true);
                lianjieData.Length = Convert.ToDouble(frm["Length"].ToString());
                lianjieData.JwProjectSubDataId = _subdata.Id;
                lianjieData.ProjectSubName = _subdata.FloorName;
                lianjieData.CreateFrom = CreateFromType.ManuallyAdd;
                //lianjieData.Id = Guid.NewGuid().ToString();

                await jwProjectMainService.AddLianjie(lianjieData);
            }
        }

        private bool Frm_CheckedData(object sender, AntdEditForm.EditFormEventArgs e)
        {
            var dl = Convert.ToDouble(e.Form["Length"]);
            if (dl <= 0)
            {
                e.Form.SetEditorFocus("Length");
                //ShowWarningTip("長さはゼロ以下にすることはできません");
                return false;
            }
            //if (string.IsNullOrEmpty(e.Form["Length"].ToString()))
            //{
            //    e.Form.SetEditorFocus("ProjectName");
            //    ShowWarningTip("プロジェクトを空にすることはできません");
            //    return false;
            //}
            //if (Convert.ToDouble(e.Form["UnitPrice"]) == 0)
            //{
            //    e.Form.SetEditorFocus("単価");
            //    ShowWarningTip("単価をゼロにすることはできません");
            //    return false;
            //}

            return true;
        }

        private async Task ExcelExporter()
        {
            if (_subdata != null)
            {
                if (_subdata.JwLianjieDatas.Count > 0)
                {
                    var materdatas = await jwqitaService.GetMaterialDataAsync();
                    FileStream file = new FileStream(@"lianjietemplate.xlsx", FileMode.Open, FileAccess.Read);
                    XSSFWorkbook hssfworkbook = new XSSFWorkbook(file);
                    ISheet XSSFSheet = hssfworkbook.GetSheetAt(0);
                    DocumentSummaryInformation dsi = PropertySetFactory.CreateDocumentSummaryInformation();
                    dsi.Company = "RGB COMPANY";
                    //hssfworkbook.se.DocumentSummaryInformation = dsi;

                    //create a entry of SummaryInformation
                    SummaryInformation si = PropertySetFactory.CreateSummaryInformation();
                    si.Subject = "Quotation";
                    string filename = string.Format("{0}.xlsx", _subdata.FloorName);
                    //FileDto files = new FileDto(filename, MimeTypeNames.ApplicationVndOpenxmlformatsOfficedocumentSpreadsheetmlSheet);
                    //var workbook = new XSSFWorkbook();
                    int i = 1;
                    //var subss = mainData.JwBudgetSubDatas.OrderBy(t => t.MaterialType).ToList();

                    var ljs = _subdata.JwLianjieDatas;

                    var ljgs = ljs.GroupBy(t => t.Length).ToList();
                    double alllength = 0;
                    int allnum = 0;
                    foreach (var lj in ljgs)
                    {
                        IRow c = XSSFSheet.CopyRow(8, 8 + i);

                        c.GetCell(3).SetCellValue(lj.Key.ToString());
                        var sl = lj.Count();
                        c.GetCell(5).SetCellValue(sl.ToString());
                        c.GetCell(6).SetCellValue(sl.ToString());
                        double alslc = lj.Key * sl;
                        c.GetCell(9).SetCellValue(alslc.ToString());
                        alllength = alllength + alslc;
                        allnum += sl;
                        i++;
                    }

                    IRow onerow = XSSFSheet.GetRow(8);
                    onerow.GetCell(11).SetCellValue(allnum);
                    onerow.GetCell(12).SetCellValue(alllength.ToString());
                    XSSFSheet.GetRow(9).GetCell(0).SetCellValue(_subdata.FloorName);
                    var zl = Math.Round(alllength / 1000 * 1.15, 0);
                    IRow c1 = XSSFSheet.GetRow(8 + i + 1);
                    string zls = string.Format("{0}KG", zl);
                    c1.GetCell(12).SetCellValue(zls);
                    IRow c2 = XSSFSheet.GetRow(8 + i + 1);
                    c2.GetCell(5).SetCellValue(allnum);
                    c2.GetCell(6).SetCellValue(allnum);
                    c2.GetCell(12).SetCellValue(zls);
                    IRow c3 = XSSFSheet.GetRow(8 + i + 2);
                    c3.GetCell(4).SetCellValue(alllength);



                    string compname = _subdata.JwProjectMainData.JwCustomerData?.CompanyName;
                    IRow c0 = XSSFSheet.GetRow(0);
                    c0.GetCell(0).SetCellValue(compname);
                    c0.GetCell(5).SetCellValue(DateTime.Now.ToShortDateString());
                    string siteadr = _subdata.JwProjectMainData.SiteAddress;
                    if (!string.IsNullOrEmpty(siteadr))
                    {
                        XSSFSheet.GetRow(4).GetCell(0).SetCellValue(siteadr);
                    }

                    XSSFSheet.AddMergedRegion(new NPOI.SS.Util.CellRangeAddress(9, 8 + i - 1, 0, 0));


                    var excelName = string.Format("ブレース寸法{0}-{1}.xlsx", _subdata.JwProjectMainData.ProjectName, _subdata.FloorName);
                    // 2026年12月5日 作業フォルダがあれば「作業フォルダ\階\excel」へ（同名は上書き確認）
                    var excelDir = ResolveFloorDir(ProjectWorkFolder.Kind.Excel, excelName);
                    if (excelDir == "") return;
                    if (excelDir != null)
                    {
                        var excelPath = Path.Combine(excelDir, excelName);
                        using (var stream = new FileStream(excelPath, FileMode.Create))
                        {
                            hssfworkbook.Write(stream);
                        }
                        AfterWorkFolderExport(excelPath);
                        return;
                    }
                    SaveFileDialog saveFileDialog = new SaveFileDialog();
                    saveFileDialog.Filter = "Excel ファイル(*.xls)|*.xls|Excel ファイル(*.xlsx)|*.xlsx";
                    saveFileDialog.FileName = excelName;
                    if (RGBControls.Classes.ExportFolders.Show(saveFileDialog, RGBControls.Classes.ExportFolders.BraceExcel) == DialogResult.OK)
                    {
                        using (var stream = new FileStream(saveFileDialog.FileName, FileMode.Create))
                        {
                            hssfworkbook.Write(stream);
                            //_tempFileCacheManager.SetFile(files.FileToken, stream.ToArray());
                        }
                        UiMsg.ShowSuccess("ブレース寸法を出力しました"); // 2026年12月5日 キャンセル時は出さない
                    }
                }
                else
                {
                    UiMsg.ShowWarning("エクスポートする接続部品データがありません");
                }
            }
        
        }

        private async void button6_Click(object sender, EventArgs e)
        {
            await ExcelExporter();
        }

        private async void button7_Click(object sender, EventArgs e)
        {
            await ExcelExporter();
        }

        /// <summary>
        /// 配置梁csv 设置项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void button8_Click(object sender, EventArgs e)
        {
            var settingsForm = new CsvSettings(this.ParentForm);
            if (AntdUI.Modal.open(this.ParentForm, AntdUI.Localization.Get("Setting", "設定"), settingsForm) == DialogResult.OK)
            {
                JwFileConsts.CsvHxJianju = settingsForm.Hxjianju;
                JwFileConsts.CsvHxNum = settingsForm.Hxnum;
                JwFileConsts.CsvZxJianju = settingsForm.Zxjianju;
                JwFileConsts.CsvZxNum = settingsForm.Zxnum;
                JwFileConsts.CsvYTiaozheng = settingsForm.Ytiaozheng;
                JwFileConsts.CsvAllowDecimal = settingsForm.AllowDecimal; // 2026年12月1日
                ShowProcessCsv();
            }
        }

        private async void button9_Click(object sender, EventArgs e)
        {
            if (_subdata != null)
            {
                if (ExportCsv(_subdata))
                    await RGBControls.Classes.CsvExportRecorder.RecordAsync(_subdata); // 2026年11月22日 状態列「CSV出力済」用
            }
        }

        /// <returns>ファイルを書き出したら true（キャンセル・データなしは false）</returns>
        private bool ExportCsv(JwProjectSubData data)
        {
            bool written = false;
            var canvas = data.DataToCanvas();
            if (canvas != null && canvas.Beams.Count != 0)
            {
                var csvstr = canvas.ToProcessCsv();
                if (!string.IsNullOrEmpty(csvstr))
                {
                    // 2026年11月22日 出力前に内容を確認（CSV の内容は変えない）
                    if (!RGBControls.Forms.CsvExportConfirmForm.Confirm(this.FindForm(), data, csvstr)) return false;
                    // 2026年12月5日 作業フォルダがあれば「作業フォルダ\階\csv」へ（同名は上書き確認）
                    var csvDir = ResolveFloorDir(ProjectWorkFolder.Kind.Csv, ProjectWorkFolder.CsvFileName(data));
                    if (csvDir == "") return false;
                    if (csvDir != null)
                    {
                        var csvPath = Path.Combine(csvDir, ProjectWorkFolder.CsvFileName(data));
                        System.IO.File.WriteAllText(csvPath, csvstr, Encoding.GetEncoding(932));
                        this.ParentForm.SuccessModal("CSVへのエクスポートが完了しました：" + csvPath);
                        return true; // 一覧の更新は CsvExportRecorder が行う
                    }
                    SaveFileDialog saveDataSend = new SaveFileDialog();
                    // Environment.SpecialFolder.MyDocuments 表示在我的文档中
                    saveDataSend.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);   // 获取文件路径
                    saveDataSend.Filter = "*.csv|csv file";   // 设置文件类型为文本文件
                    saveDataSend.DefaultExt = ".csv";   // 默认文件的拓展名
                    saveDataSend.FileName = string.Format("{0}-3015-2.csv", data.FloorName);   // 文件默认名
                    if (RGBControls.Classes.ExportFolders.Show(saveDataSend, RGBControls.Classes.ExportFolders.Csv) == DialogResult.OK)   // 显示文件框，并且选择文件
                    {
                        string fName = saveDataSend.FileName;   // 获取文件名
                                                                // 参数1：写入文件的文件名；参数2：写入文件的内容
                        //byte[] bs = Encoding.GetEncoding("UTF-8").GetBytes(csvstr);
                        //bs = Encoding.Convert(Encoding.GetEncoding("UTF-8"), Encoding.Default, bs);
                        //string q = Encoding.Default.GetString(bs);
                        System.IO.File.WriteAllText(fName, csvstr, Encoding.GetEncoding(932));   // 向文件中写入内容
                        written = true;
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
            return written;
        }

    }
}
