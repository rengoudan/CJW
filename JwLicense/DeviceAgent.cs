using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using JwLogging;

namespace JwLicense
{
    /// <summary>服务器推送给这台设备的业务数据。</summary>
    public sealed record PushOffer(string Id, long Size, string Sha256, string CapturedAt, string SourceMachineId, string SourceName);

    public sealed class DeviceAgentOptions
    {
        public string ServerUrl { get; set; } = "";
        public Func<string> MachineIdProvider { get; set; } = MachineId.Get;
        public string AppVersion { get; set; } = "";
        /// <summary>本地记录（每次运行一个文件）和临时数据包的文件夹。</summary>
        public string StateDirectory { get; set; } = "";
        /// <summary>检证模式中（不上报汇总，也不允许抓取）。</summary>
        public bool VerifyMode { get; set; }
        /// <summary>间隔（测试用；null = 按服务器指定，默认 60 秒）。</summary>
        public TimeSpan? Interval { get; set; }
        /// <summary>超过这个时间没有心跳才算中断（与服务器的在线判定一致）。</summary>
        public TimeSpan GapThreshold { get; set; } = TimeSpan.FromMinutes(3);

        public Func<bool> AllowCapture { get; set; } = () => false;
        /// <summary>数据库的说明（local、sqlserver:…）。空 = 数据库还没准备好，这期间不处理抓取和推送。</summary>
        public Func<string> Database { get; set; } = () => "";
        public Func<Task<Dictionary<string, long>?>>? Summary { get; set; }
        /// <summary>(是否带图纸, 输出的 zip 路径)。</summary>
        public Func<bool, string, Task>? BuildPackage { get; set; }
        public Func<PushOffer, Task<bool>>? ConfirmPush { get; set; }
        /// <summary>(推送信息, 已校验的 zip 路径)。失败时抛异常，消息会显示在管理页面。</summary>
        public Func<PushOffer, string, Task>? ImportPush { get; set; }
    }

    /// <summary>
    /// 2026年12月19日 设备在线记录，以及业务数据的抓取・推送。
    /// ・运行中每分钟向服务器发一次心跳，正常退出时再通知一次。断网・服务器停止时只是发不出去，不影响使用，不弹窗。
    /// ・启动・退出・断网时段同时记在本地（一次运行一个文件），联网后或下次启动时补报。
    /// ・服务器连不到客户端：抓取请求和推送都由心跳的应答带回来，在后台处理。
    /// 失败只写 Debug 日志（写 Error 会产生一条异常上报）。
    /// </summary>
    public sealed class DeviceAgent
    {
        private const int ChunkSize = 4 * 1024 * 1024;
        private const int MaxHistoryFiles = 200;
        private static readonly TimeSpan SummaryInterval = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(1);

        private readonly DeviceAgentOptions _o;
        private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
        private readonly CancellationTokenSource _stop = new();
        private readonly SemaphoreSlim _wake = new(0, 1);
        private readonly object _gate = new();
        private readonly Journal _journal;
        private readonly string _journalFile;
        private readonly string _url;

        private int _started, _stopped, _capturing, _pushing;
        private long _lastTick;
        private DateTimeOffset _lastTickTime;
        private TimeSpan _interval = TimeSpan.FromSeconds(60);
        private Dictionary<string, long>? _sentSummary, _pendingSummary;
        private long _summaryAt = long.MinValue;
        private readonly HashSet<string> _acceptedPushes = new();
        private readonly Dictionary<string, (string Status, string Error)> _finishedPushes = new();

        public DeviceAgent(DeviceAgentOptions options)
        {
            _o = options;
            _url = options.ServerUrl.TrimEnd('/');
            var now = DateTimeOffset.UtcNow;
            using var self = Process.GetCurrentProcess();
            _journal = new Journal
            {
                SessionId = Guid.NewGuid().ToString("N"), StartedAt = now, LastAlive = now, AppVersion = options.AppVersion,
                ProcessId = self.Id, ProcessStart = self.StartTime.ToUniversalTime().Ticks,
            };
            _journalFile = Path.Combine(options.StateDirectory, "session-" + _journal.SessionId + ".json");
            if (options.Interval is { } i) _interval = i;
        }

        public string SessionId => _journal.SessionId;

