using AntdUI;
using JwCore;
using JwServices;
using JwShapeCommon;
using RGBControls.Classes;
using RGBControls.Forms;
using RGBJWMain.Pages;
using System.Text;

namespace RGBControls.Pages
{
    public partial class NewProjectMainPage : BasePage
    {
        public NewProjectMainPage()
        {
            InitializeComponent();
            Initform();
        }

        Form _parentForm;
        public NewProjectMainPage(Form form)
        {
            InitializeComponent();
            Initform();
            _parentForm = form;
        }

        private JwProjectMainService JwProjectMainService => ServiceFactory.GetInstance().CreateJwProjectMainService();

        AntdUI.IContextMenuStripItem[] menulist = { };


        IContextMenuStripItem[] mainmenulist = { };

        JwProjectSubData selectedsubData;

        JwProjectMainData _selectedMainData;

        private void Initform()
        {
            projectmaintable.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("ProjectName", "工事名") { Fixed = true }, // 2026年12月15日 横スクロールしても工事名を残す
                                new AntdUI.Column("Id", "状態") { Render = RenderProjectStatus }, // 2026年11月22日
                                new AntdUI.Column("BeamsNumber", "梁数") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("KPillarCount", "K 柱 トータル") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("SinglePillarCount", "単柱") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("CustomerName", "顧客名"),
                                new AntdUI.Column("BCount", "B") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("BGCount", "BG") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("FloorQuantity", "階数") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("ParsedQuantity", "解析数") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("Operation", "操作") { Render = RenderProjectLinks }, // 2026年12月6日 工事の出力フォルダ（jww/csv/excel）を開く

            };
            this.table1.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("FloorName", "階") { Fixed = true }, // 2026年12月15日 横スクロールしても階名を残す
                                new AntdUI.Column("ExportCount", "状態") { Render = RenderFloorStatus }, // 2026年11月22日
                                new AntdUI.Column("JwProjectMainDataId", "出力先") { Render = RenderFloorLinks }, // 2026年12月5日 NewProjectMainPage.WorkFolder.cs
                                new AntdUI.Column("Biaochi", "縮尺"),
                                new AntdUI.Column("MarkBeam", "符号"),
                                new AntdUI.Column("LianjieCompentType", "BR8/VPL"),
                                new AntdUI.Column("MinimalStrategy", "穴あけ方式")
                                {
                                    Render = (value, record, i_row) =>
        {
            bool b = value is bool v && v;
            return b ? "穴あけ最小化" : "通常の穴あけ";   // true 显示 XX，false 显示 YY
        }
                                },
                                new AntdUI.Column("BeamCount", "梁数") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("Width", "梁全長(m)") { Render = RenderFloorBeamLength, Align = AntdUI.ColumnAlign.Right }, // 2026年12月21日 NewProjectMainPage.BeamLength.cs
                                new AntdUI.Column("Height", "200×100(m)") { Render = RenderFloorBeamLength100, Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("Scale", "200×200(m)") { Render = RenderFloorBeamLength200, Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("HorizontalBeamsCount", "水平梁数") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("VerticalBeamsCount", "垂直梁数") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("KPillarCount", "K柱トータル") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("SinglePillarCount", "単柱") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("BCount", "Ｂ金物") { Align = AntdUI.ColumnAlign.Right },
                                new AntdUI.Column("BGCount", "BG金物") { Align = AntdUI.ColumnAlign.Right },
                                // 2026年12月24日 内部の ID は表示しない。作成日時は「取込日時」として表示
                                new AntdUI.Column("CreationTime", "取込日時") { Render = (v, r, i) => r is JwProjectSubData s ? s.CreationTime.ToString("yyyy/MM/dd HH:mm") : "" },
            };
            menulist = new AntdUI.IContextMenuStripItem[]
            {
                new AntdUI.ContextMenuStripItem("要確認の梁を表示", ""), // 2026年11月22日
                new AntdUI.ContextMenuStripItemDivider(),
                new AntdUI.ContextMenuStripItem("梁JW出力", "バッチ"),
                new AntdUI.ContextMenuStripItem("番付図上JW出力", ""),
                new AntdUI.ContextMenuStripItem("番付図下JW出力", ""),
                new AntdUI.ContextMenuStripItem("ブレース施工図", ""),
                new AntdUI.ContextMenuStripItem("金物伏図JW出力", ""), // 2026年12月21日
                new AntdUI.ContextMenuStripItemDivider(),
                new AntdUI.ContextMenuStripItem("梁製造CSV", ""),
                new AntdUI.ContextMenuStripItem("削除", ""),
            };

            //2026年4月17日 增加整个项目梁编号重新生成的功能
            mainmenulist = new IContextMenuStripItem[]
            {
                new ContextMenuStripItem(DodaiMenu,""), // 2026年12月10日 土台梁符号
                new ContextMenuStripItem("梁番号の一括付け直し",""),
                new ContextMenuStripItem("梁統計",""),
                //new ContextMenuStripItem("3D 表示（建物全体）",""), // 2026年11月27日
                new ContextMenuStripItem("一括出力",""), // 2026年11月22日
                new ContextMenuStripItem("CSV出力",""), // 2026年12月11日 梁製造CSV だけ（Forms/CsvExportForm.cs）
                new ContextMenuStripItem("階数を変更",""), // 2026年11月22日
                new ContextMenuStripItemDivider(),
                new ContextMenuStripItem(WorkFolderOpenMenu,""), // 2026年12月5日 NewProjectMainPage.WorkFolder.cs
                new ContextMenuStripItem(WorkFolderSetMenu,""),
                new ContextMenuStripItem(WorkFolderResetMenu,""),
                new ContextMenuStripItemDivider(),
                new ContextMenuStripItem("削除","")
            };

            
            GlobalEvent.GetGlobalEvent().UpdateCodeEvent.Subscribe(JwProjectMainPage_UpdateCodeEvent);
            GlobalEvent.GetGlobalEvent().RefreshDataEvent += GlobalEvent_RefreshDataEvent;
            AddOperatorColumns(); // 2026年12月24日 SQL Server のときだけ（NewProjectMainPage.Operators.cs）
            BuildPage(); // 2026年12月11日 顧客管理と同じレイアウト（NewProjectMainPage.Layout.cs）
            InitExportBar(); // 2026年11月22日 NewProjectMainPage.ExportBar.cs
            SetupFloorsRowHeight(); // 2026年12月15日 階一覧は 5 行分、残りを工事一覧へ（NewProjectMainPage.Layout.cs）
            base.InitData();
        }

