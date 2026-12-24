using JwCore;
using JwData;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace JwServices
{
    public class JwqitaService : BaseService
    {
        public JwqitaService(IDbContextFactory<JwDataContext> contextFactory) : base(contextFactory)
        {
        }

        public JwqitaService(JwDataContext context) : base(context)
        {
        }

        public async Task LoadSubDataAsync(JwMaterialTypeData maindata)
        {
            //using var context = CreateContext();
            await LoadCollectionAsync(context, maindata, p => p.JwMaterialDatas);
        }

        /// <summary>
        /// 获取预算
        /// </summary>
        /// <returns></returns>
        public async Task<List<JwBudgetMainData>> GetAllJwBudgetMainDataAsync(Expression<Func<JwBudgetMainData, bool>>? predicate)
        {
            return await GetAllAsync<JwBudgetMainData>(predicate);
        }

        public async Task<List<JwCustomerData>> GetAllJwCustomerDatasAsync(Expression<Func<JwCustomerData, bool>>? predicate)
        {
            return await GetAllAsync<JwCustomerData>(predicate);
        }

        public async Task<List<JwMaterialData>> GetMaterialDataAsync()
        {
            return await GetAllAsync<JwMaterialData>(includes: new Expression<Func<JwMaterialData, object>>[]
            { p => p.JwMaterialTypeData});
        }

        public List<JwMaterialData> GetMaterialData(Expression<Func<JwMaterialData, bool>>? predicate = null)
        {
            return  GetAll<JwMaterialData>(predicate, includes: new Expression<Func<JwMaterialData, object>>[]
            { p => p.JwMaterialTypeData});
        }
        

        public async Task<List<JwMaterialTypeData>> GetJwMaterialTypeDatasAsync(Expression<Func<JwMaterialTypeData, bool>>? predicate=null)
        {
            return await GetAllAsync(predicate);
        }

        public async Task<List<JwCustDesignConstData>> GetConstDatasAsync()
        {
                       return await GetAllAsync<JwCustDesignConstData>();
        }

        public async Task<JwCustDesignConstData?> FindCustDesignConstData(Expression<Func<JwCustDesignConstData, bool>> predicate)
        {
            return await FindAsync(predicate);
        }

        public async Task AddJwBudgetMainDataAsync(JwBudgetMainData data)
        {
            await AddAsync<JwBudgetMainData>(data);
        }

        public async Task AddJwBudgetSubDataAsync(JwBudgetSubData data)
        {

            await AddAsync<JwBudgetSubData>(data);
        }

        /// <summary>
        /// 2026年12月24日 予算と明細を 1 回で保存するか（SQL Server）。途中で通信が切れても、明細が欠けた予算が残らない。
        /// false（SQLite）なら従来どおり 1 件ずつ保存する。
        /// </summary>
        public bool SavesBudgetAtOnce => IsSqlServer;

        public Task SaveNewBudgetAsync(JwBudgetMainData budget, IReadOnlyCollection<JwBudgetSubData> details) => WriteAsync(async () =>
        {
            context.JwBudgetMainDatas.Add(budget);
            context.SaveChanges();
            context.InsertOrdered(details);
        });

        public async Task UpdateJwBudgetMainDataAsync(JwBudgetMainData data)
        {
            await UpdateAsync<JwBudgetMainData>(data);
        }

        public async Task LoadBudgetSubCollectionAsync(JwBudgetMainData subdata)
        {
            //using var context = CreateContext();
            //var newsubdata=await GetByIdAsync<JwProjectSubData>(subdata.Id);
            await LoadCollectionAsync(context, subdata, p => p.JwBudgetSubDatas);
        }

        public async Task AddJwCustDesignConstDataAsync(JwCustDesignConstData data)
        {
            await AddAsync<JwCustDesignConstData>(data);
        }   

        public async Task AddJwCustomerDataAsync(JwCustomerData data)
        {
            await AddAsync(data);
        }

        /// <summary>顧客の基本情報を保存する（顧客管理画面の編集）。</summary>
        public async Task UpdateJwCustomerDataAsync(JwCustomerData data)
        {
            await UpdateAsync(data);
        }

        /// <summary>
        /// 顧客を削除する（解析設定も一緒に削除）。
        /// 工事に使われている顧客は削除せず false を返す。
        /// </summary>
        public Task<bool> DeleteJwCustomerDataAsync(long customerId) => WriteAsync(async () =>
        {
            if (context.JwProjectMainDatas.Any(m => m.JwCustomerDataId == customerId))
                return false;

            var settings = context.JwCustDesignConstDatas
                .Where(c => c.JwCustomerDataId == customerId).ToList();
            context.JwCustDesignConstDatas.RemoveRange(settings);

            var customer = context.JwCustomerDatas.Find(customerId);
            if (customer != null) context.JwCustomerDatas.Remove(customer);

            context.SaveChanges();
            return true;
        }, nameof(DeleteJwCustomerDataAsync));

        /// <summary>顧客管理画面用：工事と顧客の対応（工事を持つ顧客だけ）。</summary>
        public async Task<List<CustomerProjectItem>> GetCustomerProjectItemsAsync()
        {
            var rows = context.JwProjectMainDatas.AsNoTracking()
                .Where(m => m.JwCustomerDataId != null)
                .Select(m => new { CustomerId = m.JwCustomerDataId!.Value, m.Id, m.ProjectName, m.FloorQuantity })
                .ToList();
            return rows.Select(r => new CustomerProjectItem(r.CustomerId, r.Id, r.ProjectName ?? "", r.FloorQuantity)).ToList();
        }

        /// <summary>解析設定（JwCustDesignConstData）を持つ顧客の Id。</summary>
        public async Task<HashSet<long>> GetCustomerIdsWithSettingsAsync()
        {
            var ids = context.JwCustDesignConstDatas.AsNoTracking()
                .Where(c => c.JwCustomerDataId != null)
                .Select(c => c.JwCustomerDataId!.Value)
                .ToList();
            return ids.ToHashSet();
        }

        public async Task AddJwMaterialTypeDataAsync(JwMaterialTypeData data)
        {
            await AddAsync(data);
        }

        public async Task AddJwMaterialDataAsync(JwMaterialData data)
        {
            await AddAsync(data);
        }

        /// <summary>
        /// 種類（タイプ名・カテゴリー）を保存する。カテゴリーを変えたら、その種類のデータも同じカテゴリーにそろえる。
        /// </summary>
        public Task<bool> UpdateJwMaterialTypeDataAsync(string id, string name, MaterialType type) => WriteAsync(async () =>
        {
            var t = context.JwMaterialTypeDatas.Find(id);
            if (t == null) return false;

            t.MaterialTypeName = name;
            if (t.MaterialType != type)
            {
                t.MaterialType = type;
                var materials = context.JwMaterialDatas.Where(m => m.JwMaterialTypeDataId == id).ToList();
                foreach (var m in materials)
                {
                    m.MaterialType = type;
                    // 2026年12月1日 梁のデータだけ幅の区分を持つ（梁になったら既定 100、梁でなくなったら消す）
                    m.BeamWidth = type == MaterialType.梁 ? m.BeamWidth ?? BeamWidthType.W100 : null;
                }
            }

            context.SaveChanges();
            return true;
        }, nameof(UpdateJwMaterialTypeDataAsync));

        /// <summary>データ（材料）の内容を保存する（基礎データ画面の編集）。</summary>
        public async Task UpdateJwMaterialDataAsync(JwMaterialData data)
        {
            await UpdateAsync(data);
        }

        /// <summary>データ（材料）が予算の明細で使われている件数（削除できるかの確認用）。</summary>
        public async Task<int> CountBudgetUsesOfMaterialAsync(string materialId) =>
            context.JwBudgetSubDatas.Count(b => b.JwMaterialDataId == materialId);

        /// <summary>種類に含まれるデータのうち、予算の明細で使われている件数（削除できるかの確認用）。</summary>
        public async Task<int> CountBudgetUsesOfMaterialTypeAsync(string materialTypeId)
        {
            var ids = context.JwMaterialDatas.Where(m => m.JwMaterialTypeDataId == materialTypeId).Select(m => m.Id);
            return context.JwBudgetSubDatas.Count(b => ids.Contains(b.JwMaterialDataId));
        }

        /// <summary>
        /// データ（材料）を削除する。予算の明細で使われているデータは削除せず false を返す。
        /// </summary>
        public Task<bool> DeleteJwMaterialDataAsync(string materialId) => WriteAsync(async () =>
        {
            if (context.JwBudgetSubDatas.Any(b => b.JwMaterialDataId == materialId))
                return false;

            var material = context.JwMaterialDatas.Find(materialId);
            if (material == null) return false;

            context.JwMaterialDatas.Remove(material);
            context.SaveChanges();
            return true;
        }, nameof(DeleteJwMaterialDataAsync));

        /// <summary>
        /// 種類を削除する（種類に含まれるデータも一緒に削除）。
        /// いずれかのデータが予算の明細で使われている場合は削除せず false を返す。
        /// </summary>
        public Task<bool> DeleteJwMaterialTypeDataAsync(string materialTypeId) => WriteAsync(async () =>
        {
            var type = context.JwMaterialTypeDatas.Find(materialTypeId);
            if (type == null) return false;

            var ids = context.JwMaterialDatas.Where(m => m.JwMaterialTypeDataId == materialTypeId).Select(m => m.Id);
            if (context.JwBudgetSubDatas.Any(b => ids.Contains(b.JwMaterialDataId)))
                return false;

            var materials = context.JwMaterialDatas.Where(m => m.JwMaterialTypeDataId == materialTypeId).ToList();
            context.JwMaterialDatas.RemoveRange(materials);
            context.JwMaterialTypeDatas.Remove(type);

            context.SaveChanges();
            return true;
        }, nameof(DeleteJwMaterialTypeDataAsync));

        public async Task UpdateJwCustDesignConstDataAsync(JwCustDesignConstData data)
        {
            await UpdateAsync<JwCustDesignConstData>(data);
        }

    }
}
