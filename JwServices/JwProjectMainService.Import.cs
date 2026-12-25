using System.Diagnostics;
using JwCore;
using JwShapeCommon;

namespace JwServices
{
    /// <summary>解析結果の保存の段階（表示の順）。</summary>
    public enum ImportStep { Prepare, Beams, Holes, Others, Totals, Settings }

    /// <summary>保存の進み具合。Done／Total はその段階の行数、AllDone／AllTotal は全体の行数。</summary>
    public readonly record struct ImportProgress(ImportStep Step, int Done, int Total, int AllDone, int AllTotal);

    /// <summary>行を書くたびに数え、画面が追いつく間隔（と段階の始め・終わり）でだけ知らせる。</summary>
    internal sealed class ImportReporter
    {
        private const int IntervalMs = 40;
        private readonly IProgress<ImportProgress>? _progress;
        private readonly Dictionary<ImportStep, int> _totals;
        private readonly int _allTotal;
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private ImportStep _step = ImportStep.Prepare;
        private int _done, _allDone;
        private long _last;

        public ImportReporter(JwFileHandle h, IProgress<ImportProgress>? progress)
        {
            _progress = progress;
            _totals = new()
            {
                [ImportStep.Beams] = h._beamdatas.Count + h._jwbvdatas.Count,
                [ImportStep.Holes] = h._holeDatas.Count,
                [ImportStep.Others] = h._beampillarDatas.Count + h._linkPartDatas.Count + h._lianjieDatas.Count
                                      + h._downPillarDatas.Count + h._cuttingDatas.Count + h._addMarkDatas.Count,
            };
            _allTotal = _totals.Values.Sum();
        }

        public void Begin(ImportStep step)
        {
            _step = step;
            _done = 0;
            Report();
        }

        /// <summary>1 行書いた。</summary>
        public void Row(ImportStep step)
        {
            if (step != _step) Begin(step);
            _done++;
            _allDone++;
            if (_done == _totals[step] || _watch.ElapsedMilliseconds - _last >= IntervalMs) Report();
        }

        private void Report()
        {
            _last = _watch.ElapsedMilliseconds;
            _progress?.Report(new ImportProgress(_step, _done, _totals.GetValueOrDefault(_step), _allDone, _allTotal));
        }
    }

    /// <summary>
    /// 2026年12月26日 解析結果の保存をバックグラウンドで行う（画面を止めずに進み具合を出すため）。
    /// 画面が使う DbContext は同時に使えないので、別の DbContext で保存し、終わってから画面側（RefreshAfterImport）を最新にする。
    /// </summary>
    public partial class JwProjectMainService
    {
        /// <summary>
        /// 保存する。同じ名前の階が既にあれば何も保存せず false。失敗したらロールバックして例外（もう一度保存できる）。
        /// 呼ぶ前に fileHandle.CreateData() を済ませておく。
        /// </summary>
        public static Task<bool> SaveParseResultInBackgroundAsync(ServiceFactory factory, JwFileHandle fileHandle, IProgress<ImportProgress>? progress) =>
            Task.Run(async () =>
            {
                using var db = factory.CreateContext();
                var service = new JwProjectMainService(db);
                string floorName = fileHandle._subData!.FloorName ?? "";
                long mainId = fileHandle.ProjectPathModel.MainData.Id;
                if (db.JwProjectSubDatas.Any(s => s.JwProjectMainDataId == mainId && s.FloorName == floorName)) return false;
                await service.SaveNewParseResult(fileHandle, progress).ConfigureAwait(false);
                return true;
            });

        /// <summary>
        /// 別の DbContext で取り込んだ後、画面の DbContext の工事（集計）と階の一覧を最新にする。画面のスレッドで呼ぶ。
        /// SQL Server は一覧を読むたびに最新の値になるので不要。
        /// </summary>
        public void RefreshAfterImport(long mainId, string subId)
        {
            if (IsSqlServer) return;
            var main = context.JwProjectMainDatas.Find(mainId);
            if (main != null) context.Entry(main).Reload();
            context.JwProjectSubDatas.Find(subId); // 追跡に入ると工事の階の一覧（JwProjectSubDatas）にも加わる
        }
    }
}
