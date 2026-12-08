using System.Management;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace JwLicense
{
    /// <summary>
    /// 2026年12月8日 機器コード（この PC を表す文字列）。
    /// ハードウェアの情報（本体の UUID・マザーボードのシリアル・CPU ID）のハッシュ。Windows を入れ直しても変わらない。
    /// それらが取れない PC（一部の仮想マシンなど）は Windows の MachineGuid を使う。
    /// 表示形式：XXXXX-XXXXX-XXXXX-XXXXX（紛らわしい文字 0/O・1/I は使わない）。
    /// </summary>
    public static class MachineId
    {
        private static string? _cached;
        private static readonly object Gate = new();

        public static string Get()
        {
            lock (Gate)
            {
                return _cached ??= Compute();
            }
        }

        private static string Compute()
        {
            string uuid = Clean(Wmi("Win32_ComputerSystemProduct", "UUID"));
            string board = Clean(Wmi("Win32_BaseBoard", "SerialNumber"));
            string cpu = Clean(Wmi("Win32_Processor", "ProcessorId"));

            string source;
            if (uuid.Length > 0 || board.Length > 0)
                source = $"hw|{uuid}|{board}|{cpu}";
            else
                source = $"os|{MachineGuid()}|{cpu}";

            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("RGBJW-MACHINE-v1|" + source));
            return Format(hash);
        }

        private static string Wmi(string cls, string property)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher($"SELECT {property} FROM {cls}");
                foreach (ManagementBaseObject o in searcher.Get())
                {
                    using (o)
                    {
                        var v = o[property]?.ToString();
                        if (!string.IsNullOrWhiteSpace(v)) return v;
                    }
                }
            }
            catch (Exception)
            {
                // WMI が使えない環境。他の項目で補う。
            }
            return "";
        }

        /// <summary>メーカーが値を入れていないときの決まり文句・全部 0/F の UUID は「無し」として扱う。</summary>
        private static string Clean(string value)
        {
            string v = value.Trim().ToUpperInvariant();
            if (v.Length == 0) return "";
            string[] placeholders = { "TO BE FILLED BY O.E.M.", "DEFAULT STRING", "NONE", "N/A", "NOT APPLICABLE", "SYSTEM SERIAL NUMBER", "BASE BOARD SERIAL NUMBER", "0", "123456789" };
            if (placeholders.Contains(v)) return "";
            string hex = v.Replace("-", "");
            if (hex.All(c => c == '0') || hex.All(c => c == 'F')) return "";
            return v;
        }

        private static string MachineGuid()
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                return key?.GetValue("MachineGuid")?.ToString() ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // 32 文字

        private static string Format(byte[] hash)
        {
            // 先頭 100 ビットを 5 ビットずつ 20 文字にする
            var sb = new StringBuilder(23);
            int bitBuffer = 0, bitCount = 0, index = 0;
            for (int i = 0; i < 20; i++)
            {
                if (bitCount < 5)
                {
                    bitBuffer = ((bitBuffer & 0xFF) << 8) | hash[index++];
                    bitCount += 8;
                }
                bitCount -= 5;
                sb.Append(Alphabet[(bitBuffer >> bitCount) & 31]);
                if (i % 5 == 4 && i < 19) sb.Append('-');
            }
            return sb.ToString();
        }
    }
}
