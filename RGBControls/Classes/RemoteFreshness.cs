using JwServices;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月24日 画面を開き直したとき・ほかのソフトから戻ったときに、読み直しが必要か（画面ごとに 1 つ持つ）。
    /// SQL Server：サーバーに変更が無ければ読み直さない（小さな問い合わせ 1 回だけ）。
    /// SQLite：いつも true（従来どおり毎回読む）。
    /// </summary>
    internal sealed class RemoteFreshness
    {
        private string? _seen;

        public async Task<bool> NeedsReloadAsync()
        {
            if (!DatabaseStartup.IsRemote) return true;
            try
            {
                var now = await RemoteChanges.ReadAsync();
                if (now == _seen) return false;
                _seen = now;
                return true;
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "サーバーの変更を確認できません");
                _seen = null;
                return true; // 読み直しを試みる（失敗の表示は画面の処理に任せる）
            }
        }

        /// <summary>読み込みに失敗したとき（次に必ず読み直す）。</summary>
        public void Reset() => _seen = null;
    }
}
