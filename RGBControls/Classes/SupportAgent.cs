using System.Globalization;
using JwCore;
using JwData;
using JwLicense;
using JwServices;
using JwSharedConfig;
using JwSharedConfig.Config;
using Microsoft.EntityFrameworkCore;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月19日 サーバーとのやり取り（在線記録・業務データの取得・検証データの受け取り）の画面側。
    /// 通信は JwLicense/DeviceAgent.cs。ここではデータベースの集計・書き出しと、確認画面だけを受け持つ。
    /// 画面の DbContext は使わず、別の DbContext で読むだけなので、操作中でも影響しない。
    /// </summary>
    public static class SupportAgent
    {
        private static DeviceAgent? _agent;
        private static SynchronizationContext? _ui;
        private static volatile string _database = "";

        /// <summary>ライセンス確認の前に呼ぶ（接続できなくても起動は止めない）。</summary>
        public static void Start(string appVersion)
        {
            try
            {
                _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
                _agent = new DeviceAgent(new DeviceAgentOptions
                {
                    ServerUrl = LicenseDefaults.ResolveServerUrl(),
                    MachineIdProvider = () => LicenseManager.MachineCode,
                    AppVersion = appVersion,
                    StateDirectory = Path.Combine(AppDataPaths.RootDirectory, "support"),
                    VerifyMode = AppDataPaths.Verify != null,
                    AllowCapture = () => AppConfigManager.Current.Support.AllowDataCapture,
                    Database = () => _database,
                    Summary = SummaryAsync,
                    BuildPackage = (drawings, file) => Task.Run(() =>
                    {
                        using var context = ServiceFactory.GetInstance().CreateContext();
                        SupportPackage.Build(context, file, drawings, appVersion, _database);
                    }),
                    ConfirmPush = ConfirmPushAsync,
                    ImportPush = ImportPushAsync,
                });
                _agent.Start();
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Support agent start failed");
            }
        }

        /// <summary>データベースの準備ができた（DatabaseStartup の後、画面のスレッドで呼ぶ）。</summary>
        public static void DatabaseReady()
        {
            try
            {
                ServiceFactory.GetInstance(); // 初回の作成を画面のスレッドで済ませる
                var db = AppConfigManager.Current.Database;
                _database = DatabaseStartup.IsRemote ? $"sqlserver:{db.Server}/{db.Database}" : "local";
                _agent?.Wake();
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Support agent database setup failed");
            }
        }

        /// <summary>取り込んだ図面の控えを残す（保存の後に呼ぶ。失敗しても取り込みには影響しない）。</summary>
        public static void ArchiveDrawing(string? floorId, string? path)
        {
            if (string.IsNullOrEmpty(floorId) || string.IsNullOrEmpty(path)) return;
            _ = Task.Run(() =>
            {
                try { DrawingArchive.Save(floorId, path); }
                catch (Exception ex) { JwLogging.AppLog.Warn("Drawing archive failed: {Error}", ex.Message); }
            });
        }

        /// <summary>件数だけの集計。ホーム（EmptyPage.Workbench の Render）と同じ数え方。</summary>
        private static async Task<Dictionary<string, long>?> SummaryAsync()
        {
            using var context = ServiceFactory.GetInstance().CreateContext();
            var s = await new JwProjectMainService(context).GetHomeSummaryAsync().ConfigureAwait(false);
            var floorIds = s.Floors.Select(f => f.Id).ToHashSet();
            var imported = s.Floors.GroupBy(f => f.MainId).ToDictionary(g => g.Key, g => g.Count());
            var needCheck = s.Checks.Where(c => c.NeedsCheck && floorIds.Contains(c.SubId)).Select(c => c.SubId).ToHashSet();
            var active = s.Projects.Where(p => p.Status != ProjectStatus.Budget).ToList();
            var now = DateTime.Now;
            return new Dictionary<string, long>
            {
                ["customers"] = s.CustomerCount,
                ["projects"] = s.Projects.Count,
                ["active"] = active.Count,
                ["missingFloors"] = active.Sum(p => Math.Max(0, p.FloorQuantity - imported.GetValueOrDefault(p.Id))),
                ["needCheck"] = needCheck.Count,
                ["noCsv"] = s.Floors.Count(f => f.ExportCount == 0 && !needCheck.Contains(f.Id)),
                ["thisMonth"] = s.Floors.Count(f => f.Created.Year == now.Year && f.Created.Month == now.Month),
                ["floors"] = s.Floors.Count,
                ["beams"] = await context.JwBeamDatas.AsNoTracking().LongCountAsync().ConfigureAwait(false),
            };
        }

        // ───────── 検証データ ─────────

        public static string FormatTime(string iso) =>
            DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
                ? t.ToLocalTime().ToString("yyyy/MM/dd HH:mm") : iso;

        public static string Describe(AppDataPaths.VerifyInfo info) => $"{info.Source}（{FormatTime(info.CapturedAt)} 取得）";

        private static Task<bool> ConfirmPushAsync(PushOffer offer)
        {
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ui!.Post(_ =>
            {
                try
                {
                    answer.SetResult(Ask(
                        "サーバーから検証用のデータが送られてきました。\n\n" +
                        $"取得元：{offer.SourceName}（{offer.SourceMachineId}）\n取得日時：{FormatTime(offer.CapturedAt)}\nサイズ：{offer.Size / 1048576.0:0.0} MB\n\n" +
                        "受け取りますか？（検証用の別の場所に保存します。この PC の通常のデータは変わりません）"));
                }
                catch (Exception ex) { answer.TrySetException(ex); }
            }, null);
            return answer.Task;
        }

        private static async Task ImportPushAsync(PushOffer offer, string zip)
        {
            var info = await Task.Run(() => SupportPackage.Import(zip, $"{offer.SourceName} / {offer.SourceMachineId}")).ConfigureAwait(false);
            JwLogging.AppLog.Info("Verify data imported: {Dir}", info.Directory);
            // 確認の答えを待たずに「取り込み済み」を報告できるよう、ここでは待たない
            _ui!.Post(_ =>
            {
                if (Ask($"検証用のデータを取り込みました。\n{Describe(info)}\n\n" +
                        "今すぐ再起動して検証モードに切り替えますか？\n（保存していない作業は失われます。後で「設定」→「メンテナンス」からも切り替えられます）"))
                    Restart(info);
            }, null);
        }

        private static bool Ask(string text) =>
            MessageBox.Show(Form.ActiveForm, text, "検証データ", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        /// <summary>使うデータを切り替えて再起動する。null = 通常のデータに戻す。</summary>
        public static void Restart(AppDataPaths.VerifyInfo? info)
        {
            try { AppDataPaths.SetNextStart(info); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                UiMsg.ShowError("切り替えられませんでした：" + ex.Message);
                return;
            }
            JwLogging.AppLog.Info("Switch data: {Target}", info?.Directory ?? "normal");
            Application.Restart();
        }
    }
}
