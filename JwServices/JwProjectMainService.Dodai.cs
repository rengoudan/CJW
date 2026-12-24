using JwCore;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;

namespace JwServices
{
    /// <summary>
    /// 2026年12月10日 土台梁符号。
    ///   ・工事ごとの土台梁符号の読み書き（同じ基準は尾字母が最大の 1 つだけ保存。BeamCodeRules.Consolidate）
    ///   ・図面取り込み前の確認：土台梁符号がある、または「土台梁符号なし（確認済み）」なら取り込める
    ///   ・梁番号の一括付け直し：顺延前の初期梁符号（RawInitialBeamCode）から土台梁符号で顺延し直し、最終梁符号を付け直す
    /// </summary>
    public partial class JwProjectMainService
    {
        /// <summary>土台梁符号の状態（取り込み可否の判定用）</summary>
        public sealed record DodaiStatus(int CodeCount, bool NoDodaiBeamCode)
        {
            public bool CanImport => CodeCount > 0 || NoDodaiBeamCode;
        }

        public async Task<List<string>> GetDodaiBeamCodesAsync(long mainId) =>
            context.JwDodaiBeamCodeDatas.AsNoTracking()
                .Where(d => d.JwProjectMainDataId == mainId)
                .OrderBy(d => d.SortNo)
                .Select(d => d.BeamCode)
                .ToList();

        public async Task<DodaiStatus> GetDodaiStatusAsync(long mainId)
        {
            int count = context.JwDodaiBeamCodeDatas.AsNoTracking().Count(d => d.JwProjectMainDataId == mainId);
            bool none = context.JwProjectMainDatas.AsNoTracking().Where(m => m.Id == mainId).Select(m => m.NoDodaiBeamCode).FirstOrDefault();
            return new DodaiStatus(count, none);
        }

        /// <summary>
        /// 土台梁符号を保存（全件入れ替え）。codes は BeamCodeRules.Consolidate 済みのものを渡す。
        /// 戻り値：内容が変わったか（変わって、かつ解析済みの階があれば梁番号の付け直しを勧める）。
        /// </summary>
        public Task<bool> SaveDodaiBeamCodesAsync(long mainId, IReadOnlyList<string> codes, bool noDodaiBeamCode) =>
            WriteAsync(async () =>
            {
                if (IsSqlServer) LockExistingProject(mainId); // 同時に登録すると二重になる
                var old = await GetAllAsync<JwDodaiBeamCodeData>(d => d.JwProjectMainDataId == mainId);
                var oldCodes = old.OrderBy(d => d.SortNo).Select(d => d.BeamCode).ToList();
                bool changed = !oldCodes.OrderBy(c => c, StringComparer.Ordinal)
                    .SequenceEqual(codes.OrderBy(c => c, StringComparer.Ordinal), StringComparer.Ordinal);

                if (changed)
                {
                    context.JwDodaiBeamCodeDatas.RemoveRange(old);
                    for (int i = 0; i < codes.Count; i++)
                        context.JwDodaiBeamCodeDatas.Add(new JwDodaiBeamCodeData { JwProjectMainDataId = mainId, BeamCode = codes[i], SortNo = i });
                }

                var main = await GetByIdAsync<JwProjectMainData>(mainId);
                if (main != null) main.NoDodaiBeamCode = codes.Count == 0 && noDodaiBeamCode;

                context.SaveChanges();
                return changed;
            });

        /// <summary>解析済みの階の数（土台梁符号を変えたあと、付け直しを勧めるかの判定用）</summary>
        public async Task<int> GetParsedFloorCountAsync(long mainId) =>
            context.JwProjectSubDatas.AsNoTracking().Count(s => s.JwProjectMainDataId == mainId);

        public Task UnifyBeamCode(long mainid) => WriteAsync(() => UnifyBeamCodeCore(mainid));

        /// <summary>
        /// 工事全体の梁番号を付け直す。
        /// 2026年12月10日 土台梁符号で顺延し直してから、解析時と同じ規則（BeamCodeRules.Assign）で付ける。
        /// （以前は解析時と付け方が違っていた：同形状のみでも末尾 A を外さない、"+" 付きも A から付ける）
        /// 初期梁符号が空の古いデータ（2026年4月より前の解析）は付け直さない（以前は空の符号どうしで 1 組にまとめて A,B… を付けていた）。
        /// </summary>
        private async Task UnifyBeamCodeCore(long mainid)
        {
            if (IsSqlServer) LockExistingProject(mainid);
            var subIds = context.JwProjectSubDatas.Where(p => p.JwProjectMainDataId == mainid).Select(s => s.Id).ToList();
            var beams = (await GetAllAsync<JwBeamData>(p => subIds.Contains(p.JwProjectSubDataId)))
                .Where(b => !string.IsNullOrEmpty(b.InitialBeamCode) || !string.IsNullOrEmpty(b.RawInitialBeamCode)).ToList();
            var reserved = BeamCodeRules.BuildReserved(await GetDodaiBeamCodesAsync(mainid));

            foreach (var b in beams)
            {
                // 旧データは RawInitialBeamCode が空（顺延していない）→ InitialBeamCode が元の値
                if (string.IsNullOrEmpty(b.RawInitialBeamCode)) b.RawInitialBeamCode = b.InitialBeamCode;
                b.InitialBeamCode = BeamCodeRules.Shift(b.RawInitialBeamCode, reserved, out var shifted);
                b.IsDodaiShifted = shifted;
            }
            BeamCodeRules.Assign(beams, b => b.InitialBeamCode, b => b.IsDodaiShifted, b => b.BeamSignature, (b, code) => b.BeamCode = code);
            context.SaveChanges();
        }
    }
}
