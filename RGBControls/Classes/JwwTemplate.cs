using System;
using System.IO;
using System.Text;

namespace RGBControls.Classes
{
    /// <summary>
    /// 解决 JwwWriter.InitHeader 需要的 jww 模板文件。
    /// 模板必须与 JwwHelper.dll 同目录（发布目录），不能依赖当前工作目录。
    /// 若模板缺失或损坏，C++ 侧会抛出未托管异常（SEHException 0x80004005），
    /// 因此在调用前先在托管侧检查并给出明确的错误信息。
    /// </summary>
    public static class JwwTemplate
    {
        /// <summary>按优先级查找的模板文件名</summary>
        private static readonly string[] CandidateNames = { "template.jww", "template150.jww", "template100.jww", "template200.jww" };

        private const string JwwSignature = "JwwData.";

        /// <summary>
        /// 返回可用的模板完整路径；找不到或格式不对时抛出 InvalidOperationException。
        /// </summary>
        public static string GetValidTemplatePath()
        {
            string baseDir = AppContext.BaseDirectory;
            foreach (var name in CandidateNames)
            {
                string path = Path.Combine(baseDir, name);
                if (File.Exists(path) && IsValidJww(path))
                {
                    return path;
                }
            }

            throw new InvalidOperationException(
                "jww テンプレートファイルが見つからないか破損しています。\n" +
                "次のいずれかを実行ファイルと同じフォルダに配置してください: " + string.Join(", ", CandidateNames) + "\n" +
                "フォルダ: " + baseDir);
        }

        /// <summary>先頭 8 バイトが "JwwData." であるかを確認する</summary>
        private static bool IsValidJww(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                var buf = new byte[8];
                int read = fs.Read(buf, 0, buf.Length);
                return read == buf.Length && Encoding.ASCII.GetString(buf) == JwwSignature;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
