using JwCore;
using JwServices;
using RGBControls.Classes;
using RGBControls.Forms;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年11月24日 ワークベンチ（ホーム）から呼ぶ操作。中身は工事一覧の既存の処理（取り込み・確認・出力など）をそのまま使う。
    /// あわせて「絞り込み」：ワークベンチの数字カードから、関係する工事だけを一覧に出す（上に「解除」）。
    /// </summary>
    public partial class NewProjectMainPage
    {
        private HashSet<long>? _homeFilter;
        private Panel? _filterBanner;
        private System.Windows.Forms.Label? _filterLabel;

        /// <summary>工事一覧の絞り込み（ids が null なら解除）。</summary>
        public async Task SetHomeFilterAsync(IEnumerable<long>? ids, string? label)
        {
            _homeFilter = ids == null ? null : new HashSet<long>(ids);
            EnsureFilterBanner();
            _filterBanner!.Visible = _homeFilter != null;
            _filterLabel!.Text = $"絞り込み中：{label}（{_homeFilter?.Count ?? 0} 件）";
            await ReloadData();
        }

        private void EnsureFilterBanner()
        {
            if (_filterBanner != null) return;
            _filterLabel = new System.Windows.Forms.Label { AutoSize = true, Margin = new Padding(8, 8, 12, 0), ForeColor = Color.FromArgb(48, 48, 48) };
            var clear = new LinkLabel { Text = "解除", AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            clear.LinkClicked += async (s, e) => await SetHomeFilterAsync(null, null);
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            flow.Controls.Add(_filterLabel);
            flow.Controls.Add(clear);
            _filterBanner = new Panel { Dock = DockStyle.Top, Height = S(34), Margin = new Padding(0, 0, 0, S(8)), BackColor = WorkbenchTheme.BlueTint, Visible = false };
            _filterBanner.Controls.Add(flow);
            _root.Controls.Add(_filterBanner, 0, 1); // 見出しと工事一覧の間（NewProjectMainPage.Layout.cs）
        }

        /// <summary>ReloadData から呼ぶ：絞り込み中なら該当する工事だけにする。</summary>
        private List<JwProjectMainData> ApplyHomeFilter(List<JwProjectMainData> all) =>
            _homeFilter == null ? all : all.Where(m => _homeFilter.Contains(m.Id)).ToList();

        private async Task<JwProjectMainData?> FindMainAsync(long mainId) =>
            (await JwProjectMainService.GetAllAsync()).FirstOrDefault(m => m.Id == mainId); // 顧客も読み込まれる

        // ───────── ワークベンチからの操作 ─────────

        /// <summary>工事を追加（工事一覧の「工事を追加」と同じ）。</summary>
        public Task AddProjectFromHomeAsync(long? customerId = null) => AddProjectAsync(customerId);

        /// <summary>図面の取り込み（工事一覧の「アップロード」と同じ確認・流れ。複数ファイル可）。</summary>
        public async Task ImportFromHomeAsync(long mainId)
        {
            var main = await FindMainAsync(mainId);
            if (main == null) return;
            if (main.ProjectStatus == ProjectStatus.Budget)
            {
                UiMsg.ShowError($"{main.ProjectName}には予算が生成されているためアップロードできません");
                return;
            }
            var blocked = await JwProjectMainService.CheckImportAsync(main.Id);
            if (blocked != null) { UiMsg.ShowWarning(blocked); return; }
            if (!await FloorImportFlow.EnsureDodaiBeamCodesAsync(this, main)) return; // 2026年12月10日 土台梁符号
            using var f = new OpenFileDialog { Filter = "Jww Files|*.jww|Jws Files|*.jws|All Files|*.*", Multiselect = true };
            if (f.ShowDialog() != DialogResult.OK) return;
            int saved = await FloorImportFlow.ImportFilesAsync(this, main, f.FileNames);
            if (saved > 0) await ReloadData();
        }

        /// <summary>要確認の梁を表示（階画面を要確認だけで開く）。</summary>
        public async Task OpenNeedCheckFromHomeAsync(string subId)
        {
            var sub = await JwProjectMainService.FindSubData(s => s.Id == subId);
            if (sub != null) await OpenFloorViewAsync(sub, needCheck: true);
        }

        /// <summary>梁製造 CSV の出力（確認画面 → 保存。工事一覧の「梁製造CSV」と同じ）。</summary>
        public async Task ExportCsvFromHomeAsync(string subId)
        {
            if (!LicenseGate.Require(JwLicense.Features.Csv)) return; // 2026年12月8日 ライセンス
            var sub = await JwProjectMainService.FindSubData(s => s.Id == subId);
            if (sub == null) return;
            await JwProjectMainService.LoadSubCollectionAsync(sub);
            await JwProjectMainService.LoadBeamCollectionsAsync(sub);
            if (sub.JwBeamDatas.Count == 0) { UiMsg.ShowWarning("この階には梁がありません。"); return; }
            bool exported = false;
            var work = await ResolveWorkFolderAsync(sub); // 2026年12月5日 作業フォルダ（無ければ従来どおり選ぶ）
            await Progress(() => { exported = ExportCsv(sub, work); });
            if (exported) await CsvExportRecorder.RecordAsync(sub);
        }

        /// <summary>梁統計。</summary>
        public async Task BeamStatsFromHomeAsync(long mainId)
        {
            var main = await FindMainAsync(mainId);
            if (main == null) return;
            ShowBeamStats(main);
        }

        /// <summary>梁統計を開く（ホーム・右クリックメニュー共用）。</summary>
        private void ShowBeamStats(JwProjectMainData main)
        {
            using var card = RGBControls.Controls.DrillWaitCard.Show(this, "梁統計を開いています…", "全階の梁を集計中");
            using var f = new ShowAllBeams(main);
            card.CloseWhenReady(f, f.DataLoaded);
            f.ShowDialog();
        }

        /// <summary>一括出力。</summary>
        public async Task BatchExportFromHomeAsync(long mainId)
        {
            var main = await FindMainAsync(mainId);
            if (main == null) return;
            _selectedMainData = main;
            await BatchExportAsync();
        }

    }
}
