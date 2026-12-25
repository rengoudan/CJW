using JwShapeCommon;
using Microsoft.EntityFrameworkCore;

namespace JwServices
{
    /// <summary>2026年12月26日 梁 1 本の JWW 出力の標題欄（BeamFrameDrawing）に書く内容を集める。読み取りだけ。</summary>
    public partial class JwProjectMainService
    {
        /// <summary>保存済みの梁の工事名・階名・モジュールと、工事全体の同じ梁符号の梁。未保存の梁なら null。</summary>
        public BeamFrameInfo? GetBeamFrameInfo(string? beamId, string beamCode)
        {
            if (string.IsNullOrEmpty(beamId)) return null;
            var floor = context.JwBeamDatas.AsNoTracking().Where(b => b.Id == beamId)
                .Select(b => new
                {
                    b.JwProjectSubData.FloorName,
                    b.JwProjectSubData.KPillarType,
                    b.JwProjectSubData.JwProjectMainDataId,
                    b.JwProjectSubData.JwProjectMainData.ProjectName,
                })
                .FirstOrDefault();
            if (floor == null) return null;

            var same = context.JwBeamDatas.AsNoTracking()
                .Where(b => b.JwProjectSubData.JwProjectMainDataId == floor.JwProjectMainDataId && b.BeamCode == beamCode && !b.IsParentBeam)
                .Select(b => new { b.JwProjectSubData.FloorName, b.GongQu })
                .ToList();
            return new BeamFrameInfo
            {
                ProjectName = floor.ProjectName ?? "",
                FloorName = floor.FloorName ?? "",
                BeamCode = beamCode,
                Module = (int)floor.KPillarType is var k && k > 0 ? k : null,
                SameCodeBeams = same.Select(b => (b.FloorName ?? "", b.GongQu ?? "")).ToList(),
            };
        }
    }
}
