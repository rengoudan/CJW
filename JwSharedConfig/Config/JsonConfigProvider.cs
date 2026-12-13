using System.Text.Json;

namespace JwSharedConfig.Config
{
    public class JsonConfigProvider : IConfigProvider
    {
        private readonly string _filePath;

        public JsonConfigProvider(string filePath = "appconfig.json")
        {
            // 2026年11月22日 相対パスはプログラムのフォルダ基準にする。
            // 原来按「当前目录」解析：运行中当前目录被改变时（部分文件对话框会改），设置会读写到别的文件夹。
            // 2026年12月13日 改为用户数据文件夹（%LocalAppData%\RGBJW）基准：程序文件夹每次更新都会被替换。
            // 旧文件由 AppDataPaths.MigrateLegacyData() 在启动时复制过来。
            _filePath = Path.IsPathRooted(filePath) ? filePath : Path.Combine(AppDataPaths.DataDirectory, filePath);
        }

        public AppConfig Load()
        {
            if (!File.Exists(_filePath))
                return new AppConfig();

            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
        }

        public void Save(AppConfig config)
        {
            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(_filePath, json);
        }
    }
}
