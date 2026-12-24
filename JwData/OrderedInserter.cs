using System.Data.Common;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace JwData
{
    /// <summary>
    /// 2026年12月24日 SQL Server への行の追加。複数の INSERT を 1 回の通信にまとめ、渡した順に実行する
    /// （EF の一括保存は主キー順に並べ替えるため、登録順＝RowNo が変わり、一覧や CSV の並びが変わってしまう）。
    /// 変更追跡は通さない。最後に Flush を呼ぶこと。
    /// </summary>
    internal sealed class OrderedInserter<T> : IDisposable where T : class
    {
        private const int MaxParameters = 2000; // SQL Server の上限は 2100

        private readonly JwDataContext _server;
        private readonly DbTransaction _tx;
        private readonly AuditUser? _user;
        private readonly List<(IProperty Property, RelationalTypeMapping Mapping)> _columns = new();
        private readonly string _head;
        private readonly StringBuilder _sql = new();
        private DbCommand _command;

        public OrderedInserter(JwDataContext server, AuditUser? user)
        {
            _server = server;
            _tx = server.Database.CurrentTransaction?.GetDbTransaction() ?? throw new InvalidOperationException("トランザクションの中で使ってください。");
            _user = user;
            var type = server.Model.FindEntityType(typeof(T))!;
            var table = StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
            var names = new List<string>();
            foreach (var p in type.GetProperties())
            {
                if (p.IsShadowProperty())
                {
                    if (user == null || p.Name is not (JwDataContext.CreatedUserId or JwDataContext.CreatedUserName)) continue; // RowNo は自動採番、更新者は空
                }
                else if (p.IsPrimaryKey() && p.ClrType != typeof(string)) continue; // 番号はサーバーで付ける
                _columns.Add((p, p.GetRelationalTypeMapping()));
                names.Add($"[{p.GetColumnName(table)}]");
            }
            _head = $"INSERT INTO [{type.GetTableName()}] ({string.Join(", ", names)}) VALUES (";
            _command = NewCommand();
        }

        public void Add(T row)
        {
            if (_command.Parameters.Count + _columns.Count > MaxParameters) Flush();
            Append(row);
        }

        /// <summary>番号を付け直す表（顧客・解析設定・工事）。新しい番号を返す。</summary>
        public long AddWithNewId(T row)
        {
            Append(row);
            _command.CommandText = _sql + "SELECT CAST(SCOPE_IDENTITY() AS bigint);";
            long id = (long)_command.ExecuteScalar()!;
            Reset();
            return id;
        }

        public void Flush()
        {
            if (_sql.Length == 0) return;
            _command.CommandText = _sql.ToString();
            _command.ExecuteNonQuery();
            Reset();
        }

        public void Dispose() => _command.Dispose();

        private DbCommand NewCommand()
        {
            var c = _server.Database.GetDbConnection().CreateCommand();
            c.Transaction = _tx;
            c.CommandTimeout = 300;
            return c;
        }

        private void Append(T row)
        {
            _sql.Append(_head);
            for (int i = 0; i < _columns.Count; i++)
            {
                var (p, mapping) = _columns[i];
                object? value = p.Name switch
                {
                    JwDataContext.CreatedUserId => _user!.Id,
                    JwDataContext.CreatedUserName => JwDataContext.Cut(_user!.Name, 50),
                    _ => p.GetGetter().GetClrValue(row),
                };
                string name = "@p" + _command.Parameters.Count;
                _command.Parameters.Add(mapping.CreateParameter(_command, name, value, p.IsNullable));
                _sql.Append(i == 0 ? "" : ", ").Append(name);
            }
            _sql.Append(");\n");
        }

        private void Reset()
        {
            _command.Dispose();
            _command = NewCommand();
            _sql.Clear();
        }
    }
}
