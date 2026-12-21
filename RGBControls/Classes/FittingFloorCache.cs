using JwBeam3D.Building;
using JwData;
using JwServices;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月22日 梁画面の 3D で金物（B・BG）を出すための階データ（BuildingFloor）の使い回し。
    /// 原来每次打开梁画面都要从数据库读整层数据（8 次查询）再转换，3D 要等几秒。
    /// ・読み込みと変換はバックグラウンドで行う（画面を止めない）。
    /// ・同じ階は窓をまたいで使い回す。データが保存されたら（JwDataContext.DataVersion が変わったら）読み直す。
    /// 表示専用。解析結果・CSV・出力には関与しない。
    /// </summary>
    internal static class FittingFloorCache
    {
        private sealed record Entry(long Version, BuildingFloor? Floor);

        private static readonly object Gate = new();
        private static readonly Dictionary<string, Entry> Floors = new();
        private static readonly Dictionary<string, (long Version, Task<BuildingFloor?> Task)> Loading = new();

        /// <summary>読み込み済みで最新なら true（floor は階が見つからなかったとき null）。</summary>
        public static bool TryGet(string subId, out BuildingFloor? floor)
        {
            lock (Gate)
            {
                if (Floors.TryGetValue(subId, out var e) && e.Version == JwDataContext.DataVersion)
                {
                    floor = e.Floor;
                    return true;
                }
            }
            floor = null;
            return false;
        }

        /// <summary>階データを返す（最新の読み込み済みがあればそれ、無ければバックグラウンドで読む。同じ階の読み込みは 1 回にまとめる）。</summary>
        public static Task<BuildingFloor?> GetAsync(string subId)
        {
            if (TryGet(subId, out var cached)) return Task.FromResult(cached);
            lock (Gate)
            {
                long version = JwDataContext.DataVersion; // 読み込み前に取る（読み込み中に保存があれば次回読み直す）
                if (Loading.TryGetValue(subId, out var l) && l.Version == version) return l.Task;
                var task = Task.Run(() => LoadAsync(subId, version));
                Loading[subId] = (version, task);
                return task;
            }
        }

        private static async Task<BuildingFloor?> LoadAsync(string subId, long version)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // 画面と別の DbContext（画面が使う共有 Context はバックグラウンドで同時に使えない）
                using var context = ServiceFactory.GetInstance().CreateContext();
                var service = new JwProjectMainService(context);
                var sub = await service.FindSubData(s => s.Id == subId).ConfigureAwait(false);
                BuildingFloor? floor = null;
                if (sub != null)
                {
                    await service.LoadSubCollectionAsync(sub).ConfigureAwait(false);
                    floor = Building3DMapper.ToFloor(sub, withHoles: false);
                }
                lock (Gate) Floors[subId] = new Entry(version, floor);
                JwLogging.AppLog.Debug("梁の 3D：金物用の階データを読み込み {Floor} {Ms}ms", sub?.FloorName, sw.ElapsedMilliseconds);
                return floor;
            }
            finally
            {
                lock (Gate)
                {
                    if (Loading.TryGetValue(subId, out var l) && l.Version == version) Loading.Remove(subId);
                }
            }
        }
    }
}
