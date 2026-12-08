namespace JwLicense
{
    /// <summary>
    /// 2026年12月8日 利用確認の窓口（プログラム全体で 1 つ）。
    /// 起動時に Configure → CheckAsync。許可されたら StartBackgroundRefresh で定期的に再確認する。
    /// 機能ごとの可否は Has(Features.xxx)。確認が済んでいない・許可されていないときは false。
    /// </summary>
    public static class LicenseManager
    {
        private static readonly object Gate = new();
        private static LicenseClient? _client;
        private static LicenseResult? _current;
        private static Timer? _timer;
        private static int _refreshing;

        /// <summary>再確認の結果、利用できなくなった（停止・承認待ち・期限切れで接続不可）。別スレッドから呼ばれる。</summary>
        public static event Action<LicenseResult>? Blocked;

        /// <summary>使える機能・級別が変わった。別スレッドから呼ばれる。</summary>
        public static event Action? Changed;

        public static LicenseResult? Current
        {
            get { lock (Gate) return _current; }
        }

        public static string MachineCode => _client?.MachineCode ?? MachineId.Get();

        public static void Configure(LicenseOptions options)
        {
            lock (Gate)
            {
                _client = new LicenseClient(options);
                _current = null;
            }
        }

        public static async Task<LicenseResult> CheckAsync(CancellationToken ct = default)
        {
            var client = _client ?? throw new InvalidOperationException("LicenseManager.Configure を先に呼んでください。");
            var result = await client.CheckAsync(ct).ConfigureAwait(false);
            lock (Gate) _current = result;
            return result;
        }

        public static bool IsAllowed => Current?.State == LicenseState.Allowed;

        public static bool Has(string feature)
        {
            var c = Current;
            return c != null && c.State == LicenseState.Allowed && c.Payload != null
                && Array.IndexOf(c.Payload.Features, feature) >= 0;
        }

        /// <summary>定期的な再確認を始める（間隔はサーバーが指定。既に始めていれば何もしない）。</summary>
        public static void StartBackgroundRefresh()
        {
            lock (Gate)
            {
                if (_timer != null) return;
                _timer = new Timer(_ => _ = RefreshAsync(), null, NextInterval(), Timeout.InfiniteTimeSpan);
            }
        }

        public static void StopBackgroundRefresh()
        {
            lock (Gate)
            {
                _timer?.Dispose();
                _timer = null;
            }
        }

        private static TimeSpan NextInterval()
        {
            int minutes = Current?.Payload?.RefreshMinutes ?? 0;
            if (minutes <= 0) minutes = 60;
            return TimeSpan.FromMinutes(Math.Clamp(minutes, 1, 24 * 60));
        }

        private static async Task RefreshAsync()
        {
            if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
            try
            {
                var before = Current;
                var after = await CheckAsync().ConfigureAwait(false);
                if (after.State != LicenseState.Allowed)
                {
                    StopBackgroundRefresh();
                    Blocked?.Invoke(after);
                    return;
                }
                if (!SameRights(before?.Payload, after.Payload)) Changed?.Invoke();
            }
            catch (Exception)
            {
                // 次の回でやり直す
            }
            finally
            {
                Interlocked.Exchange(ref _refreshing, 0);
                lock (Gate) _timer?.Change(NextInterval(), Timeout.InfiniteTimeSpan);
            }
        }

        private static bool SameRights(LicensePayload? a, LicensePayload? b)
        {
            if (a == null || b == null) return a == b;
            return a.Level == b.Level && a.Features.OrderBy(x => x).SequenceEqual(b.Features.OrderBy(x => x));
        }
    }
}
