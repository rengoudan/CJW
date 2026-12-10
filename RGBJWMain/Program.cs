using AutoUpdaterDotNET;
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
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            RGBControls.Errors.ErrorReporter.Install();
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            // 创建一个隐藏窗体，用于处理更新逻辑
            using (Form tempForm = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized })
            {
                bool updateFinished = false;
                bool exitForUpdate = false; // ZipExtractor waits for this process to exit
                tempForm.Load += (s, e) =>
                {
                    try
                    {


                        AutoUpdater.CheckForUpdateEvent += (updateArgs) =>
                        {
                            updateFinished = true;
                            tempForm.Invoke(new Action(() =>
                            {
                                if (!Version.TryParse(updateArgs.CurrentVersion, out Version? serverVersion))
                                {
                                    tempForm.Close();
                                    return;
                                }
                                string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RGBControls.dll");
                                Version localDllVersion = Assembly.LoadFrom(dllPath).GetName().Version;
                                //Version serverVersion = new Version(updateArgs.CurrentVersion);

                                if (serverVersion > localDllVersion)
                                {
                                    DialogResult result = MessageBox.Show(
                                        $"新しいバージョンのDLLが見つかりました {serverVersion}，アップデート？\n\n",
                                "アップデートのヒント", MessageBoxButtons.YesNo);

                                    if (result == DialogResult.Yes)
                                    {
                                        //AutoUpdater.DownloadUpdate(updateArgs);
                                        //System.Threading.Thread.Sleep(3000);
                                        //Application.Exit();
                                        if (AutoUpdater.DownloadUpdate(updateArgs))
                                        {
                                            exitForUpdate = true;
                                            tempForm.Close();
                                        }
                                    }
                                    else
                                    {
                                        tempForm.Close(); // 关闭临时窗体，继续启动主窗体
                                    }
                                }
                                else
                                {
                                    tempForm.Close(); // 没有更新，继续启动主窗体
                                }
                            }));
                        };

                        AutoUpdater.Start("https://www.rgballwin.com/zupdate.xml");
                        Task.Run(async () =>
                        {
                            await Task.Delay(6000);

                            if (!updateFinished)
                            {
                                tempForm.Invoke(() =>
                                {
                                    tempForm.Close();
                                });
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        JwLogging.AppLog.Warn(ex, "AutoUpdater check failed");
                        tempForm.Close();
                    }
                };

                tempForm.ShowDialog(); // 用 ShowDialog 启动消息循环
                if (exitForUpdate)
                {
                    // Do not continue to MainForm: the updater can only extract after this process exits.
                    Environment.Exit(0);
                }
            }

            // 更新处理完毕后，启动主窗体
            // 2026-11-24 database: local SQLite or remote SQL Server (RGBControls/Classes/DatabaseStartup.cs)
            // 2026-12-08 license check: machine code -> server (RGBControls/Classes/LicenseStartup.cs)
            if (!RGBControls.Classes.LicenseStartup.Initialize()) return;
            if (!RGBControls.Classes.DatabaseStartup.Initialize()) return;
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