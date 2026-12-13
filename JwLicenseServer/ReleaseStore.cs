using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace JwLicenseServer;

/// <summary>
/// 2026年12月13日 安装包的上传・存放・更新清单。
/// 文件放在 DataDir/releases/&lt;版本&gt;/，清单（releases.win.json）每次按数据库动态生成：
/// 只列出该渠道已发布的版本，撤回的版本立刻从清单里消失。
/// </summary>
public sealed class ReleaseStore
{
    private static readonly Regex SafeName = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,150}$", RegexOptions.Compiled);
    private readonly Db _db;

    public ReleaseStore(Db db, string dataDir)
    {
        _db = db;
        Root = Path.Combine(dataDir, "releases");
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    private string Dir(string version) => Path.Combine(Root, version);

    // ───────── 上传 ─────────

    /// <summary>
    /// 保存一次上传（vpk pack 输出目录里本版本的文件）。必须有 1 个 *-full.nupkg；
    /// 可选 *-delta.nupkg、*-Setup.exe、*-Portable.zip。releases.*.json 等清单文件忽略（清单由服务器生成）。
    /// 成功后作为「草稿」登记。
    /// </summary>
    /// <returns>(新版本 id, 错误信息)。</returns>
    public async Task<(long Id, string? Error)> SaveUploadAsync(IFormFileCollection files, string notes, string uploadedBy, CancellationToken ct)
    {
        var wanted = files.Where(f => !IsIgnored(f.FileName)).ToList();
        if (wanted.Count == 0) return (0, "没有收到文件");
        foreach (var f in wanted)
        {
            string name = Path.GetFileName(f.FileName);
            if (!SafeName.IsMatch(name)) return (0, $"文件名不可用：{name}");
            if (Classify(name) == null) return (0, $"不认识的文件：{name}（只接受 *-full.nupkg、*-delta.nupkg、*-Setup.exe、*-Portable.zip）");
        }
        if (wanted.Select(f => Path.GetFileName(f.FileName).ToLowerInvariant()).Distinct().Count() != wanted.Count) return (0, "文件名重复");
        foreach (var type in new[] { "Full", "Delta", "Setup", "Portable" })
        {
            int n = wanted.Count(f => Classify(Path.GetFileName(f.FileName)) == type);
            if (type == "Full" && n != 1) return (0, "必须正好有 1 个 *-full.nupkg");
            if (n > 1) return (0, $"{type} 类型的文件只能有 1 个");
        }

        string temp = Path.Combine(Root, ".upload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var saved = new List<ReleaseFile>();
            foreach (var f in wanted)
            {
                string name = Path.GetFileName(f.FileName);
                string path = Path.Combine(temp, name);
                await using (var output = File.Create(path))
                    await f.CopyToAsync(output, ct);
                saved.Add(await DescribeAsync(path, Classify(name)!, ct));
            }

            // 版本号和包名以 full 包里的 nuspec 为准
            var full = saved.Single(f => f.Type == "Full");
            var (packageId, version, error) = ReadNuspec(Path.Combine(temp, full.Name));
            if (error != null) return (0, full.Name + "：" + error);
            if (!ReleaseVersion.TryParse(version, out _)) return (0, $"版本号 {version} 不是 x.y.z 形式");
            var delta = saved.FirstOrDefault(f => f.Type == "Delta");
            if (delta != null)
            {
                var (deltaId, deltaVersion, deltaError) = ReadNuspec(Path.Combine(temp, delta.Name));
                if (deltaError != null) return (0, delta.Name + "：" + deltaError);
                if (deltaId != packageId || deltaVersion != version) return (0, $"delta 包（{deltaId} {deltaVersion}）和 full 包（{packageId} {version}）不是同一个版本");
            }

            var existing = _db.GetReleases();
            if (existing.Any(r => r.Version == version)) return (0, $"版本 {version} 已存在。要重新上传，请先删除旧的那条（只能删除草稿或已撤回的版本）");
            var other = existing.FirstOrDefault(r => !string.Equals(r.PackageId, packageId, StringComparison.Ordinal));
            if (other != null) return (0, $"包名 {packageId} 和已有版本的包名 {other.PackageId} 不同");
            var newestPublished = existing.FirstOrDefault(r => r.Status == ReleaseStatus.Published);
            if (newestPublished != null && ReleaseVersion.Compare(version!, newestPublished.Version) <= 0)
                return (0, $"版本 {version} 必须高于已发布的最新版本 {newestPublished.Version}（客户端不会「升级」到更低的版本）");

            string target = Dir(version!);
            if (Directory.Exists(target)) Directory.Delete(target, true); // 以前删除失败留下的残留
            Directory.Move(temp, target);
            long id = _db.InsertRelease(version!, packageId!, saved.ToArray(), notes, uploadedBy);
            return (id, null);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    private static bool IsIgnored(string fileName)
    {
        string name = Path.GetFileName(fileName);
        return name.Equals("RELEASES", StringComparison.OrdinalIgnoreCase)
            || (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && (name.StartsWith("releases.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("assets.", StringComparison.OrdinalIgnoreCase)));
    }

    private static string? Classify(string name)
    {
        if (name.EndsWith("-full.nupkg", StringComparison.OrdinalIgnoreCase)) return "Full";
        if (name.EndsWith("-delta.nupkg", StringComparison.OrdinalIgnoreCase)) return "Delta";
        if (name.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase)) return "Setup";
        if (name.EndsWith("-Portable.zip", StringComparison.OrdinalIgnoreCase)) return "Portable";
        return null;
    }

    private static async Task<ReleaseFile> DescribeAsync(string path, string type, CancellationToken ct)
    {
        await using var s = File.OpenRead(path);
        byte[] sha256 = await SHA256.HashDataAsync(s, ct);
        s.Position = 0;
        byte[] sha1 = await SHA1.HashDataAsync(s, ct);
        return new ReleaseFile(Path.GetFileName(path), type, s.Length, Convert.ToHexString(sha1), Convert.ToHexString(sha256));
    }

    private static (string? Id, string? Version, string? Error) ReadNuspec(string nupkg)
    {
        try
        {
            using var zip = ZipFile.OpenRead(nupkg);
            var entry = zip.Entries.FirstOrDefault(e => !e.FullName.Contains('/') && e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
            if (entry == null) return (null, null, "包里没有 .nuspec");
            using var s = entry.Open();
            var meta = XDocument.Load(s).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata");
            string? id = meta?.Elements().FirstOrDefault(e => e.Name.LocalName == "id")?.Value.Trim();
            string? version = meta?.Elements().FirstOrDefault(e => e.Name.LocalName == "version")?.Value.Trim();
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(version)) return (null, null, ".nuspec 里没有 id 或 version");
            return (id, version, null);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or IOException)
        {
            return (null, null, "不是有效的 nupkg：" + ex.Message);
        }
    }

    // ───────── 删除 ─────────

    public string? Delete(long id)
    {
        var rel = _db.GetRelease(id);
        if (rel == null) return "版本不存在";
        if (rel.Status == ReleaseStatus.Published) return "已发布的版本不能直接删除，请先撤回";
        _db.DeleteRelease(id, rel.Version);
        try
        {
            if (Directory.Exists(Dir(rel.Version))) Directory.Delete(Dir(rel.Version), true);
        }
        catch (IOException)
        {
            // 文件正被下载占用：记录已删，残留的目录在下次上传同版本时清掉
        }
        return null;
    }

    // ───────── 客户端 ─────────

    /// <summary>Velopack 的更新清单（releases.&lt;channel&gt;.json）。</summary>
    public string BuildFeed(IEnumerable<Release> published)
    {
        var assets = new List<object>();
        foreach (var rel in published)
            foreach (var f in rel.Files.Where(f => f.Type is "Full" or "Delta"))
                assets.Add(new Dictionary<string, object>
                {
                    ["PackageId"] = rel.PackageId,
                    ["Version"] = rel.Version,
                    ["Type"] = f.Type,
                    ["FileName"] = f.Name,
                    ["SHA1"] = f.Sha1,
                    ["SHA256"] = f.Sha256,
                    ["Size"] = f.Size,
                    ["NotesMarkdown"] = rel.Notes,
                });
        return JsonSerializer.Serialize(new { Assets = assets });
    }

    /// <summary>
    /// 更新策略：客户端当前版本低于 minimumVersion 时必须更新（= 已发布的「强制」版本中最高的那个）。
    /// </summary>
    public static object BuildPolicy(IReadOnlyList<Release> published)
    {
        var latest = published.FirstOrDefault();
        var mandatory = published.FirstOrDefault(r => r.Mandatory);
        return new { latestVersion = latest?.Version ?? "", minimumVersion = mandatory?.Version ?? "", notes = latest?.Notes ?? "" };
    }

    /// <summary>在已发布版本里找文件（同名的安装程序取最新版本的那个）。</summary>
    public string? FindFile(IEnumerable<Release> published, string fileName)
    {
        foreach (var rel in published)
        {
            var f = rel.Files.FirstOrDefault(x => string.Equals(x.Name, fileName, StringComparison.OrdinalIgnoreCase));
            if (f == null) continue;
            string path = Path.Combine(Dir(rel.Version), f.Name);
            return File.Exists(path) ? path : null;
        }
        return null;
    }
}
