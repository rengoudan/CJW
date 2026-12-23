using Velopack;
using JwShapeCommon;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RGBControls;
using System.Reflection;
using System.Text;

namespace RGBJWMain
{
    internal static class Program
    {
        /// <summary>
        /// args zhiding caozuo leixing 0 1 The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            // 2026-12-13 Velopack: must run first (install/update/uninstall hooks exit here)
            VelopackApp.Build().Run();

            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            RGBControls.Errors.ErrorReporter.Install();
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            // 2026-12-13 data moved from the program folder to %LocalAppData%\RGBJW (RGBJWMain/AppUpdater.cs)
            AppUpdater.MigrateLegacyData();
            // 2026-12-13 auto update: Velopack + JwLicenseServer (replaces AutoUpdater.NET / zupdate.xml)
            if (AppUpdater.CheckAndApply()) return; // restarting into the new version
            AppUpdater.InstallHooks(); // 2026-12-13 header button: version info / manual update (RGBControls/MainForm.Update.cs)

            // 更新处理完毕后，启动主窗体
            // 2026-11-24 database: local SQLite or remote SQL Server (RGBControls/Classes/DatabaseStartup.cs)
            // 2026-12-08 license check: machine code -> server (RGBControls/Classes/LicenseStartup.cs)
            if (!RGBControls.Classes.LicenseStartup.Initialize()) return;
            if (!RGBControls.Classes.DatabaseStartup.Initialize()) return;
            if (!RGBControls.Classes.LoginStartup.Initialize()) return; // 2026-12-24 user login, SQL Server only (RGBControls/Classes/LoginStartup.cs)
            RGBControls.Classes.SupportAgent.DatabaseReady(); // 2026-12-19 device presence / support data (RGBControls/Classes/SupportAgent.cs)
            Application.Run(new MainForm());
            //Application.Run(new Form123());
        }

        public static void z()
        {
            if (!string.IsNullOrEmpty(Properties.Settings.Default.ServerUrl))
            {
                JwConsts.ServerUrl = Properties.Settings.Default.ServerUrl;
            }
           
        }

        public static void ConfigureServices(IServiceCollection services)
        {
            IConfigurationBuilder cfgBuilder = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsetting.json")
                //.AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")}.json", optional: true, reloadOnChange: false)
                ;
            
            IConfiguration  configuration = cfgBuilder.Build();
            services.AddSingleton<IConfiguration>(configuration);   
        }



    }
}