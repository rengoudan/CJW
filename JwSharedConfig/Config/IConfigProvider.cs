
namespace JwSharedConfig.Config
{
    public interface IConfigProvider
    {
        AppConfig Load();
        void Save(AppConfig config);
    }
}
