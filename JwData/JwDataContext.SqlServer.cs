using System.Collections;
using System.Linq.Expressions;
using JwCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace JwData
{
    /// <summary>
    /// 2026年12月24日 SQL Server（離れたサーバーを複数人で使う）向けの読み書き。SQLite では呼ばない。
    /// ・ToListFresh／LoadFresh：追跡中のエンティティにも、いま読んだ値を反映する（EF の通常の追跡クエリは、
    ///   追跡中のものは読んだ値を捨てて古い値のまま返す → ほかの利用者の変更が見えない）。問い合わせは 1 回のまま。
    /// ・InsertOrdered：たくさんの行を登録順のまま、少ない通信で追加する。
    /// </summary>
    public partial class JwDataContext
    {
        private sealed class FreshRow<T>
        {
            public T Entity { get; set; } = default!;
            public object?[] Values { get; set; } = null!;
        }

        /// <summary>
        /// 追跡クエリ。追跡中で未保存の変更が無いエンティティは、読んだ値に更新する（未保存の変更があるものは触らない）。
        /// includes は参照（1 件）のナビゲーションだけ。
        /// </summary>
        public List<T> ToListFresh<T>(IQueryable<T> query, params Expression<Func<T, object>>[] includes) where T : class
        {
            var type = Model.FindEntityType(typeof(T))!;
            var e = Expression.Parameter(typeof(T), "e");
            var parts = new List<(INavigation? Navigation, IProperty[] Properties)> { (null, Columns(type)) };
            foreach (var include in includes)
            {
                query = query.Include(include);
                var member = (MemberExpression)(include.Body is UnaryExpression u ? u.Operand : include.Body);
                var nav = type.FindNavigation(member.Member.Name)!;
                parts.Add((nav, Columns(nav.TargetEntityType)));
            }

            // エンティティと一緒に、いまの列の値も受け取る（同じ列なので SQL は増えない）
            var values = parts.SelectMany(p => p.Properties.Select(c =>
            {
                Expression owner = p.Navigation == null ? e : Expression.Property(e, p.Navigation.PropertyInfo!);
                Expression value = Expression.Property(owner, c.PropertyInfo!);
                if (value.Type.IsValueType && Nullable.GetUnderlyingType(value.Type) == null)
                    value = Expression.Convert(value, typeof(Nullable<>).MakeGenericType(value.Type));
                return (Expression)Expression.Convert(value, typeof(object));
            }));
            var row = Expression.MemberInit(Expression.New(typeof(FreshRow<T>)),
                Expression.Bind(typeof(FreshRow<T>).GetProperty(nameof(FreshRow<T>.Entity))!, e),
                Expression.Bind(typeof(FreshRow<T>).GetProperty(nameof(FreshRow<T>.Values))!, Expression.NewArrayInit(typeof(object), values)));
            var rows = query.AsTracking().Select(Expression.Lambda<Func<T, FreshRow<T>>>(row, e)).ToList();

            foreach (var r in rows)
            {
                int offset = 0;
                foreach (var (nav, properties) in parts)
                {
                    object? entity = nav == null ? r.Entity : nav.PropertyInfo!.GetValue(r.Entity);
                    if (entity != null) Refresh(entity, properties, r.Values, offset);
                    offset += properties.Length;
                }
            }
            return rows.Select(r => r.Entity).ToList();
        }

        private static IProperty[] Columns(IEntityType type) => type.GetProperties().Where(p => !p.IsShadowProperty() && p.PropertyInfo != null).ToArray();

        private void Refresh(object entity, IProperty[] properties, object?[] values, int offset)
        {
            if (values[offset + Array.FindIndex(properties, p => p.IsPrimaryKey())] == null) return; // 参照先が無い
            var entry = Entry(entity); // 未保存の変更もここで検出される
            if (entry.State != EntityState.Unchanged) return;
            for (int i = 0; i < properties.Length; i++)
            {
                var p = entry.Property(properties[i]);
                object? now = values[offset + i];
                if (properties[i].GetValueComparer().Equals(p.CurrentValue, now)) continue;
                p.OriginalValue = now;
                p.CurrentValue = now;
                p.IsModified = false;
            }
        }

        /// <summary>登録順（文字列キーの表だけ。番号キーの表は番号順で返る）。</summary>
        public IQueryable<T> InRowOrder<T>(IQueryable<T> query) where T : class =>
            Model.FindEntityType(typeof(T))!.FindProperty(RowNoColumn) == null ? query : query.OrderBy(e => EF.Property<long>(e, RowNoColumn));

        /// <summary>
        /// 親の子コレクションをデータベースに合わせる：増えた行を足し、変わった値を直し、無くなった行を外し、登録順に並べる。
        /// rows は parents すべての子（それ以外を含まない）。画面が持っているエンティティの実体はそのまま使い続けられる。
        /// </summary>
        public void LoadFresh<TParent, TChild>(IReadOnlyCollection<TParent> parents, Expression<Func<TParent, IEnumerable<TChild>>> navigation, IQueryable<TChild> rows)
            where TParent : class where TChild : class
        {
            var fresh = ToListFresh(InRowOrder(rows));
            var order = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            foreach (var r in fresh) order[r] = order.Count;
            foreach (var parent in parents)
            {
                var collection = Entry(parent).Collection(navigation);
                if (collection.CurrentValue is IList list)
                {
                    foreach (var gone in list.Cast<object>().Where(c => !order.ContainsKey(c)).ToList())
                    {
                        if (Entry(gone).State is EntityState.Added or EntityState.Modified) continue; // 未保存
                        DetachTree(gone);
                        list.Remove(gone);
                    }
                    var now = list.Cast<object>().ToList();
                    var sorted = now.OrderBy(c => order.GetValueOrDefault(c, int.MaxValue)).ToList();
                    if (!now.SequenceEqual(sorted, ReferenceEqualityComparer.Instance))
                    {
                        list.Clear();
                        foreach (var c in sorted) list.Add(c);
                    }
                }
                collection.IsLoaded = true;
            }
        }

        /// <summary>読み込み済みの子も含めて追跡をやめる（データベースから無くなったもの）。</summary>
        public void DetachTree(object entity)
        {
            var entry = Entry(entity);
            foreach (var c in entry.Collections)
                if (c.CurrentValue is { } children)
                    foreach (var child in children.Cast<object>().ToList()) DetachTree(child);
            entry.State = EntityState.Detached;
        }

        /// <summary>
        /// 行を渡した順に追加する（トランザクションの中で呼ぶ）。変更追跡には入れない。操作履歴には追加として数える。
        /// </summary>
        public void InsertOrdered<T>(IReadOnlyCollection<T> rows, Action? onRow = null) where T : class
        {
            if (rows.Count == 0) return;
            using (var insert = new OrderedInserter<T>(this, AuditedTypes.Contains(typeof(T)) ? AuditUser.Current : null))
            {
                foreach (var r in rows) { insert.Add(r); onRow?.Invoke(); }
                insert.Flush();
            }
            foreach (var r in rows) _operation?.Add(EntityState.Added, r, null);
            Interlocked.Increment(ref _dataVersion);
        }

        /// <summary>ExecuteDelete で消した行を操作履歴に数える。</summary>
        public void ReportDeleted<T>(int count) where T : class
        {
            if (count == 0) return;
            _operation?.AddDeleted(typeof(T), count);
            Interlocked.Increment(ref _dataVersion);
        }

        /// <summary>ExecuteDelete で消したエンティティ（履歴に名前を出すもの）。</summary>
        public void ReportDeleted(object entity)
        {
            _operation?.Add(EntityState.Deleted, entity, null);
            Interlocked.Increment(ref _dataVersion);
        }
    }
}