        public void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) == 1) return;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            _ = Task.Run(LoopAsync);
        }

        private void OnNetworkChanged(object? sender, NetworkAvailabilityEventArgs e) { if (e.IsAvailable) Wake(); }
        private void OnProcessExit(object? sender, EventArgs e) => Stop();

        /// <summary>马上发一次心跳（数据库准备好・设置改变时）。</summary>
        public void Wake()
        {
            try { _wake.Release(); } catch (SemaphoreFullException) { /* 已经在等着了 */ }
        }

        /// <summary>正常退出：记下退出时间，尽量通知服务器（最多等 1 秒；没通知到的下次启动补报）。</summary>
        public void Stop()
        {
            if (Volatile.Read(ref _started) == 0 || Interlocked.Exchange(ref _stopped, 1) == 1) return;
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
            _stop.Cancel();
            bool offline;
            lock (_gate)
            {
                _journal.LastAlive = DateTimeOffset.UtcNow;
                _journal.Exited = true;
                offline = _journal.OfflineSince != null;
            }
            SaveJournal();
            if (offline) return;
            try
            {
                var send = Task.Run(async () =>
                {
                    using var cts = new CancellationTokenSource(ExitTimeout);
                    return await SendHeartbeatAsync(closing: true, cts.Token).ConfigureAwait(false) != null;
                });
                if (send.Wait(ExitTimeout) && send.Result) File.Delete(_journalFile);
            }
            catch (Exception ex)
            {
                AppLog.Debug("Exit notification failed: {Error}", ex.GetBaseException().Message);
            }
        }

        private async Task LoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try { await TickAsync().ConfigureAwait(false); }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
                catch (Exception ex) { AppLog.Debug("Heartbeat failed: {Error}", ex.Message); }
                try { await _wake.WaitAsync(_interval, _stop.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }

        private async Task TickAsync()
        {
            var now = DateTimeOffset.UtcNow;
            long tick = Environment.TickCount64;
            lock (_gate)
            {
                // 定时器晚了很多 = 电脑睡眠过（TickCount64 睡眠期间也在走，不受改系统时间影响）
                if (_lastTick != 0 && tick - _lastTick > (_interval + _o.GapThreshold).TotalMilliseconds)
                {
                    if (_journal.OfflineSince is { } since && _lastTickTime - since > _o.GapThreshold)
                        _journal.Gaps.Add(new Gap { From = since, To = _lastTickTime, Kind = "offline" });
                    _journal.OfflineSince = null;
                    _journal.Gaps.Add(new Gap { From = _lastTickTime, To = now, Kind = "sleep" });
                    _journal.LastOk = now;
                }
                _lastTick = tick;
                _lastTickTime = now;
                _journal.LastAlive = now;
            }
            SaveJournal();

            HeartbeatResponse? response = null;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                cts.CancelAfter(TimeSpan.FromSeconds(15));
                response = await SendHeartbeatAsync(closing: false, cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
            {
                _stop.Token.ThrowIfCancellationRequested();
                AppLog.Debug("Heartbeat failed: {Error}", ex.Message);
            }
            if (response == null)
            {
                lock (_gate) _journal.OfflineSince ??= _journal.LastOk ?? _journal.StartedAt;
                SaveJournal();
                return;
            }
            SaveJournal();
            if (_o.Interval == null) _interval = TimeSpan.FromSeconds(Math.Clamp(response.IntervalSeconds, 10, 120));
            if (_o.Database().Length == 0) return; // 数据库准备好之后的心跳再处理
            if (response.Capture != null) HandleCapture(response.Capture);
            if (response.Push != null) HandlePush(response.Push);
        }

        /// <returns>null = 服务器没有正常应答。</returns>
        private async Task<HeartbeatResponse?> SendHeartbeatAsync(bool closing, CancellationToken ct)
        {
            var now = DateTimeOffset.UtcNow;
            List<Gap> gaps;
            int savedGaps;
            lock (_gate)
            {
                gaps = _journal.Gaps.ToList();
                savedGaps = gaps.Count;
                if (_journal.OfflineSince is { } since && now - since > _o.GapThreshold)
                    gaps.Add(new Gap { From = since, To = now, Kind = "offline" });
            }
            string database = _o.Database();
            var history = closing ? new List<(string File, Journal Data)>() : LoadHistory();
            var summary = closing || _o.VerifyMode || database.Length == 0 ? null : await GetSummaryAsync().ConfigureAwait(false);

            var body = new
            {
                machineId = _o.MachineIdProvider(),
                machineName = Environment.MachineName,
                userName = Environment.UserName,
                appVersion = _o.AppVersion,
                os = Environment.OSVersion.VersionString,
                sessionId = _journal.SessionId,
                clientNow = now,
                startedAt = _journal.StartedAt,
                closing,
                allowCapture = _o.AllowCapture(),
                verifyMode = _o.VerifyMode,
                database,
                gaps,
                history = history.Select(h => new
                {
                    sessionId = h.Data.SessionId,
                    startedAt = h.Data.StartedAt,
                    endedAt = h.Data.LastAlive,
                    reason = h.Data.Exited ? "exit" : "crash",
                    appVersion = h.Data.AppVersion,
                    gaps = h.Data.OfflineSince is { } since && since < h.Data.LastAlive
                        ? h.Data.Gaps.Append(new Gap { From = since, To = h.Data.LastAlive, Kind = "offline" }).ToList()
                        : h.Data.Gaps,
                }).ToList(),
                summary,
            };
            using var response = await _http.PostAsJsonAsync(_url + "/api/heartbeat", body, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                AppLog.Debug("Heartbeat failed: HTTP {Status}", (int)response.StatusCode);
                return null;
            }
            var result = await response.Content.ReadFromJsonAsync<HeartbeatResponse>(cancellationToken: ct).ConfigureAwait(false);
            if (result == null) return null;

            lock (_gate)
            {
                _journal.Gaps.RemoveRange(0, Math.Min(savedGaps, _journal.Gaps.Count));
                _journal.OfflineSince = null;
                _journal.LastOk = now;
            }
            if (summary != null) { _sentSummary = summary; _pendingSummary = null; }
            var accepted = new HashSet<string>(result.Accepted ?? Array.Empty<string>());
            foreach (var h in history.Where(h => accepted.Contains(h.Data.SessionId))) TryDelete(h.File);
            return result;
        }

        /// <summary>汇总数字：有变化才上报，最多每 30 分钟算一次。</summary>
        private async Task<Dictionary<string, long>?> GetSummaryAsync()
        {
            long tick = Environment.TickCount64;
            if (_o.Summary == null) return null;
            if (_summaryAt != long.MinValue && tick - _summaryAt < SummaryInterval.TotalMilliseconds) return _pendingSummary; // 上次没发出去的
            _summaryAt = tick;
            try
            {
                var s = await _o.Summary().ConfigureAwait(false);
                if (s == null || (_sentSummary != null && s.Count == _sentSummary.Count && s.All(kv => _sentSummary.TryGetValue(kv.Key, out long v) && v == kv.Value)))
                    return null;
                return _pendingSummary = s;
            }
            catch (Exception ex)
            {
                AppLog.Debug("Business summary failed: {Error}", ex.Message);
                return null;
            }
        }

        // ───────── 本地记录 ─────────

        private void SaveJournal()
        {
            try
            {
                string json;
                lock (_gate) json = JsonSerializer.Serialize(_journal);
                Directory.CreateDirectory(_o.StateDirectory);
                string temp = _journalFile + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, _journalFile, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Debug("Session journal save failed: {Error}", ex.Message);
            }
        }

        /// <summary>以前的运行中还没补报的记录（别的正在运行的程序的除外）。</summary>
        private List<(string File, Journal Data)> LoadHistory()
        {
            var list = new List<(string, Journal)>();
            try
            {
                if (!Directory.Exists(_o.StateDirectory)) return list;
                var files = new DirectoryInfo(_o.StateDirectory).GetFiles("session-*.json").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
                foreach (var old in files.Skip(MaxHistoryFiles)) TryDelete(old.FullName);
                foreach (var f in files.Take(MaxHistoryFiles))
                {
                    if (f.FullName.Equals(Path.GetFullPath(_journalFile), StringComparison.OrdinalIgnoreCase)) continue;
                    Journal? j = null;
                    try { j = JsonSerializer.Deserialize<Journal>(File.ReadAllText(f.FullName)); }
                    catch (JsonException) { }
                    if (j == null) { TryDelete(f.FullName); continue; }
                    if (!j.Exited && IsRunning(j)) continue;
                    list.Add((f.FullName, j));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Debug("Session history load failed: {Error}", ex.Message);
            }
            return list;
        }

        private static bool IsRunning(Journal j)
        {
            try
            {
                using var p = Process.GetProcessById(j.ProcessId);
                return p.StartTime.ToUniversalTime().Ticks == j.ProcessStart;
            }
            catch (ArgumentException) { return false; }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
        }

        private static void TryDelete(string file)
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 下次再删 */ }
        }

        // ───────── 抓取 ─────────

        private void HandleCapture(CaptureInfo info)
        {
            if (info.Id == null || Interlocked.Exchange(ref _capturing, 1) == 1) return;
            _ = Task.Run(async () =>
            {
                try { await CaptureAsync(info.Id, info.IncludeDrawings).ConfigureAwait(false); }
                catch (Exception ex) { AppLog.Debug("Snapshot upload failed: {Error}", ex.Message); } // 下次心跳再继续
                finally { Interlocked.Exchange(ref _capturing, 0); }
            });
        }

        private async Task CaptureAsync(string id, bool includeDrawings)
        {
            if (!Guid.TryParseExact(id, "N", out _)) return;
            async Task Fail(string error) =>
                await PostStatusAsync($"/api/snapshots/{id}/fail", new { machineId = _o.MachineIdProvider(), error }).ConfigureAwait(false);

            if (!_o.AllowCapture() || _o.VerifyMode || _o.BuildPackage == null)
            {
                await Fail("客户端没有允许获取数据").ConfigureAwait(false);
                return;
            }
            string zip = Path.Combine(_o.StateDirectory, $"capture-{id}.zip");
            foreach (var old in Directory.GetFiles(_o.StateDirectory, "capture-*"))
                if (!old.Equals(zip, StringComparison.OrdinalIgnoreCase)) TryDelete(old); // 已取消的
            if (!File.Exists(zip))
            {
                string temp = zip + ".tmp";
                try
                {
                    await _o.BuildPackage(includeDrawings, temp).ConfigureAwait(false);
                    File.Move(temp, zip, overwrite: true);
                }
                catch (Exception ex)
                {
                    AppLog.Warn(ex, "Snapshot build failed");
                    TryDelete(temp);
                    await Fail("打包失败：" + ex.Message).ConfigureAwait(false);
                    return;
                }
            }

            await using var file = File.OpenRead(zip);
            string sha = Convert.ToHexString(await SHA256.HashDataAsync(file, _stop.Token).ConfigureAwait(false));
            var buffer = new byte[ChunkSize];
            long offset = 0;
            bool finished = false;
            while (!finished)
            {
                if (!_o.AllowCapture()) { await Fail("客户端取消了获取数据的许可").ConfigureAwait(false); break; }
                file.Position = offset;
                int n = await file.ReadAtLeastAsync(buffer, ChunkSize, throwOnEndOfStream: false, _stop.Token).ConfigureAwait(false);
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    $"{_url}/api/snapshots/{id}/data?offset={offset}&total={file.Length}&sha256={sha}")
                { Content = new ByteArrayContent(buffer, 0, n) };
                request.Headers.Add("X-Machine-Id", _o.MachineIdProvider());
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                cts.CancelAfter(TimeSpan.FromMinutes(5));
                using var response = await _http.SendAsync(request, cts.Token).ConfigureAwait(false);
                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
                {
                    // 已取消，或服务器不收：不再重传
                    AppLog.Debug("Snapshot rejected: HTTP {Status}", (int)response.StatusCode);
                    break;
                }
                response.EnsureSuccessStatusCode();
                var r = await response.Content.ReadFromJsonAsync<ChunkResponse>(cancellationToken: cts.Token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("empty response");
                finished = r.Done;
                offset = Math.Clamp(r.Received, 0, file.Length);
            }
            if (finished) AppLog.Info("Business data snapshot uploaded: {Size} bytes", file.Length);
            file.Close();
            TryDelete(zip);
        }

        // ───────── 推送 ─────────

        private void HandlePush(PushOffer offer)
        {
            if (_o.ConfirmPush == null || _o.ImportPush == null || !Guid.TryParseExact(offer.Id, "N", out _)) return;
            if (Interlocked.Exchange(ref _pushing, 1) == 1) return;
            _ = Task.Run(async () =>
            {
                try { await PushAsync(offer).ConfigureAwait(false); }
                catch (Exception ex) { AppLog.Debug("Push download failed: {Error}", ex.Message); } // 下次心跳再继续
                finally { Interlocked.Exchange(ref _pushing, 0); }
            });
        }

        private async Task PushAsync(PushOffer offer)
        {
            if (!_finishedPushes.TryGetValue(offer.Id, out var result))
            {
                if (!_acceptedPushes.Contains(offer.Id))
                {
                    if (await _o.ConfirmPush!(offer).ConfigureAwait(false)) _acceptedPushes.Add(offer.Id);
                    else result = ("declined", "");
                }
                if (_acceptedPushes.Contains(offer.Id))
                {
                    string part = Path.Combine(_o.StateDirectory, $"push-{offer.Id}.zip");
                    if (!await DownloadAsync(offer, part).ConfigureAwait(false)) { TryDelete(part); return; } // 已取消
                    try
                    {
                        await _o.ImportPush!(offer, part).ConfigureAwait(false);
                        result = ("imported", "");
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn(ex, "Verify data import failed");
                        result = ("failed", ex.Message);
                    }
                    TryDelete(part);
                }
                _finishedPushes[offer.Id] = result;
            }
            await PostStatusAsync($"/api/pushes/{offer.Id}/status",
                new { machineId = _o.MachineIdProvider(), status = result.Status, error = result.Error }).ConfigureAwait(false);
        }

        /// <summary>下载并校验，断了从已收到的位置继续。false = 推送已取消。</summary>
        private async Task<bool> DownloadAsync(PushOffer offer, string part)
        {
            Directory.CreateDirectory(_o.StateDirectory);
            for (int attempt = 0; ; attempt++)
            {
                long have = File.Exists(part) ? new FileInfo(part).Length : 0;
                if (have > offer.Size) { File.Delete(part); have = 0; }
                if (have < offer.Size)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, $"{_url}/api/pushes/{offer.Id}/file");
                    request.Headers.Add("X-Machine-Id", _o.MachineIdProvider());
                    if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    cts.CancelAfter(TimeSpan.FromMinutes(1));
                    using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.NotFound) return false;
                    response.EnsureSuccessStatusCode();
                    bool append = response.StatusCode == HttpStatusCode.PartialContent;
                    await using var target = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write);
                    await using var source = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
                    var buffer = new byte[81920];
                    int n;
                    while ((n = await source.ReadAsync(buffer, cts.Token).ConfigureAwait(false)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, n), cts.Token).ConfigureAwait(false);
                        cts.CancelAfter(TimeSpan.FromMinutes(1)); // 一直有数据就不超时
                    }
                }
                await using (var f = File.OpenRead(part))
                    if (f.Length == offer.Size
                        && Convert.ToHexString(await SHA256.HashDataAsync(f, _stop.Token).ConfigureAwait(false)).Equals(offer.Sha256, StringComparison.OrdinalIgnoreCase))
                        return true;
                File.Delete(part);
                if (attempt >= 1) throw new InvalidOperationException("checksum mismatch");
            }
        }

        private async Task PostStatusAsync(string path, object body)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var response = await _http.PostAsJsonAsync(_url + path, body, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) AppLog.Debug("{Path}: HTTP {Status}", path, (int)response.StatusCode);
        }

        // ───────── 数据 ─────────

        private sealed class Journal
        {
            public string SessionId { get; set; } = "";
            public int ProcessId { get; set; }
            public long ProcessStart { get; set; }
            public string AppVersion { get; set; } = "";
            public DateTimeOffset StartedAt { get; set; }
            public DateTimeOffset LastAlive { get; set; }
            public DateTimeOffset? LastOk { get; set; }
            /// <summary>从什么时候开始连不上服务器（null = 正常）。</summary>
            public DateTimeOffset? OfflineSince { get; set; }
            public bool Exited { get; set; }
            public List<Gap> Gaps { get; set; } = new();
        }

        private sealed class Gap
        {
            public DateTimeOffset From { get; set; }
            public DateTimeOffset To { get; set; }
            public string Kind { get; set; } = "";
        }

        private sealed class HeartbeatResponse
        {
            public string[]? Accepted { get; set; }
            public int IntervalSeconds { get; set; } = 60;
            public CaptureInfo? Capture { get; set; }
            public PushOffer? Push { get; set; }
        }

        private sealed class CaptureInfo
        {
            public string? Id { get; set; }
            public bool IncludeDrawings { get; set; }
        }

        private sealed class ChunkResponse
        {
            public long Received { get; set; }
            public bool Done { get; set; }
        }
    }
}
