namespace RGBControls
{
    /// <summary>
    /// 2026年12月22日 主画面を表示して少し後（操作が落ち着いた頃）に、梁画面の 3D（WPF・HelixToolkit）を前もって読み込む。
    /// 原来程序启动后第一次打开梁画面时，3D 要多等 1 秒以上。ライセンスで 3D が使えないときは何もしない。
    /// </summary>
    public partial class MainForm
    {
        private void InstallWarmup3D()
        {
            Shown += async (s, e) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
                if (IsDisposed || !RGBControls.Classes.LicenseGate.Has(JwLicense.Features.View3D)) return;
                JwBeam3D.Beam3DControl.Warmup();
            };
        }
    }
}
