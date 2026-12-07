using System.Text;
using System.Windows;
using System.Windows.Threading;
using JwSteel.Core.Output;
using JwSteel.Data;
using JwSteel.Data.Export;

namespace JwSteel.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool smoke = SmokeTest.TryPrepare(e.Args, out var smokeJww, out var smokeDir);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        DispatcherUnhandledException += OnUnhandled;
        string templates = Path.Combine(AppContext.BaseDirectory, "Templates");
        JwwExporter.TemplateDirectory = templates;
        ExcelExporter.TemplateDirectory = templates;
        AppLog.Info("起動");

        string? error = Services.Connect();
        var window = new MainWindow();
        Services.Shell = window;
        MainWindow = window;
        window.Show();
        if (smoke) { window.Start(error); _ = SmokeTest.RunAsync(window, smokeJww, smokeDir); return; }
        window.Start(error);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error("未処理の例外", e.Exception);
        MessageBox.Show("予期しないエラーが発生しました。\n" + e.Exception.GetBaseException().Message, "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { AppConfigStore.Save(); } catch { /* 終了時の保存失敗は無視 */ }
        AppLog.Info("終了");
        base.OnExit(e);
    }
}
