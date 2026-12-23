using JwCore;
using JwData;
using Microsoft.EntityFrameworkCore;

namespace JwServices
{
    public enum UserLoginStatus
    {
        Success,
        /// <summary>ユーザー名またはパスワードが違う（どちらかは区別しない）。</summary>
        Invalid,
        /// <summary>パスワードは正しいが、利用を停止されている。</summary>
        Disabled,
        /// <summary>利用者が 1 人も登録されていない。</summary>
        NoUsers,
    }

    public sealed record LoginUser(long Id, string Account, string DisplayName);

    /// <summary>2026年12月24日 ログインの照合（SQL Server の JwUserDatas）。登録・停止は JwLicenseServer の管理画面で行う。</summary>
    public static class UserLoginService
    {
        /// <summary>データベースに接続できないときは例外をそのまま投げる。</summary>
        public static (UserLoginStatus Status, LoginUser? User) Login(JwDataContext context, string account, string password)
        {
            account = account.Trim();
            var users = context.Set<JwUserData>();
            var user = users.AsNoTracking().FirstOrDefault(u => u.Account == account);
            if (user == null)
                return (users.Any() ? UserLoginStatus.Invalid : UserLoginStatus.NoUsers, null);
            if (!PasswordHasher.Verify(password, user.PasswordHash)) return (UserLoginStatus.Invalid, null);
            if (!user.IsEnabled) return (UserLoginStatus.Disabled, null);

            // 時刻は SQL Server のもの（各 PC の時計のずれに左右されない）
            users.Where(u => u.Id == user.Id).ExecuteUpdate(s => s.SetProperty(u => u.LastLoginTime, _ => DateTime.Now));
            return (UserLoginStatus.Success, new LoginUser(user.Id, user.Account, user.DisplayName));
        }
    }
}
