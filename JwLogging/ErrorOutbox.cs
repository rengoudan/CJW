using System.Text.Json;
using System.Text.Json.Serialization;
using Serilog.Core;
using Serilog.Events;

namespace JwLogging
{
    /// <summary>
    /// 2026年12月13日 异常上报的待发队列。
    /// Error / Fatal 级别且带异常的日志，除了写本地日志文件，还在 %LocalAppData%\RGBJW\error-outbox\ 下存一个 JSON 文件（一条异常一个文件），
    /// 由 JwLicense.ErrorUploader 在联网时上传到 JwLicenseServer，上传成功后删除。断网时文件留着，下次（包括下次启动）再传。
    /// 这里只做本地文件操作，不联网，任何失败都不往外抛（不能因为上报而让程序出错）。
    /// </summary>
    public static class ErrorOutbox
    {
        public static string Dir { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RGBJW", "error-outbox");

        public const int MaxFiles = 500;
        public const long MaxBytes = 10 * 1024 * 1024;
        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
        /// <summary>同一个异常在这个时间内重复发生时只记一条（累加次数）。</summary>
        public static readonly TimeSpan DedupWindow = TimeSpan.FromMinutes(1);
        private const int MaxStackChars = 32 * 1024;

        private static readonly object Gate = new();
        private static readonly Dictionary<string, (string Path, DateTime Last)> Recent = new();
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        private static readonly string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        /// <summary>程序版本（x.y.z）。AppLog.Init 时设置。</summary>
        public static string AppVersion { get; set; } = "";

        /// <summary>有新的异常存进队列（在出错的线程上调用，处理要快、不能抛异常）。</summary>
        public static event Action? Enqueued;

        public sealed class Item
        {
            public string Id { get; set; } = "";
            public string Time { get; set; } = "";
            public string Level { get; set; } = "";
            public string Type { get; set; } = "";
            public string Message { get; set; } = "";
            public string Context { get; set; } = "";
            public string Stack { get; set; } = "";
            public int Count { get; set; } = 1;
            public string AppVersion { get; set; } = "";
        }

        /// <summary>把一个异常存进队列。</summary>
        public static void Enqueue(Exception ex, string level, string context)
        {
            try
            {
                var inner = Innermost(ex);
                string type = ex.GetType().FullName ?? ex.GetType().Name;
                string stack = Mask(ex.ToString());
                if (stack.Length > MaxStackChars) stack = stack[..MaxStackChars];
                // 归类键：类型 + 最内层异常的出错位置（Message 里常有文件名・数值，不用于判断重复）
                string key = type + "|" + inner.GetType().FullName + "|" + inner.TargetSite + "|" + FirstFrame(inner);

                lock (Gate)
                {
                    Directory.CreateDirectory(Dir);
                    var now = DateTime.UtcNow;
                    if (Recent.TryGetValue(key, out var recent) && now - recent.Last < DedupWindow && TryIncrement(recent.Path))
                    {
                        Recent[key] = (recent.Path, now);
                    }
                    else
                    {
                        var item = new Item
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Time = DateTimeOffset.UtcNow.ToString("o"),
                            Level = level,
                            Type = type,
                            Message = Mask(Cut(ex.Message, 4000)),
                            Context = Mask(Cut(context, 2000)),
                            Stack = stack,
                            AppVersion = AppVersion,
                        };
                        string path = Path.Combine(Dir, $"{now:yyyyMMddHHmmssfff}-{item.Id}.json");
                        Write(path, item);
                        Recent[key] = (path, now);
                        if (Recent.Count > 200) Recent.Clear();
                        Trim();
                    }
                }
                Enqueued?.Invoke();
            }
            catch
            {
                // 上报失败只影响上报本身
            }
        }

        /// <summary>取出最早的最多 max 条（文件路径 + 内容）。读不了的坏文件直接删除。</summary>
        public static List<(string Path, Item Item)> Peek(int max)
        {
            var list = new List<(string, Item)>();
            lock (Gate)
            {
                if (!Directory.Exists(Dir)) return list;
                foreach (var file in Directory.GetFiles(Dir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
                {
                    if (list.Count >= max) break;
                    try
                    {
                        var item = JsonSerializer.Deserialize<Item>(File.ReadAllBytes(file), Json);
                        if (item == null || string.IsNullOrEmpty(item.Id)) { TryDelete(file); continue; }
                        list.Add((file, item));
                    }
                    catch (JsonException) { TryDelete(file); }
                    catch (IOException) { /* 正在写入，下次再取 */ }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return list;
        }

        /// <summary>上传成功（或服务器表示不需要再传）后删除。</summary>
        public static void Remove(IEnumerable<string> paths)
        {
            lock (Gate)
            {
                foreach (var p in paths) TryDelete(p);
            }
        }

        public static int Count
        {
            get
            {
                try { return Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.json").Length : 0; }
                catch { return 0; }
            }
        }

        private static bool TryIncrement(string path)
        {
            try
            {
                if (!File.Exists(path)) return false; // 已经上传掉了：重新存一条
                var item = JsonSerializer.Deserialize<Item>(File.ReadAllBytes(path), Json);
                if (item == null) return false;
                item.Count++;
                Write(path, item);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void Write(string path, Item item)
        {
            // 先写临时文件再改名：程序在写的过程中崩溃也不会留下半个文件（*.tmp 不会被上传）
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(item, Json));
            File.Move(temp, path, overwrite: true);
        }

        /// <summary>超过 30 天、超过 500 个或 10 MB 时，从旧的开始删。</summary>
        private static void Trim()
        {
            var files = new DirectoryInfo(Dir).GetFiles("*.json").OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            var expired = DateTime.UtcNow - MaxAge;
            long total = files.Sum(f => f.Length);
            int count = files.Count;
            foreach (var f in files)
            {
                if (f.LastWriteTimeUtc >= expired && count <= MaxFiles && total <= MaxBytes) break;
                TryDelete(f.FullName);
                count--;
                total -= f.Length;
            }
            foreach (var tmp in Directory.GetFiles(Dir, "*.tmp"))
                if (File.GetLastWriteTimeUtc(tmp) < DateTime.UtcNow.AddHours(-1)) TryDelete(tmp);
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { /* 下次再删 */ }
        }

        private static Exception Innermost(Exception ex)
        {
            while (ex.InnerException != null) ex = ex.InnerException;
            return ex;
        }

        private static string FirstFrame(Exception ex)
        {
            string? st = ex.StackTrace;
            if (string.IsNullOrEmpty(st)) return "";
            int nl = st.IndexOf('\n');
            return (nl < 0 ? st : st[..nl]).Trim();
        }

        private static string Cut(string? s, int max)
        {
            s ??= "";
            return s.Length <= max ? s : s[..max];
        }

        /// <summary>把路径里的用户文件夹（含 Windows 用户名）换成 %USERPROFILE%。</summary>
        private static string Mask(string s) =>
            string.IsNullOrEmpty(UserProfile) ? s : s.Replace(UserProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Serilog 的输出：Error 以上且带异常的日志 → ErrorOutbox。</summary>
    internal sealed class ErrorOutboxSink : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Exception == null || logEvent.Level < LogEventLevel.Error) return;
            string context;
            try { context = logEvent.RenderMessage(); } catch { context = logEvent.MessageTemplate.Text; }
            ErrorOutbox.Enqueue(logEvent.Exception, logEvent.Level == LogEventLevel.Fatal ? "Fatal" : "Error", context);
        }
    }
}