        #region gloal event
        private async void GlobalEvent_RefreshDataEvent(object? sender, EventArgs e)
        {
            await ReloadData();
        }

        private async Task JwProjectMainPage_UpdateCodeEvent(object? sender, UpdateCodeArgs e)
        {
            var z = await JwProjectMainService.ChangeBeamGongqu(e.Id, e.NewCode);
            var msg = $"梁番号:{z.BeamCode}、新しい工区コード:{e.NewCode}";
            this.SuccessModal(msg);
        }
        #endregion

        #region winform event   
        private async void NewProjectMainPage_Load(object sender, EventArgs e)
        {
            //this.jwProjectMainDataBindingSource.DataSource = JwProjectMainService.GetAllAsync().Result;
            //this.projectmaintable.DataSource = this.jwProjectMainDataBindingSource;
            await ReloadData();
        }

        private void NewProjectMainPage_FormClosed(object sender, FormClosedEventArgs e)
        {
            GlobalEvent.GetGlobalEvent().UpdateCodeEvent.Unsubscribe(JwProjectMainPage_UpdateCodeEvent);
            GlobalEvent.GetGlobalEvent().RefreshDataEvent -= GlobalEvent_RefreshDataEvent;
        }

        private async void button2_Click(object sender, EventArgs e)
        {
            if (projectmaintable.SelectedIndex > 0)
            {
                var selectedmaindata = this.projectmaintable[projectmaintable.SelectedIndex - 1].record as JwProjectMainData;
                if (selectedmaindata != null)
                {
                    if (selectedmaindata.ProjectStatus == ProjectStatus.Budget)
                    {
                        string emsg = string.Format("{0}には予算が生成されているためアップロードできません", selectedmaindata.ProjectName);
                        UiMsg.ShowError(emsg);
                        return;
                    }
                    // 2026年11月22日 工事の階数分を取り込み済みなら、それ以上は取り込めない
                    var blocked = await JwProjectMainService.CheckImportAsync(selectedmaindata.Id);
                    if (blocked != null)
                    {
                        UiMsg.ShowWarning(blocked);
                        return;
                    }
                    // 2026年12月10日 土台梁符号が未登録なら先に登録（登録しないと取り込めない）
                    if (!await FloorImportFlow.EnsureDodaiBeamCodesAsync(this, selectedmaindata)) return;
                    var f = new OpenFileDialog();
                    f.Filter = "Jww Files|*.jww|Jws Files|*.jws|All Files|*.*";
                    f.Multiselect = true; // 2026年11月22日 複数の階をまとめて取り込める
                    if (f.ShowDialog() != DialogResult.OK) return;
                    // 2026年11月22日 簡易確認・複数ファイルに対応した共通の流れ（Classes/FloorImportFlow.cs）
                    int saved = await FloorImportFlow.ImportFilesAsync(this, selectedmaindata, f.FileNames);
                    if (saved > 0) await ReloadData();
                }
            }
        }

        /// <summary>
        /// 2026年11月22日「識別色確認」：原来只是读取文件（早期的测试代码，读完什么也不显示）。
        /// 改为打开「色分布の確認」（参照のみ）。工事を選択していれば、その顧客の保存済みの色設定と照合する。
        /// </summary>
        #endregion

