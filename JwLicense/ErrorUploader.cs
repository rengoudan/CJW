using System.Net.Http.Json;
using System.Net.NetworkInformation;
using JwLogging;

namespace JwLicense
{
    /// <summary>
    /// 2026年12月13日 把 ErrorOutbox（%LocalAppData%\RGBJW\error-outbox）里的异常上传到 JwLicenseServer（POST /api/errors）。
    /// ・什么时候传：启动后稍等一会儿、有新异常时、每 10 分钟、Windows 通知网络恢复时。
    /// ・传成功的删除；断网・服务器出错时文件留着，间隔 1→2→5→15→30 分钟重试（网络恢复时立刻重试）。
    /// ・全部在后台线程，不弹窗、不影响界面；这里的失败只写 Debug 日志（写 Error 会又产生一条待上传的异常）。
    /// </summary>
    public static class ErrorUploader
    {
        private const int BatchSize = 20;
        private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan IdleInterval = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan[] Backoff =
        {
            TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30),
        };

        private static readonly SemaphoreSlim Signal = new(0, 1);
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
        private static string _url = "";
        private static Func<string> _machineId = MachineId.Get;
        private static int _started;
        private static volatile int _failures;

        /// <summary>开始后台上传（只有第一次调用有效）。</summary>
        public static void Start(string serverUrl, Func<string>? machineIdProvider = null)
        {
            if (Interlocked.Exchange(ref _started, 1) == 1) return;
            _url = serverUrl.TrimEnd('/') + "/api/errors";
            if (machineIdProvider != null) _machineId = machineIdProvider;

            // 新异常：正常联网时马上传；正在退避重试（多半断网）时等下一次重试，不在每次出错时都去连
            ErrorOutbox.Enqueued += () => { if (_failures == 0) Wake(); };
            NetworkChange.NetworkAvailabilityChanged += (_, e) =>
            {
                if (!e.IsAvailable) return;
                _failures = 0;
                Wake();
            };
            _ = Task.Run(LoopAsync);
        }

        private static void Wake()
        {
            try { Signal.Release(); } catch (SemaphoreFullException) { /* 已经在等着传了 */ }
        }

        private static async Task LoopAsync()
        {
            await Task.Delay(StartDelay).ConfigureAwait(false);
            while (true)
            {
                bool ok;
                try { ok = await FlushAsync().ConfigureAwait(false); }
                catch (Exception ex)
                {
                    AppLog.Debug("Error upload failed: {Error}", ex.Message);
                    ok = false;
                }
                _failures = ok ? 0 : Math.Min(_failures + 1, Backoff.Length);
                var wait = _failures == 0 ? IdleInterval : Backoff[_failures - 1];
                await Signal.WaitAsync(wait).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false); // 连续出错时攒一攒再传
            }
        }

        /// <summary>把队列传完。true = 传完了（或本来就是空的），false = 失败，稍后重试。</summary>
        private static async Task<bool> FlushAsync()
        {
            string machineId = "";
            for (int round = 0; round < 50; round++) // 一次最多传 1000 条，剩下的下次
            {
                var batch = ErrorOutbox.Peek(BatchSize);
                if (batch.Count == 0) return true;
                if (machineId.Length == 0) machineId = _machineId();

                var body = new
                {
                    machineId,
                    machineName = Environment.MachineName,
                    userName = Environment.UserName,
                    os = Environment.OSVersion.VersionString,
                    reports = batch.Select(b => b.Item).ToArray(),
                };
                using var response = await Http.PostAsJsonAsync(_url, body).ConfigureAwait(false);
                if ((int)response.StatusCode is 400 or 413)
                {
                    // 服务器不收这批的内容（格式・大小），重传也没用：丢掉，免得一直卡在队首
                    AppLog.Debug("Error upload rejected ({Status}), dropped {Count} reports", (int)response.StatusCode, batch.Count);
                    ErrorOutbox.Remove(batch.Select(b => b.Path));
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                {
                    AppLog.Debug("Error upload failed: HTTP {Status}", (int)response.StatusCode);
                    return false;
                }
                var result = await response.Content.ReadFromJsonAsync<UploadResult>().ConfigureAwait(false);
                var accepted = new HashSet<string>(result?.Accepted ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                var done = batch.Where(b => accepted.Contains(b.Item.Id)).Select(b => b.Path).ToList();
                ErrorOutbox.Remove(done);
                AppLog.Debug("Uploaded {Count} error reports", done.Count);
                if (done.Count == 0) return false; // 服务器一条都没收，别死循环
            }
            return true;
        }

        private sealed class UploadResult
        {
            public string[]? Accepted { get; set; }
        }
    }
}
