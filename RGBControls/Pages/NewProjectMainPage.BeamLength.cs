using JwCore;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月21日 階ごとの梁全長の合計（梁の長さ Length の合計。梁統計の「総長」と同じ数え方）。
    /// ・階一覧の「梁全長(m)」「200×100(m)」「200×200(m)」列（幅は梁の WidthType。CSV の鋼材名と同じ判定）
    /// ・階一覧の見出しに「2F 123.45 m・3F …・合計 …」
    /// 表示のみ（読み取りのみ。解析・出力は変えない）。
    /// </summary>
    public partial class NewProjectMainPage
    {
        /// <summary>階（JwProjectSubData.Id）→ 梁全長 mm。</summary>
        private Dictionary<string, FloorBeamLength> _floorBeamMm = new();

        /// <summary>選んでいる工事の階ごとの梁全長を読み直す。</summary>
        private async Task LoadFloorBeamLengthsAsync()
        {
            try
            {
                _floorBeamMm = _selectedMainData == null
                    ? new Dictionary<string, FloorBeamLength>()
                    : await JwProjectMainService.GetFloorBeamLengthsAsync(_selectedMainData.Id);
            }
            catch (Exception ex)
            {
                _floorBeamMm = new Dictionary<string, FloorBeamLength>();
                JwLogging.AppLog.Warn(ex, "階ごとの梁全長を集計できません");
            }
        }

        private static string Meters(double mm) => (mm / 1000.0).ToString("#,0.00");

        private object? RenderFloorBeamLength(object? value, object record, int rowIndex) =>
            record is JwProjectSubData sub && _floorBeamMm.TryGetValue(sub.Id, out var l) ? Meters(l.Total) : "";

        private object? RenderFloorBeamLength100(object? value, object record, int rowIndex) =>
            record is JwProjectSubData sub && _floorBeamMm.TryGetValue(sub.Id, out var l) ? Meters(l.W100) : "";

        private object? RenderFloorBeamLength200(object? value, object record, int rowIndex) =>
            record is JwProjectSubData sub && _floorBeamMm.TryGetValue(sub.Id, out var l) ? Meters(l.W200) : "";

        /// <summary>見出し用「梁全長 2F 123.45 m・3F 98.76 m・合計 222.21 m」（階の並びは表と同じ）。</summary>
        private string FloorBeamLengthText(List<JwProjectSubData> floors)
        {
            var parts = floors.Where(f => _floorBeamMm.ContainsKey(f.Id))
                              .Select(f => $"{f.FloorName} {Meters(_floorBeamMm[f.Id].Total)} m").ToList();
            if (parts.Count == 0) return "";
            var all = floors.Where(f => _floorBeamMm.ContainsKey(f.Id)).Select(f => _floorBeamMm[f.Id]).ToList();
            string total = parts.Count > 1 ? $"・合計 {Meters(all.Sum(x => x.Total))} m" : "";
            return "　梁全長 " + string.Join("・", parts) + total
                 + $"（200×100 {Meters(all.Sum(x => x.W100))} m・200×200 {Meters(all.Sum(x => x.W200))} m）";
        }
    }
}
