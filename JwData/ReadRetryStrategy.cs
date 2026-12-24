using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace JwData
{
    /// <summary>
    /// 2026年12月24日 通信が一瞬切れたとき、読み取りだけ自動でやり直す。
    /// 書き込み（トランザクション中・SaveChanges）はやり直さない：届いたかどうか分からないまま送り直すと二重登録になる。
    /// 時間切れもやり直さない（待ち時間が何倍にもなる）。
    /// </summary>
    internal sealed class ReadRetryStrategy : SqlServerRetryingExecutionStrategy
    {
        private const int Timeout = -2;

        public ReadRetryStrategy(ExecutionStrategyDependencies dependencies)
            : base(dependencies, maxRetryCount: 2, maxRetryDelay: TimeSpan.FromSeconds(1), errorNumbersToAdd: null) { }

        private bool Writing => Dependencies.CurrentContext.Context is JwDataContext db && (db.IsSaving || db.Database.CurrentTransaction != null);

        /// <summary>基底は、自分で始めたトランザクションの中では例外にする。ここではやり直さないだけにして、そのまま実行する。</summary>
        protected override void OnFirstExecution()
        {
            if (Writing) ExceptionsEncountered.Clear();
            else base.OnFirstExecution();
        }

        protected override bool ShouldRetryOn(Exception exception)
        {
            if (Writing) return false;
            for (var e = exception; e != null; e = e.InnerException)
                if (e is SqlException sql && sql.Errors.Cast<SqlError>().Any(x => x.Number == Timeout)) return false;
            return base.ShouldRetryOn(exception);
        }
    }
}
