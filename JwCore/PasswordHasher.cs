using System;
using System.Security.Cryptography;

namespace JwCore
{
    /// <summary>
    /// 2026年12月24日 パスワードのハッシュ（PBKDF2-SHA256・利用者ごとのソルト）。形式：v1.回数.ソルト.ハッシュ（Base64）。
    /// クライアント（照合）と JwLicenseServer（登録）が同じファイルを使う（サーバーの csproj からリンク）。
    /// </summary>
    public static class PasswordHasher
    {
        private const int Iterations = 210_000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        public static string Hash(string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
            return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(Derive(password, salt, Iterations))}";
        }

        /// <summary>一致すれば true。形式が正しくないハッシュは常に false。</summary>
        public static bool Verify(string password, string? hash)
        {
            var parts = (hash ?? "").Split('.');
            if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out int iterations) || iterations is < 1 or > 10_000_000) return false;
            try
            {
                byte[] salt = Convert.FromBase64String(parts[2]), expected = Convert.FromBase64String(parts[3]);
                return expected.Length == HashSize && CryptographicOperations.FixedTimeEquals(Derive(password, salt, iterations), expected);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static byte[] Derive(string password, byte[] salt, int iterations) =>
            Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashSize);
    }
}
