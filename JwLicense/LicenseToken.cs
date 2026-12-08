using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JwLicense
{
    /// <summary>
    /// 2026年12月8日 サーバーが署名した利用許可の内容。
    /// 形式：base64url(JSON) + "." + base64url(ECDSA P-256 / SHA-256 の署名)。JwLicenseServer の TokenSigner と対。
    /// </summary>
    public sealed class LicensePayload
    {
        /// <summary>機器コード。</summary>
        [JsonPropertyName("mid")] public string MachineId { get; set; } = "";

        /// <summary>allowed / revoked / pending。</summary>
        [JsonPropertyName("st")] public string Status { get; set; } = "";

        /// <summary>級別の名前（表示用）。</summary>
        [JsonPropertyName("lv")] public string Level { get; set; } = "";

        /// <summary>使える機能（Features の識別子）。</summary>
        [JsonPropertyName("ft")] public string[] Features { get; set; } = Array.Empty<string>();

        /// <summary>発行時刻（UNIX 秒）。</summary>
        [JsonPropertyName("iat")] public long IssuedAt { get; set; }

        /// <summary>有効期限（UNIX 秒）。これを過ぎたらサーバーへの再確認が必要。</summary>
        [JsonPropertyName("exp")] public long ExpiresAt { get; set; }

        /// <summary>再確認の間隔（分）。</summary>
        [JsonPropertyName("rf")] public int RefreshMinutes { get; set; }

        [JsonIgnore] public DateTimeOffset IssuedAtTime => DateTimeOffset.FromUnixTimeSeconds(IssuedAt);
        [JsonIgnore] public DateTimeOffset ExpiresAtTime => DateTimeOffset.FromUnixTimeSeconds(ExpiresAt);
    }

    public static class LicenseToken
    {
        public const string StatusAllowed = "allowed";
        public const string StatusRevoked = "revoked";
        public const string StatusPending = "pending";

        /// <summary>署名を確認して内容を返す。形式・署名が正しくなければ null。</summary>
        public static LicensePayload? Verify(string? token, string publicKeyBase64)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            try
            {
                var parts = token.Trim().Split('.');
                if (parts.Length != 2) return null;
                byte[] body = FromBase64Url(parts[0]);
                byte[] signature = FromBase64Url(parts[1]);

                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64), out _);
                if (!ecdsa.VerifyData(body, signature, HashAlgorithmName.SHA256)) return null;

                var payload = JsonSerializer.Deserialize<LicensePayload>(Encoding.UTF8.GetString(body));
                if (payload == null || string.IsNullOrEmpty(payload.MachineId) || string.IsNullOrEmpty(payload.Status)) return null;
                payload.Features ??= Array.Empty<string>();
                return payload;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException or ArgumentException)
            {
                return null;
            }
        }

        public static byte[] FromBase64Url(string s)
        {
            s = s.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
            }
            return Convert.FromBase64String(s);
        }
    }
}
