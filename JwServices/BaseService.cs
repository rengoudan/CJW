using JwData;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace JwServices
{
    /// <summary>
    /// 2026年12月24日 画面はすべて 1 つの DbContext（ServiceFactory.Context）を共有する。DbContext は同時に使えないので、
    /// サービスの中では EF の同期メソッド（ToList・Find・SaveChanges など）だけを使う。…Async は使わない。
    /// SQLite の …Async は中身が同期なので重ならなかったが、SQL Server では本当に途中で画面へ戻り、別の画面の読み込みと
    /// 重なって「A second operation was started on this context instance」になる。待っている間の二度押しも防げる。
    /// （別の DbContext を使う OperationLogService・ログインなどは …Async でよい）
    /// </summary>
    public abstract partial class BaseService
    {
        protected readonly IDbContextFactory<JwData.JwDataContext> ContextFactory;

        protected readonly JwDataContext context;

        public BaseService(IDbContextFactory<JwData.JwDataContext> contextFactory)
        {
            ContextFactory = contextFactory;
        }

        public BaseService(JwDataContext _context)
        {
            context = _context;
        }


        //protected JwDataContext CreateContext() => ContextFactory.CreateDbContext();

        /// <summary>2026年12月24日 SQL Server 用の処理（…SqlServer.cs・ToListFresh など）に分けるための判定。SQLite は従来の処理のまま。</summary>
        protected bool IsSqlServer => context.Database.IsSqlServer();

        // ✅ 获取所有实体（可选条件、排序、包含）
        protected async Task<List<T>> GetAllAsync<T>( Expression<Func<T, bool>>? predicate = null, 
            Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null, 
            params Expression<Func<T, object>>[] includes ) where T : class 
        { 
            //using var context = CreateContext(); 
            IQueryable<T> query = context.Set<T>(); 
            foreach (var include in includes) query = query.Include(include); 
            if (predicate != null) 
                query = query.Where(predicate); 
            if (orderBy != null) 
                query = orderBy(query); 
            if (IsSqlServer) return context.ToListFresh(orderBy == null ? context.InRowOrder(query) : query, includes);
            return query.AsTracking().ToList(); 
        }

        protected  List<T> GetAll<T>(Expression<Func<T, bool>>? predicate = null,
          Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
          params Expression<Func<T, object>>[] includes) where T : class
        {
            //using var context = CreateContext();
            IQueryable<T> query = context.Set<T>();
            foreach (var include in includes) query = query.Include(include);
            if (predicate != null)
                query = query.Where(predicate);
            if (orderBy != null)
                query = orderBy(query);
            if (IsSqlServer) return context.ToListFresh(orderBy == null ? context.InRowOrder(query) : query, includes);
            return query.AsTracking().ToList();
        }

        // ✅ 获取单个实体（可选包含）
        protected async Task<T?> GetByIdAsync<T>( object id, params Expression<Func<T, object>>[] includes ) where T : class 
        { 
            //using var context = CreateContext(); 
            var entity = context.Set<T>().Find(id); 
            if (entity == null) 
                return null; 
            foreach (var include in includes) 
            { 
                context.Entry(entity).Reference(include).Load(); 
            } 
            return entity; 
        }

        protected async Task<T?> FindAsync<T>(
    Expression<Func<T, bool>> predicate
) where T : class
        {
            //using var context = CreateContext();
            IQueryable<T> query = context.Set<T>();

            if (IsSqlServer) return context.ToListFresh(query.Where(predicate).Take(1)).FirstOrDefault();

            return query.FirstOrDefault(predicate);
        }

        protected  T? Find<T>(
   Expression<Func<T, bool>> predicate
) where T : class
        {
            //using var context = CreateContext();
            IQueryable<T> query = context.Set<T>();

            if (IsSqlServer) return context.ToListFresh(query.Where(predicate).Take(1)).FirstOrDefault();

            return  query.FirstOrDefault(predicate);
        }


        // ✅ 新增实体
        protected Task AddAsync<T>(T entity) where T : class => WriteAsync(async () =>
        {
            //using var context = CreateContext();
            context.Set<T>().Add(entity);
            context.SaveChanges();
        }, $"Add<{typeof(T).Name}>");

        protected Task<bool> DeleteAsync<T>(object id) where T : class => WriteAsync(async () =>
        {
            //using var context = CreateContext();
            var entity = context.Set<T>().Find(id);
            if (entity == null)
                return false;
            context.Set<T>().Remove(entity);
            context.SaveChanges();
            return true;
        }, $"Delete<{typeof(T).Name}>");

        protected Task<int> DeleteAsync<T>(Expression<Func<T, bool>> predicate) where T : class => WriteAsync(async () =>
        {
            //using var context = CreateContext();
            var entities = context.Set<T>().Where(predicate);
            context.Set<T>().RemoveRange(entities);
            return context.SaveChanges();
        }, $"DeleteWhere<{typeof(T).Name}>");

        /// <summary>
        /// 原有方法 如果在context = CreateContext(); 生成新的上下文
        /// 如果单纯使用update 无法更新
        /// 方法1 ：Attach + Modified
        /// 方法2：查询和更新使用同一个上下文
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="entity"></param>
        /// <returns></returns>
        protected Task UpdateAsync<T>(T entity) where T : class => WriteAsync(async () =>
        {
            //using var context = CreateContext();
            context.AttachForUpdate(entity);
            context.Entry(entity).State = EntityState.Modified;
            context.SaveChanges();
        }, $"Update<{typeof(T).Name}>");

        protected Task<bool> UpdateFieldsAsync<T>(
     object id,
     Dictionary<Expression<Func<T, object>>, object> updates
 ) where T : class => WriteAsync(async () =>
        {
            //using var context = CreateContext();
            var entity = context.Set<T>().Find(id);
            if (entity == null) return false;

            foreach (var kvp in updates)
            {
                var expr = kvp.Key.Body;

                // 处理可能的 Convert 表达式（值类型被装箱）
                if (expr is UnaryExpression unary && unary.Operand is MemberExpression member1)
                    expr = member1;
                else if (expr is MemberExpression member2)
                    expr = member2;
                else
                    throw new ArgumentException("属性表达式无效，必须是直接属性访问", nameof(updates));

                var memberExpr = (MemberExpression)expr;
                var propertyInfo = typeof(T).GetProperty(memberExpr.Member.Name);
                if (propertyInfo == null || !propertyInfo.CanWrite)
                    throw new InvalidOperationException($"属性 {memberExpr.Member.Name} 不可写");

                propertyInfo.SetValue(entity, kvp.Value);
            }

            context.SaveChanges();
            return true;
        }, $"UpdateFields<{typeof(T).Name}>");

        protected Task SaveAsync(JwDataContext context) => WriteAsync(async () =>
        {
            context.SaveChanges();
        }, "Save");


        protected async Task LoadCollectionAsync<TEntity, TProperty>(JwDataContext context, TEntity entity, Expression<Func<TEntity, IEnumerable<TProperty>>> navigation) where TEntity : class where TProperty : class 
        { 
            context.Attach(entity); 
            context.Entry(entity).Collection(navigation).Load(); 
        }
        protected async Task LoadCollectionAsync<TEntity, TProperty>(
    object id,
    Expression<Func<TEntity, IEnumerable<TProperty>>> navigation
) where TEntity : class where TProperty : class
{
    //using var context = CreateContext();
    var entity = context.Set<TEntity>().Find(id);
    if (entity == null) return;

    context.Entry(entity).Collection(navigation).Load();
}


        protected async Task LoadReferenceAsync<TEntity, TProperty>(JwDataContext context, TEntity entity, Expression<Func<TEntity, TProperty?>> navigation) 
            where TEntity : class 
            where TProperty : class 
        { 
            context.Attach(entity); 
            context.Entry(entity).Reference(navigation).Load(); 
        }

    }
}
