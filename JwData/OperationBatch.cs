using System.Globalization;
using JwCore;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace JwData
{
    internal sealed record ValueChange(string Property, object? Old, object? New);

    /// <summary>2026年12月24日 1 回の操作で保存された変更。最後に操作履歴 1 行（日本語）にまとめる。</summary>
    internal sealed class OperationBatch
    {
        private sealed record Change(EntityState State, object Entity, List<ValueChange>? Values);

        private const string ImportOperation = "SaveNewParseResult"; // JwProjectMainService.SaveNewParseResult
        private const int MaxLines = 30;

        /// <summary>表示名。並びは「何をした操作か」を決める優先順（追加・削除・変更のどれも同じ）。</summary>
        private static readonly (Type Type, string Label)[] Types =
        {
            (typeof(JwCustomerData), "顧客"),
            (typeof(JwCustDesignConstData), "解析設定"),
            (typeof(JwMaterialTypeData), "材料種類"),
            (typeof(JwMaterialData), "材料"),
            (typeof(JwBudgetMainData), "予算"),
            (typeof(JwBudgetSubData), "予算明細"),
            (typeof(JwDodaiBeamCodeData), "土台梁符号"),
            (typeof(JwBeamData), "梁"),
            (typeof(JwPillarData), "柱"),
            (typeof(JwLinkPartData), "金物"),
            (typeof(JwLianjieData), "ブレース"),
            (typeof(JwHoleData), "穴"),
            (typeof(JwDownPillarData), "下階柱"),
            (typeof(JwCutting), "分割"),
            (typeof(JwAddedHoleMarkData), "追加穴"),
            (typeof(JwProjectSubData), "図面"),
            (typeof(JwProjectMainData), "工事"),
            (typeof(JwBeamVerticalData), "梁の接続"),
        };

        /// <summary>自動で計算し直す列・内部の列（履歴には出さない）。</summary>
        private static readonly HashSet<string> Hidden = new()
        {
            "BeamsNumber", "PillarCount", "KPillarCount", "SinglePillarCount", "BCount", "BGCount", "ParsedQuantity",
            "BeamCount", "HorizontalBeamsCount", "VerticalBeamsCount", "MaterialCount", "DefaultDataId",
            "BeamXHId", "DefaultBeamXHId", "JwMaterialDataId", "JwMaterialTypeDataId", "RawInitialBeamCode", "BeamSignature", "CreationTime",
        };

        private static readonly Dictionary<string, string> Labels = new()
        {
            ["ProjectName"] = "工事名", ["SiteAddress"] = "住所", ["FloorQuantity"] = "階数", ["ProjectStatus"] = "状態", ["ExportCount"] = "出力回数",
            ["NoDodaiBeamCode"] = "土台梁符号なし", ["JwCustomerDataId"] = "顧客番号", ["Biaochi"] = "縮尺", ["FloorName"] = "階", ["MarkBeam"] = "符号",
            ["DefaultBeamXHName"] = "梁の型番", ["KPillarType"] = "K柱の種類", ["MinimalStrategy"] = "最小穴あけ", ["LianjieCompentType"] = "BR8/VPL",
            ["CompanyName"] = "会社名", ["CompanyAddress"] = "住所", ["Contact"] = "担当者", ["Telephone"] = "電話",
            ["MaterialTypeName"] = "種類名", ["MaterialType"] = "区分", ["MaterialName"] = "材料名", ["GeneralTitle"] = "略称", ["MaterialParameter"] = "仕様",
            ["UnitPrice"] = "単価", ["UnitName"] = "単位", ["NumParameter"] = "数値", ["BeamWidth"] = "梁の幅", ["Remark"] = "備考",
            ["Amount"] = "金額", ["Number"] = "数量", ["BudgetItemName"] = "項目", ["ModelParm"] = "モデル",
            ["BeamCode"] = "梁番号", ["InitialBeamCode"] = "初期梁番号", ["IsDodaiShifted"] = "土台梁符号による繰り下げ", ["GongQu"] = "工区", ["BeamXHName"] = "型番",
            ["HasCsv"] = "CSV 出力", ["BaiFangGTBDistance"] = "G 端の距離", ["HasDroppedGExtraHole"] = "G 端追加穴の削除", ["Length"] = "長さ", ["XXLength"] = "芯長",
            ["Location"] = "位置", ["KongNum"] = "穴数", ["HoleType"] = "穴の種類", ["HasTop"] = "上", ["HasCenter"] = "中", ["HasBottom"] = "下", ["IsMachining"] = "加工",
            ["PickPrecision"] = "精度", ["JwScale"] = "縮尺", ["JwJianxi"] = "隙間", ["Gap200"] = "隙間（200 梁）", ["BeamParseColorNumber"] = "梁の色",
            ["BeamSplitParseColor"] = "分割の色", ["BeamPillarParseColor"] = "柱の色", ["PillarPenStyle"] = "柱の線種", ["SplitPenStyle"] = "分割の線種",
            ["NearSpliteMax"] = "分割の距離", ["BeamSymbolTextColorNumber"] = "梁符号の色", ["DownPillarColorNumber"] = "下階柱の色", ["LianjieColorNumber"] = "ブレースの色",
            ["LianjieParsingMethod"] = "ブレースの解析方法", ["PillarDrawingMethod"] = "柱の描き方", ["SplitDrawingMethod"] = "分割の描き方",
        };

        private readonly string _name;
        private readonly List<Change> _changes = new();
        private readonly Dictionary<Type, int> _deleted = new();

        public OperationBatch(string name) { _name = name; }

        public void Add(EntityState state, object entity, List<ValueChange>? values) => _changes.Add(new Change(state, entity, values));

        /// <summary>まとめて消した行（件数だけ。何を消した操作かは、一緒に Add した図面・工事で決まる）。</summary>
        public void AddDeleted(Type type, int count) => _deleted[type] = _deleted.GetValueOrDefault(type) + count;

        /// <summary>この操作で追加・削除した行、出力回数だけの変更なら false。</summary>
        public bool ShouldTouch(Type type, object id) =>
            !_changes.Any(c => c.Entity.GetType() == type && c.State != EntityState.Modified && Equals(Get(c.Entity, "Id"), id))
            && _changes.Any(c => c.State != EntityState.Modified || c.Values!.Any(v => v.Property != "ExportCount"));

        public JwOperationLog? Build(JwDataContext db)
        {
            var visible = _changes
                .Select(c => c.Values == null ? c : c with { Values = c.Values.Where(v => !Hidden.Contains(v.Property)).ToList() })
                .Where(c => c.Values == null || c.Values.Count > 0)
                .ToList();
            if (visible.Count == 0) return null;

            var log = new JwOperationLog();
            List<Change> main;
            if (Pick(visible, typeof(JwProjectMainData), EntityState.Deleted) is { Count: > 0 } deletedProjects) (main, log.Action) = (deletedProjects, "削除");
            else if (Pick(visible, typeof(JwProjectMainData), EntityState.Added) is { Count: > 0 } addedProjects) (main, log.Action) = (addedProjects, "追加");
            else if (Pick(visible, typeof(JwProjectSubData), EntityState.Deleted) is { Count: > 0 } deletedFloors) (main, log.Action) = (deletedFloors, "削除");
            else if (Pick(visible, typeof(JwProjectSubData), EntityState.Added) is { Count: > 0 } addedFloors)
                (main, log.Action) = (addedFloors, _name == ImportOperation ? "図面取込" : "追加");
            else
            {
                var type = Types.Select(t => t.Type).FirstOrDefault(t => visible.Any(c => c.Entity.GetType() == t)) ?? visible[0].Entity.GetType();
                main = visible.Where(c => c.Entity.GetType() == type).ToList();
                var states = main.Select(c => c.State).Distinct().ToList();
                log.Action = states.Count > 1 ? "変更" : states[0] switch { EntityState.Added => "追加", EntityState.Deleted => "削除", _ => "変更" };
            }

            var beams = LoadBeams(db, main);
            SetPlace(db, log, main, beams);

            string label = Label(main[0].Entity.GetType());
            log.Target = main.Count == 1 ? $"{label} {Name(main[0].Entity, beams)}".Trim() : $"{label} {main.Count}件";
            log.Detail = Describe(main, visible.Except(main).ToList(), beams, _deleted);
            return log;
        }

        private static List<Change> Pick(List<Change> changes, Type type, EntityState state) =>
            changes.Where(c => c.State == state && c.Entity.GetType() == type).ToList();

        private static string Describe(List<Change> main, List<Change> others, Dictionary<string, (string Code, string? FloorId)> beams,
            Dictionary<Type, int> deleted)
        {
            var lines = new List<string>();
            foreach (var c in main)
            {
                // 1 件だけの追加・削除は「対象」に名前が出ている
                if (c.Values == null && main.Count == 1) continue;
                string text = c.Values == null
                    ? (c.State == EntityState.Added ? "追加：" : "削除：") + Name(c.Entity, beams)
                    : (main.Count == 1 ? "" : Name(c.Entity, beams) + "　")
                      + string.Join("、", c.Values.Select(v => $"{Labels.GetValueOrDefault(v.Property, v.Property)}：{Format(v.Old)} → {Format(v.New)}"));
                lines.Add(text);
            }
            if (lines.Count > MaxLines)
            {
                int rest = lines.Count - MaxLines;
                lines.RemoveRange(MaxLines, rest);
                lines.Add($"ほか {rest} 件");
            }
            var groups = others.GroupBy(c => (Type: c.Entity.GetType(), c.State)).Select(g => (g.Key.Type, g.Key.State, Count: g.Count()))
                .Concat(deleted.Select(d => (Type: d.Key, State: EntityState.Deleted, Count: d.Value)))
                .OrderBy(g => Array.FindIndex(Types, t => t.Type == g.Type)).ThenBy(g => g.State)
                .Select(g => $"{Label(g.Type)} {g.Count}件{(g.State == EntityState.Modified ? "変更" : g.State == EntityState.Deleted ? "削除" : "")}")
                .ToList();
            if (groups.Count > 0) lines.Add(string.Join("、", groups));
            return string.Join("\n", lines);
        }

        /// <summary>穴・接続の親の梁（番号と階）。</summary>
        private Dictionary<string, (string Code, string? FloorId)> LoadBeams(JwDataContext db, List<Change> main)
        {
            var result = new Dictionary<string, (string, string?)>();
            var ids = main.Select(c => Get(c.Entity, "JwBeamDataId") as string).OfType<string>().Distinct().ToList();
            if (ids.Count == 0) return result;
            foreach (var b in _changes.Select(c => c.Entity).OfType<JwBeamData>()) result[b.Id] = (b.BeamCode, b.JwProjectSubDataId);
            var missing = ids.Where(i => !result.ContainsKey(i)).Take(100).ToList();
            if (missing.Count > 0)
                foreach (var b in db.JwBeamDatas.AsNoTracking().Where(b => missing.Contains(b.Id))
                             .Select(b => new { b.Id, b.BeamCode, b.JwProjectSubDataId }).ToList())
                    result[b.Id] = (b.BeamCode, b.JwProjectSubDataId);
            return result;
        }

        /// <summary>どの工事・どの階か（複数の階にまたがるときは工事だけ）。</summary>
        private void SetPlace(JwDataContext db, JwOperationLog log, List<Change> main, Dictionary<string, (string Code, string? FloorId)> beams)
        {
            var floorIds = main.Select(c => c.Entity is JwProjectSubData s ? s.Id
                    : Get(c.Entity, "JwProjectSubDataId") as string
                      ?? (Get(c.Entity, "JwBeamDataId") is string b && beams.TryGetValue(b, out var beam) ? beam.FloorId : null))
                .OfType<string>().Distinct().ToList();
            long? projectId = main.Select(c => c.Entity is JwProjectMainData p ? p.Id : Get(c.Entity, "JwProjectMainDataId") as long?).FirstOrDefault(i => i != null);

            if (floorIds.Count > 0)
            {
                string id = floorIds[0];
                var floor = _changes.Select(c => c.Entity).OfType<JwProjectSubData>().Where(s => s.Id == id)
                                .Select(s => new { s.FloorName, s.JwProjectMainDataId }).FirstOrDefault()
                            ?? db.JwProjectSubDatas.AsNoTracking().Where(s => s.Id == id)
                                .Select(s => new { s.FloorName, s.JwProjectMainDataId }).FirstOrDefault();
                projectId ??= floor?.JwProjectMainDataId;
                if (floorIds.Count == 1)
                {
                    log.FloorId = id;
                    log.FloorName = floor?.FloorName ?? "";
                }
            }
            if (projectId == null && Get(main[0].Entity, "JwBudgetMainDataId") is string budgetId)
                projectId = db.JwBudgetMainDatas.AsNoTracking().Where(b => b.Id == budgetId)
                    .Select(b => (long?)b.JwProjectMainDataId).FirstOrDefault();
            if (projectId is not { } pid) return;

            log.ProjectId = pid;
            log.ProjectName = _changes.Select(c => c.Entity).OfType<JwProjectMainData>().FirstOrDefault(p => p.Id == pid)?.ProjectName
                              ?? db.JwProjectMainDatas.AsNoTracking().Where(p => p.Id == pid).Select(p => p.ProjectName)
                                  .FirstOrDefault() ?? "";
        }

        private static string Label(Type type) => Types.FirstOrDefault(t => t.Type == type).Label ?? type.Name;

        private static string Name(object entity, Dictionary<string, (string Code, string? FloorId)> beams) => entity switch
        {
            JwProjectMainData p => p.ProjectName,
            JwProjectSubData s => s.FloorName ?? "",
            JwCustomerData c => c.CompanyName,
            JwCustDesignConstData c => c.JwCustomerData?.CompanyName ?? (c.JwCustomerDataId is { } id ? $"（顧客番号 {id}）" : ""),
            JwMaterialTypeData t => t.MaterialTypeName,
            JwMaterialData m => m.MaterialDescription,
            JwBudgetMainData b => b.ProjectName,
            JwBudgetSubData b => b.BudgetItemName,
            JwDodaiBeamCodeData d => d.BeamCode,
            JwBeamData b => b.BeamCode,
            JwPillarData p => p.PillarCode,
            JwLinkPartData l => l.BujianName,
            JwHoleData h => (beams.TryGetValue(h.JwBeamDataId, out var beam) ? $"（梁 {beam.Code}）" : "") + $"{h.HoleType}",
            _ => "",
        } ?? "";

        private static object? Get(object entity, string property) => entity.GetType().GetProperty(property)?.GetValue(entity);

        private static string Format(object? value)
        {
            string text = value switch
            {
                null => "",
                bool b => b ? "はい" : "いいえ",
                double d => d.ToString("0.###", CultureInfo.InvariantCulture),
                decimal d => d.ToString("0.####", CultureInfo.InvariantCulture),
                DateTime t => t.ToString("yyyy/MM/dd HH:mm"),
                Point p => $"({p.X:0.#}, {p.Y:0.#})",
                _ => value.ToString() ?? "",
            };
            return text.Length == 0 ? "（空）" : JwDataContext.Cut(text, 100);
        }
    }
}
