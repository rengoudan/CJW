using JwCore;
using JwData;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace JwServices
{
    public partial class JwProjectMainService: BaseService
    {
        public JwProjectMainService(IDbContextFactory<JwData.JwDataContext> contextFactory) : base(contextFactory)
        {
        }

        public JwProjectMainService(JwDataContext context) : base(context)
        {
        }

        #region 查询操作
        public async Task<List<JwProjectMainData>> GetAllAsync()
        {
            return await GetAllAsync<JwProjectMainData>(
                includes: new Expression<Func<JwProjectMainData, object>>[]
                { p => p.JwCustomerData});
        }

        /// <summary>
        /// 按照条件获取subdatas
        /// </summary>
        /// <param name="predicate"></param>
        /// <returns></returns>
        public async Task<List<JwProjectSubData>> GetSubDatasAsync(Expression<Func<JwProjectSubData, bool>> predicate)
        {
            return await GetAllAsync<JwProjectSubData>(predicate);
        }

        public async Task<List<JwBeamData>> GetBeamDatasAsync(Expression<Func<JwBeamData, bool>> predicate)
        {
            return await GetAllAsync<JwBeamData>(predicate);
        }

        /// <summary>
        /// 2026年4月28日 统计beam
        /// </summary>
        /// <param name="mainid"></param>
        /// <returns></returns>
        public async Task<List<JwBeamData>> GetBeamDatasByMainAsync(long mainid)
        {
            var subdatas = await GetAllAsync<JwProjectSubData>(p => p.JwProjectMainDataId == mainid);
            var subidlst = subdatas.Select(t => t.Id).ToList();
            return await GetAllAsync<JwBeamData>(t=>subidlst.Contains(t.JwProjectSubDataId));
        }

        /// <summary>
        /// 2026年12月21日 階（JwProjectSubData.Id）ごとの梁全長 mm（梁の Length の合計。梁統計の総長と同じ数え方）。
        /// W100＝200×100、W200＝200×200（梁の WidthType。CSV の鋼材名と同じ判定）。
        /// </summary>
        public async Task<Dictionary<string, FloorBeamLength>> GetFloorBeamLengthsAsync(long mainid)
        {
            if (IsSqlServer) return FloorBeamLengthsRemote(mainid);
            var beams = await GetBeamDatasByMainAsync(mainid);
            return beams.GroupBy(b => b.JwProjectSubDataId).ToDictionary(g => g.Key, g => FloorBeamLength.Of(g));
        }

        public async Task<List<JwPillarData>> GetPillarDatasAsync(Expression<Func<JwPillarData, bool>> predicate)
        {
            return await GetAllAsync<JwPillarData>(predicate);
        }

        public async Task<List<JwLinkPartData>> GetLinkPartDatasAsync(Expression<Func<JwLinkPartData, bool>> predicate)
        {
            return await GetAllAsync<JwLinkPartData>(predicate);
        }

        public async Task<JwProjectMainData?> GetByIdAsync(long id)
        {
            if (IsSqlServer) return (await GetAllAsync<JwProjectMainData>(p => p.Id == id, null, p => p.JwCustomerData!)).FirstOrDefault(); // ほかの利用者が削除していれば null
            return await GetByIdAsync<JwProjectMainData>(id,
                includes: new Expression<Func<JwProjectMainData, object>>[]
                { p => p.JwCustomerData});
        }

        public async Task<JwProjectSubData?> FindSubData(Expression<Func<JwProjectSubData, bool>> predicate)
        {
            return await FindAsync<JwProjectSubData>(predicate);
        }

        public async Task<JwBeamData> FindBeamData(Expression<Func<JwBeamData, bool>> predicate)
        {
            return await FindAsync<JwBeamData>(predicate);
        }

        public JwBeamData FindBeamDataById(string id)
        {
            return Find<JwBeamData>(t => t.Id == id);
        }

        #endregion


        #region 各类更改操作

        public async Task ChangeBeamHasCsv(string id,bool csv)
        {
            var bd = await GetByIdAsync<JwBeamData>(id);
            if (bd != null)
            {
                bd.HasCsv = csv;
                await UpdateAsync<JwBeamData>(bd);
            }
        }

        public async Task ChangeBeamCode(string id,string beamcode)
        {
            var bd = await GetByIdAsync<JwBeamData>(id);
            if(bd!=null)
            {
                bd.BeamCode = beamcode;
                await UpdateAsync<JwBeamData>(bd);
            }
        }

        public async Task<JwBeamData?> ChangeBeamGongqu(string id,string gongqu)
        {
             var bd= await GetByIdAsync<JwBeamData>(id);
            if (bd != null)
            {
                bd.GongQu = gongqu;
            }
            await UpdateAsync<JwBeamData>(bd);
            return bd;
        }

        /// <summary>
        /// 2026年12月2日 複数の梁の工区をまとめて変更する（階画面の範囲選択）。1 回の保存で行う。
        /// 戻り値：DB にあって更新した梁の Id（DB に無い梁は含まない）。
        /// </summary>
        public Task<List<string>> ChangeBeamsGongquAsync(IEnumerable<string> ids, string gongqu) => WriteAsync(async () =>
        {
            var list = ids.Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
            if (list.Count == 0) return new List<string>();
            var beams = context.JwBeamDatas.Where(b => list.Contains(b.Id)).ToList();
            foreach (var b in beams) b.GongQu = gongqu ?? "";
            context.SaveChanges();
            return beams.Select(b => b.Id).ToList();
        });
        #endregion

        #region 新增
        public async Task AddMainData(JwProjectMainData maindata)
        {
            await AddAsync<JwProjectMainData>(maindata);
        }

        public async Task AddNewSub(JwProjectSubData subdata)
        {
            await AddAsync<JwProjectSubData>(subdata);
        }

        public async Task AddLianjie(JwLianjieData lianjieData)
        {
            await AddAsync<JwLianjieData>(lianjieData);
        }

        #endregion

        /// <summary>
        /// 删除指定ID的形状 
        /// </summary>
        /// <param name="id"></param>
        /// <param name="shapeType"></param>
        /// <returns></returns>
        public Task<bool> DeleteSquare(string id, string subid, DrawShapeType shapeType)
            => WriteAsync(() => DeleteSquareCore(id, subid, shapeType));

        private async Task<bool> DeleteSquareCore(string id,string subid, DrawShapeType shapeType)
        {
            var re = false;
            switch (shapeType)
            {
                case DrawShapeType.Beam:
                    {
                        re= await DeleteAsync<JwBeamData>(id);
                        re = true;
                        break;
                    }
                case DrawShapeType.Pillar:
                    {
                        re = await DeleteAsync<JwPillarData>(id);
                        break;
                    }
                case DrawShapeType.LinkPart:
                    {
                        re = await DeleteAsync<JwLinkPartData>(id);
                        break;
                    }
                default:
                    break;
            }
            //重新计算sub 和main的计数
            await ReCalculateSub(subid);
            return re;
        }

        public Task DeletMain(long mainId) => IsSqlServer
            ? DeleteWithRetryAsync(() => DeleteProjectRemote(mainId), nameof(DeletMain))
            : WriteAsync(() => DeletMainCore(mainId));

        private async Task DeletMainCore(long mainId)
        {
            var maindata = await GetByIdAsync<JwProjectMainData>(mainId);
            if (maindata != null)
            {
                var subdatas = await GetAllAsync<JwProjectSubData>(p => p.JwProjectMainDataId == mainId);
                foreach (var sub in subdatas)
                {
                    await DeleteSubData(sub.Id);
                }
                await DeleteAsync<JwDodaiBeamCodeData>(d => d.JwProjectMainDataId == mainId); // 2026年12月10日 土台梁符号
                await DeleteAsync<JwProjectMainData>(mainId);
            }
        }

        public Task DeleteSubData(string subId) => IsSqlServer
            ? DeleteWithRetryAsync(() => DeleteFloorRemote(subId), nameof(DeleteSubData))
            : WriteAsync(() => DeleteSubDataCore(subId));

        private async Task DeleteSubDataCore(string subId)
        {
            var subdata = await GetByIdAsync<JwProjectSubData>(subId, p => p.JwProjectMainData);
            if (subdata != null)
            {
                var maindata = await FindAsync<JwProjectMainData>(p => p.Id == subdata.JwProjectMainDataId);
                var beamdatas = await GetAllAsync<JwBeamData>(t => t.JwProjectSubDataId == subId);
                var beamidlst= beamdatas.Select(t => t.Id).ToList();
                await DeleteAsync<JwHoleData>(t => beamidlst.Contains(t.JwBeamDataId));
                await DeleteAsync<JwBeamData>(t=>t.JwProjectSubDataId == subId);
                await DeleteAsync<JwPillarData>(t => t.JwProjectSubDataId == subId);
                await DeleteAsync<JwLinkPartData>(t => t.JwProjectSubDataId == subId);
                await DeleteAsync<JwLianjieData>(t => t.JwProjectSubDataId == subId);
                await DeleteAsync<JwProjectSubData>(subId);
                await DeleteAsync<JwProjectSubData>(subId);
                if (maindata != null)
                {
                    //maindata.ParsedQuantity -= 1;
                    // 工事の階数（FloorQuantity）は工事作成時に決める値なので、階を削除しても変えない。
                    // 解析数は ReCalculateMain で実際の階データ件数に合わせる → 空いた分だけ再び取り込める
                    await ReCalculateMain(maindata.Id);
                }
            }
        }

        /// <summary>
        /// 2026年12月1日 予算作成時に選んだ梁の型番を、工事の全階の梁へ幅の区分ごとに書き戻す。
        /// 階の既定型番（DefaultBeamXH*）は、その階の梁が 1 種類の幅だけならその型番、複数なら型番名を「/」で並べる（Id は空）。
        /// </summary>
        public Task UpdateBeamModelsAsync(long mainId, IReadOnlyDictionary<BeamWidthType, JwMaterialData> models) => WriteAsync(async () =>
        {
            var subs = context.Set<JwProjectSubData>().Where(s => s.JwProjectMainDataId == mainId).ToList();
            var subIds = subs.Select(s => s.Id).ToList();
            var beams = context.Set<JwBeamData>().Where(b => subIds.Contains(b.JwProjectSubDataId)).ToList();
            foreach (var b in beams)
            {
                if (!models.TryGetValue(b.WidthType, out var m)) continue;
                b.BeamXHId = m.Id;
                b.BeamXHName = m.GeneralTitle;
            }
            foreach (var sub in subs)
            {
                var used = beams.Where(b => b.JwProjectSubDataId == sub.Id).Select(b => b.WidthType).Distinct().OrderBy(w => w)
                                .Where(models.ContainsKey).Select(w => models[w]).ToList();
                if (used.Count == 0) continue;
                sub.DefaultBeamXHId = used.Count == 1 ? used[0].Id : string.Empty;
                sub.DefaultBeamXHName = string.Join("/", used.Select(m => m.GeneralTitle));
            }
            context.SaveChanges();
        });

        /// <summary>2026年12月4日 梁画面で手動追加した穴を保存する（data.JwBeamDataId を設定して渡す）。</summary>
        public Task AddBeamHoleAsync(JwHoleData data) => AddAsync<JwHoleData>(data);

        /// <summary>2026年12月5日 梁画面で調整した手動追加の穴（位置・種類）を保存する。data.Id の行を更新する。</summary>
        public Task UpdateBeamHoleAsync(JwHoleData data) => WriteAsync(async () =>
        {
            var row = context.JwHoleDatas.Find(data.Id);
            if (row == null) return;
            row.Location = data.Location;
            row.KongNum = data.KongNum;
            row.HoleType = data.HoleType;
            row.HasTop = data.HasTop;
            row.HasCenter = data.HasCenter;
            row.HasBottom = data.HasBottom;
            row.IsMachining = data.IsMachining;
            context.SaveChanges();
        }, "UpdateBeamHole");

        /// <summary>2026年12月5日 梁画面で削除した手動追加の穴を DB から消す。</summary>
        public Task<bool> DeleteBeamHoleAsync(string holeId) => DeleteAsync<JwHoleData>(holeId);

        /// <param name="droppedGExtraHole">2026年12月1日 29/35 を変えて穴を再計算した結果の「G 端追加穴の削除」（null なら変更しない）</param>
        public async Task UpdateBeamBFDistance(string beamId, BaiFangGTBDistanceType baiFangGTB, bool? droppedGExtraHole = null)
        {
            var beam = await GetByIdAsync<JwBeamData>(beamId);
            if (beam != null)
            {
                beam.BaiFangGTBDistance = baiFangGTB;
                if (droppedGExtraHole.HasValue) beam.HasDroppedGExtraHole = droppedGExtraHole.Value;
                await UpdateAsync<JwBeamData>(beam);
            }
        }

        /// <summary>
        /// 重新计算sub 和 main 的各类计数
        /// </summary>
        /// <param name="subId"></param>
        /// <returns></returns>
        public Task ReCalculateSub(string subId) => WriteAsync(() => ReCalculateSubCore(subId));

        private async Task ReCalculateSubCore(string subId)
        {
            var subdata = await GetByIdAsync<JwProjectSubData>(subId,p=>p.JwProjectMainData);
            var maindata=await FindAsync<JwProjectMainData>(p=>p.Id==subdata.JwProjectMainDataId);
            await LoadSubDataAsync(maindata);
            var subidlst = maindata.JwProjectSubDatas.Select(t=>t.Id).ToList();
            
            if (subdata!=null)
            {
                var beamcount = await GetAllAsync<JwBeamData>(p => p.JwProjectSubDataId == subId);
                subdata.BeamCount = beamcount.Count;
                subdata.HorizontalBeamsCount = beamcount.Where(p => p.DirectionType == BeamDirectionType.Horizontal).Count();
                subdata.VerticalBeamsCount = beamcount.Where(p => p.DirectionType == BeamDirectionType.Vertical).Count();   
                
                var beammaincount = await GetAllAsync<JwBeamData>(p => subidlst.Contains( p.JwProjectSubDataId));
                maindata.BeamsNumber = beammaincount.Count;
                

                var pillarcount = await GetAllAsync<JwPillarData>(p => p.JwProjectSubDataId == subId);
                subdata.PillarCount = pillarcount.Count;
                subdata.KPillarCount = pillarcount.Where(p => p.BaseType==PillarBaseType.KPillar).Count();
                subdata.SinglePillarCount = pillarcount.Where(p => p.BaseType==PillarBaseType.SinglePillar).Count();

                var pillarmaincount = await GetAllAsync<JwPillarData>(p => subidlst.Contains(p.JwProjectSubDataId));
                maindata.PillarCount = pillarmaincount.Count;
                maindata.KPillarCount = pillarmaincount.Where(p => p.BaseType == PillarBaseType.KPillar).Count();
                maindata.SinglePillarCount = pillarmaincount.Where(p => p.BaseType == PillarBaseType.SinglePillar).Count();

                var bbg=await GetAllAsync<JwLinkPartData>(p => p.JwProjectSubDataId == subId);
                subdata.BCount = bbg.Where(p => p.GouJianType == GouJianType.B).Count();
                subdata.BGCount = bbg.Where(p => p.GouJianType == GouJianType.BG).Count();

                var bbgmain=await GetAllAsync<JwLinkPartData>(p => subidlst.Contains(p.JwProjectSubDataId));
                maindata.BCount = bbgmain.Where(p => p.GouJianType == GouJianType.B).Count();
                maindata.BGCount = bbgmain.Where(p => p.GouJianType == GouJianType.BG).Count();

                await UpdateAsync<JwProjectSubData>(subdata);
                await UpdateAsync<JwProjectMainData>(maindata);
            }
        }

        public Task ReCalculateMain(long id) => WriteAsync(() => ReCalculateMainCore(id));

        private async Task ReCalculateMainCore(long id)
        {
            var maindata=await GetByIdAsync<JwProjectMainData>(id);
            await LoadSubDataAsync(maindata);
            maindata.ParsedQuantity= maindata.JwProjectSubDatas.Count;
            var subidlst = maindata.JwProjectSubDatas.Select(t => t.Id).ToList();
            var beammaincount = await GetAllAsync<JwBeamData>(p => subidlst.Contains(p.JwProjectSubDataId));
            maindata.BeamsNumber = beammaincount.Count;
            var pillarmaincount = await GetAllAsync<JwPillarData>(p => subidlst.Contains(p.JwProjectSubDataId));
            maindata.PillarCount = pillarmaincount.Count;
            maindata.KPillarCount = pillarmaincount.Where(p => p.BaseType == PillarBaseType.KPillar).Count();
            maindata.SinglePillarCount = pillarmaincount.Where(p => p.BaseType == PillarBaseType.SinglePillar).Count();
            var bbgmain = await GetAllAsync<JwLinkPartData>(p => subidlst.Contains(p.JwProjectSubDataId));
            maindata.BCount = bbgmain.Where(p => p.GouJianType == GouJianType.B).Count();
            maindata.BGCount = bbgmain.Where(p => p.GouJianType == GouJianType.BG).Count();
            await UpdateAsync<JwProjectMainData>(maindata);
        }

        /// <summary>
        /// 保存解析结果
        /// </summary>
        /// <param name="fileHandle"></param>
        /// <param name="progress">書き込みの進み具合（JwProjectMainService.Import.cs）。書き込むスレッドで呼ばれる</param>
        /// <returns></returns>
        public async Task SaveNewParseResult(JwFileHandle fileHandle, IProgress<ImportProgress>? progress = null)
        {
            // 2026年11月22日 工事の階数を超える取り込みは不可（書き込みを始める前に確認する）
            // SQL Server では、ロックした後に SaveNewParseResultCore で確認する（同時に取り込む人がいても上限を超えない）
            if (!IsSqlServer) await EnsureCanImportAsync(fileHandle.ProjectPathModel.MainData.Id);
            await WriteAsync(() => SaveNewParseResultCore(fileHandle, new ImportReporter(fileHandle, progress)));
        }

        private async Task SaveNewParseResultCore(JwFileHandle fileHandle, ImportReporter report)
        {
            if (IsSqlServer) LockForImport(fileHandle.ProjectPathModel.MainData.Id);
            // 2026年12月1日 解析では梁の型番を決めない：幅の区分ごとの大まかな型（H-200x100 / H-200x200）だけ記録し、
            // 具体的な型番は予算作成時に選んで BeamXHId / BeamXHName に書き戻す（UpdateBeamModelsAsync）
            var widths = fileHandle._beamdatas.Select(b => b.WidthType).Distinct().OrderBy(w => w).ToList();
            fileHandle._subData.DefaultBeamXHId = string.Empty;
            fileHandle._subData.DefaultBeamXHName = string.Join("/", (widths.Count == 0 ? new List<BeamWidthType> { BeamWidthType.W100 } : widths)
                .Select(JwFileConsts.GenericBeamName));
            await AddNewSub(fileHandle._subData);
            if (IsSqlServer)
            {
                foreach (var pl in fileHandle._beamdatas)
                {
                    pl.BeamXHId = string.Empty;
                    pl.BeamXHName = JwFileConsts.GenericBeamName(pl.WidthType);
                }
                // 1 行ずつ保存すると、行の数だけ通信する → まとめて送る（登録順は下の従来の処理と同じ）
                context.InsertOrdered(fileHandle._beamdatas, () => report.Row(ImportStep.Beams));
                context.InsertOrdered(fileHandle._jwbvdatas, () => report.Row(ImportStep.Beams));
                context.InsertOrdered(fileHandle._holeDatas, () => report.Row(ImportStep.Holes));
                context.InsertOrdered(fileHandle._beampillarDatas, () => report.Row(ImportStep.Others));
                context.InsertOrdered(fileHandle._linkPartDatas, () => report.Row(ImportStep.Others));
                context.InsertOrdered(fileHandle._lianjieDatas, () => report.Row(ImportStep.Others));
                context.InsertOrdered(fileHandle._downPillarDatas, () => report.Row(ImportStep.Others));
                context.InsertOrdered(fileHandle._cuttingDatas, () => report.Row(ImportStep.Others));
                context.InsertOrdered(fileHandle._addMarkDatas, () => report.Row(ImportStep.Others));
            }
            else await SaveParsedRowsAsync(fileHandle, report);
            report.Begin(ImportStep.Totals);

            var md =await GetByIdAsync<JwProjectMainData>(fileHandle.ProjectPathModel.MainData.Id);
            md.BCount += fileHandle._subData.BCount;
            md.BGCount += fileHandle._subData.BGCount;
            if (md.BeamsNumber.HasValue)
            {
                md.BeamsNumber += fileHandle._subData.BeamCount;
            }
            else
            {
                md.BeamsNumber = fileHandle._subData.BeamCount;
            }

            md.PillarCount += fileHandle._subData.PillarCount;
            md.KPillarCount += fileHandle._subData.KPillarCount;
            md.SinglePillarCount += fileHandle._subData.SinglePillarCount;
            // 2026年11月22日 原来是 += 1，删除等操作后会和实际楼层数对不上；改为按实际的阶数据件数
            md.ParsedQuantity = context.JwProjectSubDatas.Count(s => s.JwProjectMainDataId == md.Id);
            await UpdateAsync<JwProjectMainData>(md);
        }

        /// <summary>解析した行を 1 行ずつ保存する（SQLite）。</summary>
        private async Task SaveParsedRowsAsync(JwFileHandle fileHandle, ImportReporter report)
        {
            if (fileHandle._beamdatas.Count > 0)
            {
                foreach (var pl in fileHandle._beamdatas)
                {
                    pl.BeamXHId = string.Empty;
                    pl.BeamXHName = JwFileConsts.GenericBeamName(pl.WidthType);
                    await AddAsync<JwBeamData>(pl);
                    report.Row(ImportStep.Beams);
                }
            }
            if (fileHandle._jwbvdatas.Count > 0)
            {
                foreach (var bv in fileHandle._jwbvdatas)
                {
                    await AddAsync<JwBeamVerticalData>(bv);
                    report.Row(ImportStep.Beams);
                }
            }
            if (fileHandle._holeDatas.Count > 0)
            {
                foreach (var hd in fileHandle._holeDatas)
                {
                    await AddAsync<JwHoleData>(hd);
                    report.Row(ImportStep.Holes);
                }
            }
            if (fileHandle._beampillarDatas.Count > 0)
            {
                foreach (var pd in fileHandle._beampillarDatas)
                {
                    await AddAsync<JwPillarData>(pd);
                    report.Row(ImportStep.Others);
                }
            }
            if (fileHandle._linkPartDatas.Count > 0)
            {
                foreach (var lp in fileHandle._linkPartDatas)
                {
                    await AddAsync<JwLinkPartData>(lp);
                    report.Row(ImportStep.Others);
                }
            }
            if (fileHandle._lianjieDatas.Count > 0)
            {
                foreach (var jlj in fileHandle._lianjieDatas)
                {
                    await AddAsync<JwLianjieData>(jlj);
                    report.Row(ImportStep.Others);
                }
            }
            if(fileHandle._downPillarDatas.Count > 0)
            {
                foreach (var dp in fileHandle._downPillarDatas)
                {
                    await AddAsync<JwDownPillarData>(dp);
                    report.Row(ImportStep.Others);
                }
            }
            if (fileHandle._cuttingDatas.Count > 0)
            {
                foreach (var d in fileHandle._cuttingDatas)
                {
                    await AddAsync<JwCutting>(d);
                    report.Row(ImportStep.Others);
                }
            }
            if(fileHandle._addMarkDatas.Count > 0)
            {
                foreach (var m in fileHandle._addMarkDatas)
                {
                    await AddAsync<JwAddedHoleMarkData>(m);
                    report.Row(ImportStep.Others);
                }
            }
        }

        #region 加载导航集合等
        public async Task LoadSubDataAsync(JwProjectMainData maindata) 
        { 
            //using var context = CreateContext(); 
            if (IsSqlServer)
            {
                context.Attach(maindata);
                long id = maindata.Id;
                context.LoadFresh(new[] { maindata }, p => p.JwProjectSubDatas, context.JwProjectSubDatas.Where(s => s.JwProjectMainDataId == id));
                return;
            }
            await LoadCollectionAsync(context, maindata, p => p.JwProjectSubDatas); 
        }

        public async Task LoadSubCollectionAsync(JwProjectSubData subdata) 
        { 
            //using var context = CreateContext(); 
            //var newsubdata=await GetByIdAsync<JwProjectSubData>(subdata.Id);
            if (IsSqlServer)
            {
                LoadFloorRemote(subdata);
                return;
            }
            await LoadCollectionAsync(context, subdata, p => p.JwBeamDatas); 
            //await LoadCollectionAsync(context, subdata, p => p.JwBeamVerticalDatas); 
            await LoadCollectionAsync(context, subdata, p => p.JwPillarDatas); 
            await LoadCollectionAsync(context, subdata, p => p.JwLinkPartDatas); 
            await LoadCollectionAsync(context, subdata, p => p.JwLianjieDatas);
            await LoadCollectionAsync(context,subdata, p => p.JwDownPillarDatas);
            await LoadCollectionAsync(context, subdata, p => p.JwCuttings);
            await LoadCollectionAsync(context, subdata, p => p.JwAddedHoles);
        }

        /// <summary>2026年12月24日 階のすべての梁の穴と垂直梁情報を読む（LoadBeamCollectionAsync を全部の梁で呼ぶのと同じ結果）。</summary>
        public async Task LoadBeamCollectionsAsync(JwProjectSubData subdata)
        {
            if (IsSqlServer)
            {
                LoadFloorBeamsRemote(subdata);
                return;
            }
            foreach (var b in subdata.JwBeamDatas.ToList()) await LoadBeamCollectionAsync(b);
        }

        public async Task LoadBeamCollectionAsync(JwBeamData beamdata) 
        { 
            //using var context = CreateContext(); 
            if (IsSqlServer)
            {
                context.Attach(beamdata);
                string id = beamdata.Id;
                context.LoadFresh(new[] { beamdata }, p => p.JwBeamVerticalDatas, context.JwBeamVerticalDatas.Where(v => v.JwBeamDataId == id));
                context.LoadFresh(new[] { beamdata }, p => p.JwHoles, context.JwHoleDatas.Where(h => h.JwBeamDataId == id));
                return;
            }
            await LoadCollectionAsync(context, beamdata, p => p.JwBeamVerticalDatas);
            await LoadCollectionAsync(context, beamdata, p => p.JwHoles);
            //this.dbContext.Entry(bd).Collection(e => e.JwHoles).Load();
            //this.dbContext.Entry(bd).Collection(e => e.JwBeamVerticalDatas).Load();
        }
        #endregion
    }
}
