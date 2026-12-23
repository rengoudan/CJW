namespace JwCore
{
    /// <summary>
    /// 2026年12月24日 ソフトの利用者（SQL Server のときだけログインに使う。SQLite にはこの表を作らない）。
    /// 登録・停止・パスワードの再設定は JwLicenseServer の管理画面「用户」で行う（JwLicenseServer/UserStore.cs。列を変えたらそちらも直す）。
    /// </summary>
    public class JwUserData : BaseEntityData
    {
        /// <summary>ログインに使う名前（重複不可）。</summary>
        public string Account { get; set; } = "";

        /// <summary>氏名（表示用）。</summary>
        public string DisplayName { get; set; } = "";

        /// <summary>パスワードのハッシュ（PasswordHasher）。平文は保存しない。</summary>
        public string PasswordHash { get; set; } = "";

        public bool IsEnabled { get; set; } = true;

        public DateTime? LastLoginTime { get; set; }
    }
}