        #region data event

        private async void projectmaintable_SelectIndexChanged(object sender, EventArgs e)
        {
            if (projectmaintable.SelectedIndex > 0)
            {
                _selectedMainData = this.projectmaintable[projectmaintable.SelectedIndex - 1].record as JwProjectMainData;
                if (_selectedMainData != null)
                {
                    await JwProjectMainService.LoadSubDataAsync(_selectedMainData);
                    if (_selectedMainData == null) return; // 2026年12月24日 読み込み中に検索で選択が外れた
                    await LoadFloorBeamLengthsAsync(); // 2026年12月21日
                    if (_selectedMainData == null) return;
                    //this.dbContext.Entry(selecteddata).Collection(e => e.JwProjectSubDatas).Load();
                    this.table1.DataSource = _selectedMainData.JwProjectSubDatas.ToList();
                    selectedsubData = null!; // 2026年11月22日 別の工事を選んだら階の選択を解除
                    UpdateExportBar();
                }
                HasSelectedRow = true;
                /*                SelectedRow = projectmaintable.DataSource[projectmaintable.SelectedIndex]*/
                ;
            }
            else
            {
                HasSelectedRow = false;
                SelectedRow = null;
            }
        }

        private async void contextMenuStrip1_Opening(ContextMenuStripItem e)
        {
            if (e.Text.Equals("要確認の梁を表示") && selectedsubData != null)
            {
                await OpenFloorViewAsync(selectedsubData, needCheck: true); // 2026年11月22日
                return;
            }
            if (selectedsubData != null)
            {
                await JwProjectMainService.LoadSubCollectionAsync(selectedsubData);
            }
            if (e.Text.Equals("梁JW出力"))
            {
                if (selectedsubData != null)
                {

                    if (AntdUI.Modal.open(FindForm(), "確認", "この階のすべての梁図をJWで出力しますか？") == DialogResult.OK)
                    {
                        await Progress(async () => { await SaveSubBeams(selectedsubData); });
                        if (!string.IsNullOrEmpty(_nowsavefold))
                        {
                            this.SuccessModal("梁図を出力しました：" + _nowsavefold);
                            //UiMsg.ShowSuccess("梁図を出力しました：" + _nowsavefold);
                        }
                    }
                }
            }
            if (e.Text.Equals("番付図上JW出力"))
            {
                if (selectedsubData != null)
                {
                    await Progress(async () => { await SaveSubTopCanvas(selectedsubData); });
                    //SaveSubTopCanvas(selectedsubData);
                }
            }
            if (e.Text.Equals("番付図下JW出力"))
            {
                if (selectedsubData != null)
                {
                    await Progress(async () => { await SaveSubBottomCanvas(selectedsubData); });
                    //SaveSubBottomCanvas(selectedsubData);
                }
            }
            if (e.Text.Equals("ブレース施工図"))
            {
                if (selectedsubData != null)
                {
                    if (selectedsubData.JwLianjieDatas.Count == 0)
                    {
                        UiMsg.ShowError("この階にはブレースデータがありません");
                        return;
                    }
                    await Progress(async () => { await SaveSubCanvasLines(selectedsubData); });
                    //SaveSubCanvasLines(selectedsubData);
                }
            }
            if (e.Text.Equals("金物伏図JW出力"))
            {
                if (selectedsubData != null)
                {
                    await Progress(async () => { await SaveSubKanamono(selectedsubData); });
                }
            }
            if (e.Text.Equals("削除"))
            {
                if (selectedsubData != null)
                {
                    var tishimsg = string.Format("選択した階データ {0} を削除しますか？", selectedsubData.FloorName);
                    if (AntdUI.Modal.open(FindForm(), "確認", tishimsg) == DialogResult.OK)
                    {
                        await Progress(async () =>
                        {
                            await JwProjectMainService.DeleteSubData(selectedsubData.Id);
                            await ReloadData();
                        });

                    }

                }
            }
            if (e.Text.Equals("梁製造CSV"))
            {
                if (selectedsubData != null && LicenseGate.Require(JwLicense.Features.Csv)) // 2026年12月8日 ライセンス
                {
                    if (selectedsubData.JwBeamDatas.Count > 0)
                    {
                        await JwProjectMainService.LoadBeamCollectionsAsync(selectedsubData);
                        bool exported = false;
                        var work = await ResolveWorkFolderAsync(selectedsubData); // 2026年12月5日 作業フォルダ（無ければ従来どおり選ぶ）
                        await Progress(() =>
                        {
                            exported = ExportCsv(selectedsubData, work);
                        });
                        if (exported) RefreshFloorLinks();
                        if (exported) await CsvExportRecorder.RecordAsync(selectedsubData); // 2026年11月22日 状態列「CSV出力済」用
                    }

                }
            }
        }

