using JwCore;
using JwServices;
using JwShapeCommon.Jwbase;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年11月29日 「開いたらすぐ解析」の流れ（FileParseForm.AutoImport.cs）から使う追加。
    /// ・PersistSettings=false：「保存」で JwFileConsts への反映（＝今回の解析に使う設定）だけ行い、顧客設定は書き込まない。
    ///   書き込む内容は PendingSettings に残し、解析結果を保存したときに SaveCustomerSettingsAsync で保存する
    ///   （結果を確かめずに推定値が顧客設定に残らないように）。
    /// ・SkipFloorCheck=true：階名の重複確認をここでしない（解析画面の「保存」で確認し、その場で階名を直せる）。
    /// </summary>
    public partial class CustomerDesignSetting
    {
        public bool PersistSettings { get; set; } = true;

        public bool SkipFloorCheck { get; set; }

        /// <summary>PersistSettings=false で確定したときの、顧客設定として保存する内容（顧客が無い工事では JwCustomerDataId が null）。</summary>
        public JwCustDesignConstData? PendingSettings { get; private set; }

        /// <summary>画面の選択から顧客設定のデータを作る（「保存」で DB に書く項目と同じ）。</summary>
        private JwCustDesignConstData BuildSettingsData() => new JwCustDesignConstData
            {
                JwCustomerDataId = JwCustomer?.Id,
                BeamParseColorNumber = (uiCbBeamcolor.SelectedItem as JwColor)?.ColorNumber ?? -1,
                BeamSymbolTextColorNumber = (uiCbTextColor.SelectedItem as JwColor)?.ColorNumber ?? -1,
                BeamSplitParseColor = (uiCbSplitcolor.SelectedItem as JwColor)?.ColorNumber ?? -1,
                BeamPillarParseColor = (uiCbpillarcolor.SelectedItem as JwColor)?.ColorNumber ?? -1,
                PillarPenStyle = (uiComboBox2.SelectedItem as JwPenStyle)?.StyleNumber ?? -1,
                SplitPenStyle = (uiComboBox1.SelectedItem as JwPenStyle)?.StyleNumber ?? -1,
                NearSpliteMax = uiNearSpliteMax.Value,
                DownPillarColorNumber = (uidownpillarcolor.SelectedItem as JwColor)?.ColorNumber ?? -1,
                LianjieColorNumber = (uiComboBox4.SelectedItem as JwColor)?.ColorNumber ?? -1,
                LianjieParsingMethod = (LianjieParsingMethod)uiComboBox5.SelectedValue,
                PillarDrawingMethod = (PillarDrawingMethod)uiComboBox6.SelectedValue,
                SplitDrawingMethod = (PillarDrawingMethod)ucbfgm.SelectedValue,
                LianjieCompentType = (LianjieCompentType)lianjiecompenttypecbb.SelectedValue,
                Gap200 = uiGap200.Value,
            };

        /// <summary>顧客設定として保存する項目を写す（uiButton1_Click で DB に書いている項目と同じ）。</summary>
        public static void CopySettings(JwCustDesignConstData from, JwCustDesignConstData to)
        {
            to.BeamParseColorNumber = from.BeamParseColorNumber;
            to.BeamSymbolTextColorNumber = from.BeamSymbolTextColorNumber;
            to.BeamSplitParseColor = from.BeamSplitParseColor;
            to.BeamPillarParseColor = from.BeamPillarParseColor;
            to.PillarPenStyle = from.PillarPenStyle;
            to.SplitPenStyle = from.SplitPenStyle;
            to.NearSpliteMax = from.NearSpliteMax;
            to.DownPillarColorNumber = from.DownPillarColorNumber;
            to.LianjieColorNumber = from.LianjieColorNumber;
            to.LianjieParsingMethod = from.LianjieParsingMethod;
            to.PillarDrawingMethod = from.PillarDrawingMethod;
            to.SplitDrawingMethod = from.SplitDrawingMethod;
            to.LianjieCompentType = from.LianjieCompentType;
            to.Gap200 = from.Gap200;
        }

        /// <summary>PendingSettings を顧客設定として保存する（既にあれば更新、無ければ追加）。顧客の無い工事では何もしない。</summary>
        public static async Task SaveCustomerSettingsAsync(JwCustDesignConstData pending)
        {
            if (pending.JwCustomerDataId is not long cid) return;
            var service = ServiceFactory.GetInstance().CreateJwqitaService();
            var existing = await service.FindCustDesignConstData(t => t.JwCustomerDataId == cid);
            if (existing == null)
            {
                var data = new JwCustDesignConstData { JwCustomerDataId = cid };
                CopySettings(pending, data);
                await service.AddJwCustDesignConstDataAsync(data);
            }
            else
            {
                CopySettings(pending, existing);
                await service.UpdateJwCustDesignConstDataAsync(existing);
            }
            JwLogging.AppLog.Info("解析結果の保存に合わせて顧客の解析設定を保存 customer={Customer} 梁 lc{Beam} 柱 lc{Pillar}/{PillarMethod} 継手 lc{Split}/{SplitMethod} 下階柱 lc{Down} ブレース lc{Lianjie} 文字 lc{Text}",
                cid, pending.BeamParseColorNumber, pending.BeamPillarParseColor, pending.PillarDrawingMethod, pending.BeamSplitParseColor,
                pending.SplitDrawingMethod, pending.DownPillarColorNumber, pending.LianjieColorNumber, pending.BeamSymbolTextColorNumber);
        }
    }
}
