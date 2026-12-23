using JwData;
using JwServices;
using RGBControls.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月24日 起動時のログイン（DatabaseStartup の後、MainForm より前に呼ぶ）。
    /// SQL Server に接続しているときだけ求める。ローカル（SQLite・検証データ）では何もしない。
    /// </summary>
    public static class LoginStartup
    {
        /// <summary>ログイン中の利用者。ローカルでは null。</summary>
        public static LoginUser? CurrentUser { get; private set; }

        /// <returns>false = 中止した、または接続先を変えて再起動する（プログラムを終了する）。</returns>
        public static bool Initialize()
        {
            if (!DatabaseStartup.IsRemote) return true;
            using var form = new LoginForm();
            if (form.ShowDialog() != DialogResult.OK) return false;
            CurrentUser = form.User;
            JwLogging.AppLog.Info("Login: {Account}", CurrentUser?.Account);
            // 以後の保存に操作者を記録する（JwDataContext.Audit.cs）。初回はこの PC のローカルデータを同期してから主画面へ進む
            AuditUser.Current = new AuditUser(CurrentUser!.Id, CurrentUser.DisplayName.Length > 0 ? CurrentUser.DisplayName : CurrentUser.Account);
            return LocalSyncStartup.Initialize(AuditUser.Current);
        }
    }
}
