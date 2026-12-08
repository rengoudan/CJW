using System.Security.Cryptography;
using System.Text.Json;

namespace JwLicenseServer;

/// <summary>
/// 2026年12月8日 令牌签名（ECDSA P-256 / SHA-256）。客户端 JwLicense/LicenseToken.cs 用公钥验签。
/// 私钥保存在 DataDir/signing-key.pem，首次启动时生成。私钥泄露 = 任何人都能伪造「允许」，不要提交到版本库。
/// 更换私钥后，已发布的客户端（内置旧公钥）将无法通过校验。
/// </summary>
public sealed class TokenSigner : IDisposable
{
    private readonly ECDsa _key;

    public TokenSigner(string keyFile)
    {
        _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (File.Exists(keyFile))
        {
            _key.ImportFromPem(File.ReadAllText(keyFile));
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(keyFile))!);
            File.WriteAllText(keyFile, _key.ExportPkcs8PrivateKeyPem());
        }
        PublicKey = Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());
    }

    /// <summary>公钥（SubjectPublicKeyInfo 的 Base64），填到客户端 JwLicense/LicenseDefaults.cs。</summary>
    public string PublicKey { get; }

    public string Sign(string machineId, string status, string level, IEnumerable<string> features, DateTimeOffset now, int tokenDays, int refreshMinutes)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            mid = machineId,
            st = status,
            lv = level,
            ft = features.ToArray(),
            iat = now.ToUnixTimeSeconds(),
            exp = now.AddDays(tokenDays).ToUnixTimeSeconds(),
            rf = refreshMinutes,
        });
        byte[] signature = _key.SignData(body, HashAlgorithmName.SHA256);
        return Base64Url(body) + "." + Base64Url(signature);
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public void Dispose() => _key.Dispose();
}
