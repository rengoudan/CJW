using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace JwLicense
{
    public enum LicenseState
    {
        /// <summary>利用できる。</summary>
        Allowed,
        /// <summary>サーバー側で利用停止にされた。</summary>
        Revoked,
        /// <summary>登録済みで、承認待ち。</summary>
        Pending,
        /// <summary>サーバーに接続できず、有効な確認結果も手元に無い（初回・期限切れ）。</summary>
        Unreachable,
    }

    public sealed class LicenseResult
    {
        public LicenseState State { get; init; }
        public LicensePayload? Payload { get; init; }
        /// <summary>true = 今サーバーに確認した結果。false = 前回の確認結果（オフライン）。</summary>
        public bool Online { get; init; }
        /// <summary>ログ用の説明（利用者には見せない）。</summary>
        public string Detail { get; init; } = "";
    }

    public sealed class LicenseOptions
    {
        public string ServerUrl { get; set; } = "";
        /// <summary>サーバーの署名を確認する公開鍵（SubjectPublicKeyInfo の Base64）。</summary>
        public string PublicKey { get; set; } = "";
        public string CacheFile { get; set; } = "";
        public string AppVersion { get; set; } = "";
        public TimeSpan HttpTimeout { get; set; } = TimeSpan.FromSeconds(10);
        public Func<string> MachineIdProvider { get; set; } = MachineId.Get;
        public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;
        /// <summary>テスト用（null なら通常の HttpClient）。</summary>
        public HttpMessageHandler? HttpHandler { get; set; }
    }

    /// <summary>
    /// 2026年12月8日 サーバーへの利用確認と、確認結果の保存。
    /// ・オンライン：機器コードを送り、署名付きの結果を受け取って保存する。結果（許可・停止・承認待ち）はそのまま従う。
    /// ・オフライン：保存してある前回の結果を、有効期限まで使う。期限切れ・初回は「接続できない」。
    /// サーバーの応答は署名を確認するので、偽のサーバーに向けても「許可」にはならない。
    /// </summary>
    public sealed class LicenseClient
    {
        /// <summary>PC の時計のずれとして許す幅。</summary>
        private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(10);
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RGBJW.License.v1");

        private readonly LicenseOptions _o;
        private readonly HttpClient _http;

        public LicenseClient(LicenseOptions options)
        {
            _o = options;
            _http = options.HttpHandler != null ? new HttpClient(options.HttpHandler, false) : new HttpClient();
            _http.Timeout = options.HttpTimeout;
        }

        public string MachineCode => _o.MachineIdProvider();

        public async Task<LicenseResult> CheckAsync(CancellationToken ct = default)
        {
            string machineId = _o.MachineIdProvider();
            string onlineError;
            try
            {
                string token = await RequestTokenAsync(machineId, ct).ConfigureAwait(false);
                var payload = LicenseToken.Verify(token, _o.PublicKey);
                if (payload != null && payload.MachineId == machineId)
                {
                    // 今サーバーが答えた内容なので、PC の時計に関係なく従う
                    SaveCache(new CacheData { Token = token, LastSeen = _o.Now().ToUnixTimeSeconds() });
                    return new LicenseResult { State = ToState(payload.Status), Payload = payload, Online = true, Detail = "online " + payload.Status };
                }
                onlineError = payload == null ? "server response has no valid signature" : "server response is for another machine";
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or NotSupportedException)
            {
                if (ct.IsCancellationRequested) throw;
                onlineError = ex.GetType().Name + ": " + ex.Message;
            }

            return FromCache(machineId, onlineError);
        }

        private async Task<string> RequestTokenAsync(string machineId, CancellationToken ct)
        {
            var request = new
            {
                machineId,
                machineName = Environment.MachineName,
                userName = Environment.UserName,
                appVersion = _o.AppVersion,
                os = Environment.OSVersion.VersionString,
            };
            string url = _o.ServerUrl.TrimEnd('/') + "/api/checkin";
            using var response = await _http.PostAsJsonAsync(url, request, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<CheckinResponse>(cancellationToken: ct).ConfigureAwait(false);
            return body?.token ?? throw new InvalidOperationException("empty response");
        }

        private LicenseResult FromCache(string machineId, string onlineError)
        {
            LicenseResult Unreachable(string why) => new()
            {
                State = LicenseState.Unreachable,
                Detail = $"{onlineError}; cache: {why}",
            };

            var cache = LoadCache();
            if (cache == null) return Unreachable("none");
            var payload = LicenseToken.Verify(cache.Token, _o.PublicKey);
            if (payload == null) return Unreachable("invalid signature");
            if (payload.MachineId != machineId) return Unreachable("other machine");

            // 停止・承認待ちは期限に関係なく、サーバーに確認できるまでそのまま
            if (payload.Status != LicenseToken.StatusAllowed)
                return new LicenseResult { State = ToState(payload.Status), Payload = payload, Detail = $"{onlineError}; cache: {payload.Status}" };

            var now = _o.Now();
            if (now > payload.ExpiresAtTime) return Unreachable("expired " + payload.ExpiresAtTime.ToString("u"));
            if (now < payload.IssuedAtTime - ClockTolerance) return Unreachable("clock is before issue time");
            if (now.ToUnixTimeSeconds() < cache.LastSeen - (long)ClockTolerance.TotalSeconds) return Unreachable("clock moved back");

            cache.LastSeen = now.ToUnixTimeSeconds();
            SaveCache(cache);
            return new LicenseResult { State = LicenseState.Allowed, Payload = payload, Detail = $"{onlineError}; cache: allowed until {payload.ExpiresAtTime:u}" };
        }

        private static LicenseState ToState(string status) => status switch
        {
            LicenseToken.StatusAllowed => LicenseState.Allowed,
            LicenseToken.StatusPending => LicenseState.Pending,
            _ => LicenseState.Revoked, // 知らない状態は許可しない
        };

        // ───────── 保存（DPAPI。利用者ごと） ─────────

        private sealed class CacheData
        {
            public string Token { get; set; } = "";
            /// <summary>最後に利用を確認できた時刻（UNIX 秒）。時計を戻したことの検出に使う。</summary>
            public long LastSeen { get; set; }
        }

        private sealed class CheckinResponse
        {
            public string? token { get; set; }
        }

        private CacheData? LoadCache()
        {
            try
            {
                if (!File.Exists(_o.CacheFile)) return null;
                byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(_o.CacheFile), Entropy, DataProtectionScope.CurrentUser);
                return JsonSerializer.Deserialize<CacheData>(data);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
            {
                return null;
            }
        }

        private void SaveCache(CacheData cache)
        {
            try
            {
                string? dir = Path.GetDirectoryName(_o.CacheFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                byte[] data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(cache), Entropy, DataProtectionScope.CurrentUser);
                string temp = _o.CacheFile + ".tmp";
                File.WriteAllBytes(temp, data);
                File.Move(temp, _o.CacheFile, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                // 保存できなくても今回の結果は使える（次回オフラインのときに使えないだけ）
            }
        }
    }
}
