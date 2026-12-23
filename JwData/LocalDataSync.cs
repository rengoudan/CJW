using System.Data.Common;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using JwCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace JwData
{
    /// <summary>
    /// 2026年12月24日 ローカル（SQLite）の業務データを SQL Server へ同期する（SQL Server へ初めてログインしたとき、1 台につき 1 回）。
    /// ・ローカルのファイルは読むだけ（控えを作ってそれを読む）。全部を 1 つのトランザクションで書くので、途中で切れても半端に残らない。
    /// ・顧客：会社名が同じならサーバーのものを使う（解析設定もサーバー優先）。材料：名前・仕様が同じならサーバーのものを使う。
    /// ・工事：同じ名前でも別の工事として追加する。同じ図面（ID）がサーバーにある工事は追加しない。
    /// ・工事・顧客の番号（自動採番）はサーバーで付け直し、参照も合わせて直す。それ以外の ID と登録順はそのまま。
    /// </summary>
    public static class LocalDataSync
    {
        public sealed record Counts(int Customers, int Projects, int Floors, int Materials, int Budgets, int Settings)
        {
            public bool IsEmpty => Customers + Projects + Floors + Materials + Budgets + Settings == 0;
        }

        public sealed class Result
        {
            public int Customers { get; internal set; }
            public int CustomersReused { get; internal set; }
            public int Projects { get; internal set; }
            public int Floors { get; internal set; }
            public int Materials { get; internal set; }
            public int MaterialsReused { get; internal set; }
            public int Budgets { get; internal set; }

            /// <summary>同じ図面がサーバーにあるため追加しなかった工事。</summary>
            public List<string> SkippedProjects { get; } = new();

            /// <summary>顧客番号の対応（ローカル → サーバー）。</summary>
            public Dictionary<long, long> CustomerIds { get; } = new();

            public string Summary =>
                $"顧客 {Customers}件（既存 {CustomersReused}件）、材料 {Materials}件（既存 {MaterialsReused}件）、工事 {Projects}件、図面 {Floors}件、予算 {Budgets}件"
                + (SkippedProjects.Count > 0 ? $"、登録済みのため省略した工事 {SkippedProjects.Count}件" : "");
        }

        /// <summary>同期元を表す文字列。同じ PC でも Windows のユーザーごとにデータの場所が違うので、場所も含める。</summary>
        public static string SourceKey(string machineId, string sqliteFile) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(machineId + "|" + Path.GetFullPath(sqliteFile).ToLowerInvariant())))[..32];

        public static bool IsDone(JwDataContext server, string sourceKey) =>
            server.Set<JwLocalSync>().Any(s => s.SourceKey == sourceKey);

        /// <summary>ローカルのデータベースの控えを作り、今の形式に更新する（元のファイルは変えない）。</summary>
        public static void CreateCopy(string sqliteFile, string copyFile)
        {
            using (var local = Open(sqliteFile)) DatabaseSnapshot.Export(local, copyFile);
            using var copy = Open(copyFile);
            copy.Database.SetCommandTimeout(300);
            copy.Database.Migrate();
        }

        /// <summary>接続は開いたままにする（プールなしで開閉をくり返すと、毎回読み込む SpatiaLite が数百回で異常終了する）。</summary>
        public static JwDataContext Open(string sqliteFile)
        {
            var db = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.Sqlite, DatabaseSnapshot.Unpooled(sqliteFile)));
            db.Database.OpenConnection();
            return db;
        }

        public static Counts Count(JwDataContext local) => new(
            local.JwCustomerDatas.Count(), local.JwProjectMainDatas.Count(), local.JwProjectSubDatas.Count(),
            local.JwMaterialDatas.Count(), local.JwBudgetMainDatas.Count(), local.JwCustDesignConstDatas.Count());

        /// <returns>null = ほかで同期済みだった。</returns>
        public static Result? Run(JwDataContext local, JwDataContext server, AuditUser user, string sourceKey, IProgress<(int Done, int Total)>? progress = null)
        {
            if (!server.Database.IsSqlServer()) throw new InvalidOperationException("SQL Server only");
            server.Database.SetCommandTimeout(300);
            using var tx = server.Database.BeginTransaction();
            // 複数の PC が同時に同期すると、同じ顧客・材料が二重に登録される → 1 台ずつ
            server.Database.ExecuteSqlRaw("""
                DECLARE @r int;
                EXEC @r = sp_getapplock @Resource = 'RGBJW.LocalDataSync', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 120000;
                IF @r < 0 THROW 50001, N'ほかの PC が同期中です。しばらくしてからもう一度実行してください。', 1;
                """);
            if (IsDone(server, sourceKey)) return null;

            var result = new Copier(local, server, tx.GetDbTransaction(), user, progress).Run();

            server.Database.ExecuteSql($"""
                INSERT INTO JwLocalSyncs (SourceKey, MachineName, UserId, UserName, Time, Summary)
                VALUES ({sourceKey}, {JwDataContext.Cut(Environment.MachineName, 100)}, {user.Id}, {JwDataContext.Cut(user.Name, 50)}, SYSDATETIME(), {result.Summary})
                """);
            tx.Commit();
            return result;
        }

        private sealed class Copier
        {
            private readonly JwDataContext _local;
            private readonly JwDataContext _server;
            private readonly DbTransaction _tx;
            private readonly AuditUser _user;
            private readonly IProgress<(int, int)>? _progress;
            private readonly Result _result = new();
            private readonly Dictionary<string, string> _materialTypes = new();
            private readonly Dictionary<string, string> _materials = new();
            private readonly Dictionary<long, long> _projects = new();
            private readonly HashSet<string> _floors = new();
            private readonly HashSet<string> _beams = new();
            private readonly HashSet<string> _budgets = new();
            private int _done, _total;

            public Copier(JwDataContext local, JwDataContext server, DbTransaction tx, AuditUser user, IProgress<(int, int)>? progress)
            {
                (_local, _server, _tx, _user, _progress) = (local, server, tx, user, progress);
            }

            public Result Run()
            {
                var types = DatabaseSnapshot.ParentsFirst(_local.Model);
                _total = types.Sum(t => (int)Invoke(nameof(CountRows), t.ClrType)!);

                CopyCustomers();
                CopyMaterials();
                CopyProjects();
                // 残りの表（図面・予算の子。表が増えてもここで一緒にコピーされる）
                var handled = new[]
                {
                    typeof(JwCustomerData), typeof(JwCustDesignConstData), typeof(JwMaterialTypeData), typeof(JwMaterialData),
                    typeof(JwProjectMainData), typeof(JwProjectSubData), typeof(JwBudgetMainData), typeof(JwOperateLogData), typeof(JwLine),
                };
                foreach (var t in types.Where(t => !handled.Contains(t.ClrType))) Invoke(nameof(CopyChildren), t.ClrType);

                _server.WriteLogAsync(new JwOperationLog { Action = "同期", Target = "ローカルデータ", Detail = "この PC のローカルデータを同期しました。\n" + _result.Summary }, _user)
                    .GetAwaiter().GetResult();
                return _result;
            }

            private object? Invoke(string method, Type type)
            {
                try
                {
                    return typeof(Copier).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.MakeGenericMethod(type).Invoke(this, null);
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    throw new InvalidOperationException($"{type.Name}: {ex.InnerException.GetBaseException().Message}", ex.InnerException);
                }
            }

            private int CountRows<T>() where T : class => _local.Set<T>().Count();

            private IEnumerable<T> Read<T>() where T : class
            {
                var key = _local.Model.FindEntityType(typeof(T))!.FindPrimaryKey()!.Properties[0];
                IQueryable<T> q = _local.Set<T>().AsNoTracking();
                if (key.ClrType != typeof(string)) q = q.OrderBy(e => EF.Property<object>(e, key.Name)); // 文字列キーは rowid 順＝登録順で返る
                foreach (var row in q)
                {
                    yield return row;
                    if (++_done % 50 == 0) _progress?.Report((_done, _total));
                }
            }

            private void CopyCustomers()
            {
                var existing = new Dictionary<string, long>();
                foreach (var c in _server.JwCustomerDatas.AsNoTracking().OrderBy(c => c.Id).Select(c => new { c.Id, c.CompanyName }).ToList())
                    existing.TryAdd(c.CompanyName.Trim(), c.Id);
                var insert = new Inserter<JwCustomerData>(this);
                foreach (var c in Read<JwCustomerData>())
                {
                    if (existing.TryGetValue(c.CompanyName.Trim(), out long id)) _result.CustomersReused++;
                    else
                    {
                        id = insert.AddWithNewId(c, c.Id);
                        _result.Customers++;
                        continue;
                    }
                    _result.CustomerIds[c.Id] = id;
                }

                // 解析設定（1 顧客 1 件）。サーバーの顧客に設定があれば、そちらを使う
                var configured = _server.JwCustDesignConstDatas.AsNoTracking().Select(s => s.JwCustomerDataId).ToList().ToHashSet();
                var settings = new Inserter<JwCustDesignConstData>(this);
                foreach (var s in Read<JwCustDesignConstData>())
                {
                    if (s.JwCustomerDataId is { } old)
                    {
                        if (!_result.CustomerIds.TryGetValue(old, out long id)) continue; // 顧客が削除済み
                        s.JwCustomerDataId = id;
                    }
                    if (!configured.Contains(s.JwCustomerDataId)) settings.AddWithNewId(s, s.Id);
                }
            }

            private void CopyMaterials()
            {
                var types = _server.JwMaterialTypeDatas.AsNoTracking().ToList();
                var insertType = new Inserter<JwMaterialTypeData>(this);
                foreach (var t in Read<JwMaterialTypeData>())
                {
                    var same = types.FirstOrDefault(x => x.Id == t.Id) ?? types.FirstOrDefault(x => x.MaterialTypeName == t.MaterialTypeName && x.MaterialType == t.MaterialType);
                    _materialTypes[t.Id] = same?.Id ?? t.Id;
                    if (same == null) insertType.Add(t);
                }
                insertType.Flush();

                var materials = _server.JwMaterialDatas.AsNoTracking().ToList();
                var insert = new Inserter<JwMaterialData>(this);
                foreach (var m in Read<JwMaterialData>())
                {
                    if (!_materialTypes.TryGetValue(m.JwMaterialTypeDataId, out var typeId)) continue;
                    m.JwMaterialTypeDataId = typeId;
                    var same = materials.FirstOrDefault(x => x.Id == m.Id)
                               ?? materials.FirstOrDefault(x => x.JwMaterialTypeDataId == typeId && x.MaterialName == m.MaterialName && x.GeneralTitle == m.GeneralTitle
                                                                && x.MaterialParameter == m.MaterialParameter && x.BeamWidth == m.BeamWidth);
                    _materials[m.Id] = same?.Id ?? m.Id;
                    if (same != null)
                    {
                        _result.MaterialsReused++;
                        continue;
                    }
                    insert.Add(m);
                    _result.Materials++;
                }
                insert.Flush();
            }

            private void CopyProjects()
            {
                var floors = _local.JwProjectSubDatas.AsNoTracking().Select(s => new { s.Id, s.JwProjectMainDataId }).ToList();
                var budgets = _local.JwBudgetMainDatas.AsNoTracking().Select(b => new { b.Id, b.JwProjectMainDataId }).ToList();
                var taken = new HashSet<string>();
                foreach (var ids in floors.Select(f => f.Id).Chunk(500)) taken.UnionWith(_server.JwProjectSubDatas.Where(s => ids.Contains(s.Id)).Select(s => s.Id));
                foreach (var ids in budgets.Select(b => b.Id).Chunk(500)) taken.UnionWith(_server.JwBudgetMainDatas.Where(b => ids.Contains(b.Id)).Select(b => b.Id));
                var skip = floors.Where(f => taken.Contains(f.Id)).Select(f => f.JwProjectMainDataId)
                    .Concat(budgets.Where(b => taken.Contains(b.Id)).Select(b => b.JwProjectMainDataId)).ToHashSet();

                var insert = new Inserter<JwProjectMainData>(this);
                foreach (var p in Read<JwProjectMainData>())
                {
                    if (skip.Contains(p.Id))
                    {
                        _result.SkippedProjects.Add(p.ProjectName);
                        continue;
                    }
                    p.JwCustomerDataId = p.JwCustomerDataId is { } c && _result.CustomerIds.TryGetValue(c, out long id) ? id : null;
                    long old = p.Id;
                    long now = insert.AddWithNewId(p, old);
                    _result.Projects++;
                    _server.WriteLogAsync(new JwOperationLog
                    {
                        Action = "同期", Target = "工事 " + p.ProjectName, ProjectId = now, ProjectName = p.ProjectName,
                        Detail = $"ローカルデータから同期（元の作成日：{p.CreationTime:yyyy/MM/dd}、図面 {floors.Count(f => f.JwProjectMainDataId == old)}件）",
                    }, _user).GetAwaiter().GetResult();
                }

                var insertFloor = new Inserter<JwProjectSubData>(this);
                foreach (var s in Read<JwProjectSubData>())
                {
                    if (!_projects.TryGetValue(s.JwProjectMainDataId, out long main)) continue;
                    s.JwProjectMainDataId = main;
                    s.DefaultBeamXHId = Material(s.DefaultBeamXHId);
                    insertFloor.Add(s);
                    _floors.Add(s.Id);
                    _result.Floors++;
                }
                insertFloor.Flush();

                var insertBudget = new Inserter<JwBudgetMainData>(this);
                foreach (var b in Read<JwBudgetMainData>())
                {
                    if (!_projects.TryGetValue(b.JwProjectMainDataId, out long main)) continue;
                    b.JwProjectMainDataId = main;
                    insertBudget.Add(b);
                    _budgets.Add(b.Id);
                    _result.Budgets++;
                }
                insertBudget.Flush();
            }

            /// <summary>材料の ID（使っていない・削除済みならそのまま）。</summary>
            private string Material(string id) => id != null && _materials.TryGetValue(id, out var now) ? now : id!;

            private void CopyChildren<T>() where T : class
            {
                var type = typeof(T);
                var project = type.GetProperty("JwProjectMainDataId");
                var floor = type.GetProperty("JwProjectSubDataId");
                var beam = type.GetProperty("JwBeamDataId");
                var budget = type.GetProperty("JwBudgetMainDataId");
                if (project == null && floor == null && beam == null && budget == null)
                    throw new InvalidOperationException("同期のしかたが決まっていない表です。LocalDataSync に追加してください。");

                var insert = new Inserter<T>(this);
                foreach (var row in Read<T>())
                {
                    // 親を同期しなかった行（省略した工事のデータ・親が無い古いデータ）は送らない
                    if (project != null)
                    {
                        if (!_projects.TryGetValue((long)project.GetValue(row)!, out long main)) continue;
                        project.SetValue(row, main);
                    }
                    if (floor != null && !(floor.GetValue(row) is string f && _floors.Contains(f))) continue;
                    if (floor == null && beam != null && !(beam.GetValue(row) is string b && _beams.Contains(b))) continue;
                    if (budget != null && !(budget.GetValue(row) is string g && _budgets.Contains(g))) continue;

                    switch (row)
                    {
                        case JwBeamData bd:
                            bd.BeamXHId = Material(bd.BeamXHId);
                            _beams.Add(bd.Id);
                            break;
                        case JwBudgetSubData bs:
                            if (!_materials.TryGetValue(bs.JwMaterialDataId, out var material)) continue;
                            bs.JwMaterialDataId = material;
                            break;
                    }
                    insert.Add(row);
                }
                insert.Flush();
            }

            /// <summary>
            /// 行の追加。複数の INSERT を 1 回の通信にまとめ、渡した順に実行する
            /// （EF の一括保存は主キー順に並べ替えるため、登録順＝RowNo が変わってしまう）。
            /// </summary>
            private sealed class Inserter<T> where T : class
            {
                private const int MaxParameters = 2000; // SQL Server の上限は 2100

                private readonly Copier _owner;
                private readonly List<(IProperty Property, RelationalTypeMapping Mapping)> _columns = new();
                private readonly string _head;
                private readonly StringBuilder _sql = new();
                private DbCommand _command;

                public Inserter(Copier owner)
                {
                    _owner = owner;
                    var type = owner._server.Model.FindEntityType(typeof(T))!;
                    var table = StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
                    var names = new List<string>();
                    foreach (var p in type.GetProperties())
                    {
                        if (p.IsShadowProperty())
                        {
                            if (p.Name is not (CreatedId or CreatedName)) continue; // RowNo は自動採番、更新者は空
                        }
                        else if (p.IsPrimaryKey() && p.ClrType != typeof(string)) continue; // 番号はサーバーで付ける
                        _columns.Add((p, p.GetRelationalTypeMapping()));
                        names.Add($"[{p.GetColumnName(table)}]");
                    }
                    _head = $"INSERT INTO [{type.GetTableName()}] ({string.Join(", ", names)}) VALUES (";
                    _command = NewCommand();
                }

                private const string CreatedId = JwDataContext.CreatedUserId;
                private const string CreatedName = JwDataContext.CreatedUserName;

                private DbCommand NewCommand()
                {
                    var c = _owner._server.Database.GetDbConnection().CreateCommand();
                    c.Transaction = _owner._tx;
                    c.CommandTimeout = 300;
                    return c;
                }

                public void Add(T row)
                {
                    if (_command.Parameters.Count + _columns.Count > MaxParameters) Flush();
                    Append(row);
                }

                /// <summary>番号を付け直す表（顧客・解析設定・工事）。新しい番号を返す。</summary>
                public long AddWithNewId(T row, long oldId)
                {
                    Append(row);
                    _command.CommandText = _sql + "SELECT CAST(SCOPE_IDENTITY() AS bigint);";
                    long id = (long)_command.ExecuteScalar()!;
                    Reset();
                    if (typeof(T) == typeof(JwCustomerData)) _owner._result.CustomerIds[oldId] = id;
                    if (typeof(T) == typeof(JwProjectMainData)) _owner._projects[oldId] = id;
                    return id;
                }

                public void Flush()
                {
                    if (_sql.Length == 0) return;
                    _command.CommandText = _sql.ToString();
                    _command.ExecuteNonQuery();
                    Reset();
                }

                private void Append(T row)
                {
                    _sql.Append(_head);
                    for (int i = 0; i < _columns.Count; i++)
                    {
                        var (p, mapping) = _columns[i];
                        object? value = p.Name switch
                        {
                            CreatedId => _owner._user.Id,
                            CreatedName => JwDataContext.Cut(_owner._user.Name, 50),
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
    }
}