        /// <summary>
        /// maintable的右键菜单，增加了整个项目梁编号重新生成和删除项目的功能
        /// </summary>
        /// <param name="e"></param>
        /// <summary>2026年12月10日 工事の右クリック：土台梁符号の登録（Forms/DodaiBeamCodeForm.cs）</summary>
        private const string DodaiMenu = "土台梁符号";

        private async void contextMenuStrip2_Opening(ContextMenuStripItem e)
        {
            if (e.Text.Equals("一括出力"))
            {
                await BatchExportAsync(); // NewProjectMainPage.BatchExport.cs
                return;
            }
            if (e.Text.Equals("CSV出力")) // 2026年12月11日
            {
                await ProjectCsvExportAsync(); // NewProjectMainPage.BatchExport.cs
                return;
            }
            if (e.Text.Equals("階数を変更"))
            {
                await ChangeFloorQuantityAsync(); // NewProjectMainPage.Floors.cs
                return;
            }
            if (e.Text.Equals(OperationLogMenu)) // 2026年12月24日
            {
                ShowOperationLog(); // NewProjectMainPage.Operators.cs
                return;
            }
            if (HandleWorkFolderMenu(e.Text)) return; // 2026年12月5日 NewProjectMainPage.WorkFolder.cs
            if (e.Text.Equals("削除"))
            {
                if (_selectedMainData!=null)
                {
                        var tishimsg = string.Format("選択した工事 {0} を削除しますか？", _selectedMainData.ProjectName);
                        if (AntdUI.Modal.open(FindForm(), "確認", tishimsg) == DialogResult.OK)
                        {
                            await Progress(async () =>
                            {
                                await JwProjectMainService.DeletMain(_selectedMainData.Id);
                                await ReloadData();
                            });
                        }   
                }
            }
            if (e.Text.Equals(DodaiMenu))
            {
                if (_selectedMainData != null) DodaiBeamCodeForm.Edit(FindForm(), _selectedMainData);
                return;
            }
            if(e.Text.Equals("梁番号の一括付け直し"))
                {
                    if (_selectedMainData != null)
                    {
                        await Progress(async () =>
                        {
                             await JwProjectMainService.UnifyBeamCode(_selectedMainData.Id);
                            var msg = $"工事 {_selectedMainData.ProjectName} の梁番号を再生成しました。";
                            this.SuccessModal(msg);
                        });
                    }
            }
            if (e.Text.Equals("梁統計"))
            {
                if( _selectedMainData != null)
                {
                    ShowBeamStats(_selectedMainData);
                }
            }
            if (e.Text.Equals("3D 表示（建物全体）")) // 2026年11月27日
            {
                if (_selectedMainData != null && LicenseGate.Require(JwLicense.Features.View3D)) // 2026年12月8日 ライセンス
                {
                    using var card = RGBControls.Controls.DrillWaitCard.Show(this, "3D 表示を開いています…", "全階のデータを読み込み中");
                    using var f = new Building3DForm(_selectedMainData);
                    card.CloseWhenReady(f, f.DataLoaded);
                    f.ShowDialog(this);
                }
            }
        }

        int nowhoverrow = -1;
        private void table1_CellHover(object sender, TableHoverEventArgs e)
        {
            nowhoverrow = e.RowIndex;
        }


        /// <summary>
        /// 双击项目行
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void projectmaintable_CellClick(object sender, TableClickEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (e.RowIndex > 0)
                {
                    _selectedMainData = projectmaintable[e.RowIndex - 1].record as JwProjectMainData;
                    if (_selectedMainData != null)
                    {
                        AntdUI.ContextMenuStrip.open(this, it =>
                        {
                            contextMenuStrip2_Opening(it);
                        }, mainmenulist);
                    }
                    projectmaintable.SelectedIndex = e.RowIndex;
                }
            }
        }

        private async void table1_CellClick(object sender, TableClickEventArgs e)
        {
            // 2026年11月22日 状態列の「要確認」をクリックすると、その階の要確認の梁を表示
            if (await TryOpenNeedCheckFromStatusCellAsync(e)) return;
            if (e.Button == MouseButtons.Right)
            {
                if (e.RowIndex > 0)
                {
                    selectedsubData = table1[e.RowIndex - 1].record as JwProjectSubData;
                    if (selectedsubData != null)
                    {
                        AntdUI.ContextMenuStrip.open(this, it =>
                        {
                            contextMenuStrip1_Opening(it);
                        }, menulist);
                    }
                    table1.SelectedIndex = e.RowIndex;
                }
            }
        }


        private async void table1_CellDoubleClick(object sender, TableClickEventArgs e)
        {
            // 2026年11月22日 階画面を開く処理は NewProjectMainPage.Interaction.cs に移した（要確認の表示と共用）。
            // 原来的条件 e.RowIndex > -1 在双击表头（0）时会读取第 -1 行，改为 > 0
            if (e.RowIndex > 0 && table1[e.RowIndex - 1].record is JwProjectSubData z)
                await OpenFloorViewAsync(z, needCheck: false);
        }

        #endregion

        private async Task ReloadData()
        {
            _reloads++;
            if (DatabaseStartup.IsRemote) await LoadRemoteListInfoAsync(); // 2026年12月24日 状態列・作成者・取込者（NewProjectMainPage.Operators.cs）
            else await RefreshFloorChecksAsync(); // 2026年11月22日 状態列の集計（読み取りのみ）
            this.jwProjectMainDataBindingSource.DataSource = ApplySearch(await JwProjectMainService.GetAllAsync()); // 2026年11月24日 ホームからの絞り込み・2026年12月24日 検索
            this.projectmaintable.DataSource = this.jwProjectMainDataBindingSource;
            this.projectmaintable.Refresh();
            if (_selectedMainData != null)
            {
                var refreshedMainData = await JwProjectMainService.GetByIdAsync(_selectedMainData.Id);
                if (refreshedMainData != null)
                {
                    _selectedMainData = refreshedMainData;
                    await JwProjectMainService.LoadSubDataAsync(_selectedMainData);
                    await LoadFloorBeamLengthsAsync(); // 2026年12月21日
                    this.table1.DataSource = _selectedMainData.JwProjectSubDatas.ToList();
                    this.table1.Refresh();
                }
                else
                {
                    this.table1.DataSource = null;
                    this.table1.Refresh();
                }
            }
            else
            {
                this.table1.DataSource = null;
                this.table1.Refresh();
            }
            UpdateExportBar(); // 2026年11月22日 再読み込みで選択が外れたらボタンも無効に
        }


        // 2026年11月21日 改为真正等待任务完成（见 SpinRunner）。async lambda 会优先匹配 Func<Task> 重载。
        private Task Progress(Func<Task> work) => SpinRunner.RunAsync(_parentForm, work);

        private Task Progress(Action action) => SpinRunner.RunAsync(_parentForm, action);

        private string _nowsavefold = "";


        #region 各类jww及施工图导出

        private async Task SaveSubBeams(JwProjectSubData data)
        {
            _nowsavefold = "";
            // 2026年12月5日 作業フォルダがあれば「作業フォルダ\階\jww\梁図」へ（既存なら上書き確認）。無ければ従来どおり選ぶ
            var work = await ResolveWorkFolderAsync(data);
            if (work != null)
            {
                var dir = ProjectWorkFolder.BeamDir(work, data.FloorName);
                if (!ProjectWorkFolder.PrepareBeamDir(FindForm(), dir)) return;
                await WriteBeamJwwsAsync(data, dir);
                _nowsavefold = dir;
                RefreshFloorLinks();
                return;
            }
            System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
            dialog.Description = "";

            if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BeamJw) == DialogResult.OK)
            {
                await SaveSubBeamsTo(data, dialog.SelectedPath, clearProjectFolder: true);
            }
        }

        /// <summary>
        /// 2026年11月22日 選んだフォルダへ梁図を書き出す（一括出力と共用。中身は原来的处理）。
        /// clearProjectFolder：原来是把「工事名」文件夹整个删掉再建（单层导出保持不变）；一括出力では消さない。
        /// </summary>
        private async Task SaveSubBeamsTo(JwProjectSubData data, string selectedPath, bool clearProjectFolder)
        {
            var maindata = await JwProjectMainService.GetByIdAsync(data.JwProjectMainDataId);
            {
                //this.ShowProcessForm(200);
                string foldPath = selectedPath + "\\" + maindata.ProjectName;
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }
                else if (clearProjectFolder)
                {
                    Directory.Delete(foldPath, true);
                    Directory.CreateDirectory(foldPath);
                }
                _nowsavefold = foldPath;
                await WriteBeamJwwsAsync(data, foldPath + "\\" + data.FloorName);
            }
        }

        /// <summary>2026年12月5日 梁図（1 本 1 ファイル）を subpath へ書き出す（原来写在 SaveSubBeamsTo 里的处理）。</summary>
        private async Task WriteBeamJwwsAsync(JwProjectSubData data, string subpath)
        {
            {
                await JwProjectMainService.LoadSubCollectionAsync(data);
                await JwProjectMainService.LoadBeamCollectionsAsync(data);
                if (!Directory.Exists(subpath))
                {
                    Directory.CreateDirectory(subpath);
                }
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
            var dir = await ResolveFloorDirAsync(data, ProjectWorkFolder.Kind.Jww, ProjectWorkFolder.TopFileName(data));
            if (dir == "") return; // 上書きしない
            if (dir != null) { await SaveSubTopCanvasTo(data, dir); AfterFloorExport(dir); return; }
            System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
            dialog.Description = "";
            if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BanzukeTop) == DialogResult.OK)
            {
                await SaveSubTopCanvasTo(data, dialog.SelectedPath);
            }
        }

        /// <summary>2026年11月22日 選んだフォルダへ番付図（上）を書き出す（一括出力と共用。中身は原来的处理）。</summary>
        private async Task SaveSubTopCanvasTo(JwProjectSubData data, string selectedPath)
        {
            {
                string foldPath = selectedPath;// + "\\" + data.FloorName;
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }

                await JwProjectMainService.LoadSubCollectionAsync(data);
                await JwProjectMainService.LoadBeamCollectionsAsync(data);
                JwCanvas jwCanvas = data.DataToCanvas();
                jwCanvas.BindDrawOtherEvent();
                var lst = jwCanvas.DrawShigong(true);
                using var a = new JwwHelper.JwwWriter();
                //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                //a.InitHeader("template150.jww");
                var headerpath = string.Format("template{0}.jww", data.Biaochi);
                a.InitHeader(headerpath);
                foreach (var s in lst)
                {
                    a.AddData(s);
                }
                //foreach(var b in jwDraw.Biaozhu+
                //)
                //{
                //    a.AddData(b);
                //}
                a.Write(foldPath + "\\" + data.FloorName + " 上F孔伏図.jww");
            }
        }

        private async Task SaveSubBottomCanvas(JwProjectSubData data)
        {
            var dir = await ResolveFloorDirAsync(data, ProjectWorkFolder.Kind.Jww, ProjectWorkFolder.BottomFileName(data));
            if (dir == "") return; // 上書きしない
            if (dir != null) { await SaveSubBottomCanvasTo(data, dir); AfterFloorExport(dir); return; }
            System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
            dialog.Description = "";
            if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.BanzukeBottom) == DialogResult.OK)
            {
                await SaveSubBottomCanvasTo(data, dialog.SelectedPath);
            }
        }

        /// <summary>2026年11月22日 選んだフォルダへ番付図（下）を書き出す（一括出力と共用。中身は原来的处理）。</summary>
        private async Task SaveSubBottomCanvasTo(JwProjectSubData data, string selectedPath)
        {
            {
                string foldPath = selectedPath;// + "\\" + data.FloorName;
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }

                await JwProjectMainService.LoadSubCollectionAsync(data);
                await JwProjectMainService.LoadBeamCollectionsAsync(data);
                JwCanvas jwCanvas = data.DataToCanvas();
                jwCanvas.BindDrawOtherEvent();
                var lst = jwCanvas.DrawShigong(false);
                using var a = new JwwHelper.JwwWriter();
                //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                //a.InitHeader("template.jww");
                var headerpath = string.Format("template{0}.jww", data.Biaochi);
                a.InitHeader(headerpath);
                foreach (var s in lst)
                {
                    a.AddData(s);
                }
                //foreach(var b in jwDraw.Biaozhu+
                //)
                //{
                //    a.AddData(b);
                //}
                a.Write(foldPath + "\\" + data.FloorName + " 下F孔伏図.jww");
            }
        }
        private async Task SaveSubCanvasLines(JwProjectSubData data)
        {
            var dir = await ResolveFloorDirAsync(data, ProjectWorkFolder.Kind.Jww, ProjectWorkFolder.BraceFileName(data));
            if (dir == "") return; // 上書きしない
            if (dir != null) { await SaveSubCanvasLinesTo(data, dir); AfterFloorExport(dir); return; }
            System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog();
            dialog.Description = "";
            if (RGBControls.Classes.ExportFolders.Show(dialog, RGBControls.Classes.ExportFolders.Brace) == DialogResult.OK)
            {
                await SaveSubCanvasLinesTo(data, Path.Combine(dialog.SelectedPath, data.FloorName ?? "")); // 従来どおり「選んだフォルダ\階」
            }
        }

        /// <summary>2026年11月22日 フォルダへブレース施工図を書き出す（一括出力と共用。中身は原来的处理）。
        /// 2026年12月5日 folder は書き出すフォルダそのもの（以前は中で「\階」を足していた。従来の出力は呼び出し側で足す）。</summary>
        private async Task SaveSubCanvasLinesTo(JwProjectSubData data, string folder)
        {
            string flname = ProjectWorkFolder.BraceFileName(data);
            {
                string foldPath = folder;
                if (!Directory.Exists(foldPath))
                {
                    Directory.CreateDirectory(foldPath);
                }
                await JwProjectMainService.LoadSubCollectionAsync(data);
                await JwProjectMainService.LoadBeamCollectionsAsync(data);
                JwCanvas jwCanvas = data.DataToCanvas();
                jwCanvas.BindDrawOtherEvent();
                var lst = jwCanvas.DrawLinesToJww();
                using var a = new JwwHelper.JwwWriter();
                //JwwHelper.dllと同じフォルダに"template.jww"が必要です。
                //"template.jww"は適当なjwwファイルでそのファイルからjwwファイルのヘッダーをコピーします。
                //Headerをプログラムから設定してもいいのですが、項目が多いので大変です。
                //a.InitHeader("template.jww");
                var headerpath = string.Format("template{0}.jww", data.Biaochi);
                a.InitHeader(headerpath);
                foreach (var s in lst)
                {
                    a.AddData(s);
                }
                //foreach(var b in jwDraw.Biaozhu)
                //{
                //    a.AddData(b);
                //}
                a.Write(foldPath + "\\" + flname);
            }
        }

        /// <summary>
        /// 2026年11月22日 CSV ファイルの書き込み（原来写在 ExportCsv 里的处理，一括出力と共用。編码处理不变）。
        /// </summary>
        private static void WriteCsvFile(string fName, string csvstr)
        {
            // 参数1：写入文件的文件名；参数2：写入文件的内容
            byte[] bs = Encoding.GetEncoding("UTF-8").GetBytes(csvstr);
            bs = Encoding.Convert(Encoding.GetEncoding("UTF-8"), Encoding.Default, bs);
            string q = Encoding.Default.GetString(bs);
            System.IO.File.WriteAllText(fName, q, Encoding.GetEncoding("Shift-JIS"));   // 向文件中写入内容
        }

        /// <returns>ファイルを書き出したら true（キャンセル・データなしは false）</returns>
        private bool ExportCsv(JwProjectSubData data, string? workFolder)
        {
            bool written = false;
            var canvas = data.DataToCanvas();
            if (canvas != null && canvas.Beams.Count != 0)
            {
                var csvstr = canvas.ToProcessCsv();
                if (!string.IsNullOrEmpty(csvstr))
                {
                    // 2026年11月22日 出力前に内容を確認（CSV の内容は変えない）
                    if (!CsvExportConfirmForm.Confirm(this, data, csvstr)) return false;
                    if (workFolder != null)
                    {
                        // 2026年12月5日 「作業フォルダ\階\csv」へ（同名は上書き確認）
                        var dir = ProjectWorkFolder.FloorDir(workFolder, data.FloorName, ProjectWorkFolder.Kind.Csv);
                        var file = Path.Combine(dir, ProjectWorkFolder.CsvFileName(data));
                        if (!ProjectWorkFolder.ConfirmOverwrite(FindForm(), file)) return false;
                        Directory.CreateDirectory(dir);
                        WriteCsvFile(file, csvstr);
                        this.SuccessModal("CSVへのエクスポートが完了しました：" + file);
                        return true;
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
                        WriteCsvFile(fName, csvstr);
                        written = true;
                        AntdUI.Modal.open(new AntdUI.Modal.Config(FindForm(), "完了", "CSVへのエクスポートが完了しました。", AntdUI.TType.Success)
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

        #endregion

        #region 新增项目
        public JwqitaService jwqitaService => ServiceFactory.GetInstance().CreateJwqitaService();
        private async void button1_Click(object sender, EventArgs e) => await AddProjectAsync();

        /// <summary>工事を追加（ボタン・ワークベンチ共通。2026年11月24日 ワークベンチから完了を待てるよう Task に分離）</summary>
        // 2026年12月6日 customerId を渡すと顧客を選んだ状態で開く（顧客管理の「この顧客で工事を追加」）
        private async Task AddProjectAsync(long? customerId = null)
        {
            AntdEditOption option = new AntdEditOption();
            option.AutoLabelWidth = true;
            option.Text = "追加";
            option.AddText("ProjectName", "工事名", null, true);
            option.AddText("SiteAddress", "建設現場住所", null, true);
            option.AddInteger("FloorQuantity", "階数", 1); // 2026年11月22日 取り込める階の上限になる（1 以上）
            //option.AddText("JwCustomerDataId", "顧客", null, false);
            //option.AddText("Telephone", "電話", null, false);


            //GetAllJwCustomerDatasAsync
            var cdlst = await jwqitaService.GetAllJwCustomerDatasAsync(null);
            var cuslst = cdlst;

            option.AddCombobox("JwCustomerDataId", "顧客", cuslst, "CompanyName", "Id", customerId ?? 0);
            // 2026年12月5日 作業フォルダ（空欄なら既定の「出力フォルダ\工事名」）
            option.AddFolder("WorkFolder", "作業フォルダ", "", WorkFolderPlaceholder(""));
            //option.AddCombobox("Info", "关联", infoList, "Name", "Id", "2");
            //option.AddSwitch("Switch", "选择", false, "打开", "关闭");
            //option.AddComboTreeView("ComboTree", "选择", nodes, nodes[1].Nodes[1]);
            //option.AddComboCheckedListBox("checkedList", "选择", checkedItems, "CCC");
            AntdEditForm frm = new AntdEditForm(option);
            frm.Render();
            frm.CheckedData += Frm_CheckedData;//校验
            if (frm.GetEditor("ProjectName") is AntdUI.Input nameInput && frm.GetEditor("WorkFolder") is AntdUI.Input folderInput)
                nameInput.TextChanged += (s, e) => folderInput.PlaceholderText = WorkFolderPlaceholder(nameInput.Text);
            // 2026年12月8日 顧客は一覧から選ぶほか、新しい名前を手入力できる（一致が無ければ保存時に顧客を追加）
            if (frm.GetEditor("JwCustomerDataId") is AntdUI.Input customerInput)
                customerInput.PlaceholderText = "選択、または新しい顧客名を入力";
            frm.ShowDialog();
            if (frm.IsOK)
            {
                // 2026年12月8日 手入力の顧客名が一覧に無ければ、その名前で顧客を追加してから工事を保存する
                // （顧客が 0 件のときは選択肢が無く、ここで落ちていた）
                var customerName = CustomerText(frm);
                long? matchedId = MatchCustomerId(frm, cdlst, customerName);
                if (matchedId == null)
                {
                    var newCustomer = new JwCustomerData { CompanyName = customerName };
                    await jwqitaService.AddJwCustomerDataAsync(newCustomer);
                    matchedId = newCustomer.Id;
                    ShowSuccessTip($"顧客「{customerName}」を追加しました（解析設定は顧客管理で行ってください）");
                }

                JwProjectMainData customerdata = new JwProjectMainData();
                customerdata.ProjectName = frm["ProjectName"].ToString();
                customerdata.SiteAddress = frm["SiteAddress"].ToString();
                customerdata.FloorQuantity = Convert.ToInt32(frm["FloorQuantity"].ToString());
                customerdata.Biaochi = "";
                customerdata.JwCustomerDataId = matchedId.Value;
                //customerdata.Telephone = frm["Telephone"].ToString();
                await JwProjectMainService.AddMainData(customerdata);
                // 2026年12月5日 作業フォルダを固定（自分で選んだもの、無ければ既定。出力フォルダ未設定なら初回出力時に決める）
                var workFolder = frm["WorkFolder"]?.ToString()?.Trim();
                if (string.IsNullOrEmpty(workFolder)) workFolder = ProjectWorkFolder.DefaultFor(customerdata.ProjectName);
                if (!string.IsNullOrEmpty(workFolder)) ProjectWorkFolder.SetStored(customerdata.Id, workFolder);
                await ReloadData();
            }
        }

        private static string WorkFolderPlaceholder(string projectName)
        {
            var def = ProjectWorkFolder.DefaultFor(string.IsNullOrWhiteSpace(projectName) ? "<工事名>" : projectName);
            return def == null ? "空欄なら初回出力時に決めます（出力フォルダ未設定）" : "空欄なら既定：" + def;
        }


        /// <summary>2026年12月8日 顧客欄に表示されている文字（選んだ顧客名、または手入力した名前）。</summary>
        private static string CustomerText(AntdEditForm frm) =>
            (frm.GetEditor("JwCustomerDataId") as AntdUI.Input)?.Text?.Trim() ?? "";

        /// <summary>
        /// 2026年12月8日 顧客欄の文字に一致する顧客の Id（無ければ null＝新しい顧客）。
        /// 手入力すると選択位置は前のまま残るので、選択位置ではなく文字で判断する。同名があるときは選択中の顧客を優先。
        /// </summary>
        private static long? MatchCustomerId(AntdEditForm frm, List<JwCustomerData> customers, string name)
        {
            bool Same(JwCustomerData c) => string.Equals(c.CompanyName?.Trim(), name, StringComparison.OrdinalIgnoreCase);
            if (frm["JwCustomerDataId"] is long selectedId && customers.Any(c => c.Id == selectedId && Same(c)))
                return selectedId;
            return customers.FirstOrDefault(Same)?.Id;
        }

        private bool Frm_CheckedData(object sender, AntdEditForm.EditFormEventArgs e)
        {
            // 2026年12月8日 顧客は必須（選択、または新しい名前を入力）
            if (string.IsNullOrEmpty(CustomerText(e.Form)))
            {
                e.Form.SetEditorFocus("JwCustomerDataId");
                ShowWarningTip("顧客を選択するか、新しい顧客名を入力してください");
                return false;
            }
            if (string.IsNullOrEmpty(e.Form["ProjectName"].ToString()))
            {
                e.Form.SetEditorFocus("ProjectName");
                ShowWarningTip("工事名を入力してください");
                return false;
            }
            // 2026年11月22日 階数は取り込める階の上限になるので 1 以上
            if (!int.TryParse(e.Form["FloorQuantity"]?.ToString(), out var floors) || floors < 1)
            {
                e.Form.SetEditorFocus("FloorQuantity");
                ShowWarningTip("階数は 1 以上を入力してください");
                return false;
            }
            //if (Convert.ToDouble(e.Form["UnitPrice"]) == 0)
            //{
            //    e.Form.SetEditorFocus("単価");
            //    ShowWarningTip("単価をゼロにすることはできません");
            //    return false;
            //}

            return true;
        }
        #endregion

       
    }
}
