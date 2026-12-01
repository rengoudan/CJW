using JwCore;
using JwData;
using JwServices;
using JwShapeCommon;
using JwShapeCommon.Jwbase;
using NPOI.POIFS.Crypt.Dsig;
using Sunny.UI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace RGBJWMain.Forms
{
    public partial class CustomerDesignSetting : Base
    {
        public CustomerDesignSetting()
        {
            InitializeComponent();
        }
        private JwCustomerData? JwCustomer = null!;

        private JwCustDesignConstData? jwCustDesignConstData = null!;

        public JwqitaService jwqitaService => ServiceFactory.GetInstance().CreateJwqitaService();

        public CustomerDesignSetting(JwCustomerData customerData)
        {
            InitializeComponent();
            this.JwCustomer = customerData;
            this.uiMarkLabel6.Visible = false;
            this.uiTextBox1.Visible = false;  
        }

        private bool isloadbyparse = false;

        private string _path = "";
        private JwProjectPathModel? propn = new();

        public CustomerDesignSetting(JwProjectPathModel customerData)
        {
            InitializeComponent();
            if (customerData.MainData.JwCustomerDataId.HasValue)
            {
                // 2026年11月29日 ナビゲーションが読み込まれていないと顧客設定の読み込み・保存が黙って飛ばされるため、
                // この画面で使うのは Id だけなので外部キーから補う
                this.JwCustomer = customerData.MainData.JwCustomerData
                    ?? new JwCustomerData { Id = customerData.MainData.JwCustomerDataId.Value };
            }
            isloadbyparse = true;
            _path = customerData.Path;
            propn = customerData;
        }



        //protected override void OnLoad(EventArgs e)
        //{
        //    base.OnLoad(e);
        //    List<JwColor> ls = JwFileConsts.GetJwColors();
        //    List<JwPenStyle> ps = JwFileConsts.GetJwPenStyles();

        //    uiCbBeamcolor.DataSource = ls;
        //    uiCbBeamcolor.DisplayMember = "JwColorName";
        //    uiCbBeamcolor.ValueMember = "ColorNumber";

        //    uiCbTextColor.DataSource = ls;
        //    uiCbTextColor.DisplayMember = "JwColorName";
        //    uiCbTextColor.ValueMember = "ColorNumber";

        //    uiCbpillarcolor.DataSource = ls;
        //    uiCbpillarcolor.DisplayMember = "JwColorName";
        //    uiCbpillarcolor.ValueMember = "ColorNumber";

        //    uiCbSplitcolor.DataSource = ls;
        //    uiCbSplitcolor.DisplayMember = "JwColorName";
        //    uiCbSplitcolor.ValueMember = "ColorNumber";

        //    uiComboBox2.DataSource = ps;
        //    uiComboBox2.DisplayMember = "JwPenStyleName";
        //    uiComboBox2.ValueMember = "StyleNumber";

        //    uiComboBox1.DataSource = ps;
        //    uiComboBox1.DisplayMember = "JwPenStyleName";
        //    uiComboBox1.ValueMember = "StyleNumber";
        //    //if (JwCustomer != null)
        //    //{
        //    //    var z= dbContext?.JwCustDesignConstDatas.ToList().Find(t => t.JwCustomerDataId == JwCustomer.Id);
        //    //    if(z != null)
        //    //    {
        //    //        jwCustDesignConstData = z;
        //    //        uiCbBeamcolor.SelectedValue = z.BeamParseColorNumber;
        //    //        uiCbTextColor.SelectedValue = z.BeamSymbolTextColorNumber;
        //    //        uiCbSplitcolor.SelectedValue = z.BeamSplitParseColor;
        //    //        uiComboBox2.SelectedValue = z.PillarPenStyle;
        //    //        uiComboBox1.SelectedValue = z.SplitPenStyle;
        //    //        uiNearSpliteMax.Value= z.NearSpliteMax;
        //    //    }
        //    //}

        //}

        /// <summary>
        /// 2026年3月17日添加的kpillartype 不保存了
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void uiButton1_Click(object sender, EventArgs e)
        {
            // 2026年11月22日 階名の重複は解析前に確認する（CustomerDesignSetting.Import.cs）
            if (!SkipFloorCheck && !await CheckFloorNameAsync()) return;
            if (!PersistSettings)
            {
                // 2026年11月29日 自動解析：設定は解析にだけ使い、顧客設定への保存は解析結果の「保存」時に行う（CustomerDesignSetting.AutoParse.cs）
                PendingSettings = BuildSettingsData();
            }
            else if (JwCustomer != null && jwCustDesignConstData == null)
            {
                if (jwCustDesignConstData == null)
                {
                    JwCustDesignConstData data = new JwCustDesignConstData();
                    var z = uiCbBeamcolor.SelectedItem as JwColor;
                    data.BeamParseColorNumber = z.ColorNumber;
                    var z1 = uiCbTextColor.SelectedItem as JwColor;
                    data.BeamSymbolTextColorNumber = z1.ColorNumber;
                    var z2 = uiCbSplitcolor.SelectedItem as JwColor;
                    data.BeamSplitParseColor = z2.ColorNumber;
                    var z3 = uiCbpillarcolor.SelectedItem as JwColor;
                    data.BeamPillarParseColor = z3.ColorNumber;
                    var z4 = uiComboBox2.SelectedItem as JwPenStyle;
                    data.PillarPenStyle = z4.StyleNumber;
                    var z5 = uiComboBox1.SelectedItem as JwPenStyle;
                    data.SplitPenStyle = z5.StyleNumber;
                    data.NearSpliteMax = uiNearSpliteMax.Value;
                    var  z6=uidownpillarcolor.SelectedItem as JwColor;
                    data.DownPillarColorNumber = z6.ColorNumber;

                    var z7 = uiComboBox4.SelectedItem as JwColor;
                    data.LianjieColorNumber = z7.ColorNumber;
                    if (JwCustomer != null)
                    {
                        data.JwCustomerDataId = JwCustomer.Id;
                    }
                    data.LianjieParsingMethod = (LianjieParsingMethod)uiComboBox5.SelectedValue;
                    data.PillarDrawingMethod= (PillarDrawingMethod)uiComboBox6.SelectedValue;
                    data.SplitDrawingMethod = (PillarDrawingMethod)ucbfgm.SelectedValue;
                    data.LianjieCompentType = (LianjieCompentType)lianjiecompenttypecbb.SelectedValue;
                    data.Gap200 = uiGap200.Value;
                    await jwqitaService.AddJwCustDesignConstDataAsync(data);
                }
                else
                {
                    var z = uiCbBeamcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamParseColorNumber = z.ColorNumber;
                    var z1 = uiCbTextColor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamSymbolTextColorNumber = z1.ColorNumber;
                    var z2 = uiCbSplitcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamSplitParseColor = z2.ColorNumber;
                    var z3 = uiCbpillarcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamPillarParseColor = z3.ColorNumber;
                    var z4 = uiComboBox2.SelectedItem as JwPenStyle;
                    jwCustDesignConstData.PillarPenStyle = z4.StyleNumber;
                    var z5 = uiComboBox1.SelectedItem as JwPenStyle;
                    jwCustDesignConstData.SplitPenStyle = z5.StyleNumber;
                    jwCustDesignConstData.NearSpliteMax = uiNearSpliteMax.Value;

                    var z6 = uidownpillarcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.DownPillarColorNumber = z6.ColorNumber;


                    var z7 = uiComboBox4.SelectedItem as JwColor;
                    jwCustDesignConstData.LianjieColorNumber = z7.ColorNumber;
                    jwCustDesignConstData.LianjieParsingMethod = (LianjieParsingMethod)uiComboBox5.SelectedValue;
                    jwCustDesignConstData.PillarDrawingMethod = (PillarDrawingMethod)uiComboBox6.SelectedValue;
                    jwCustDesignConstData.SplitDrawingMethod = (PillarDrawingMethod)ucbfgm.SelectedValue;
                    if (JwCustomer != null)
                    {
                        jwCustDesignConstData.JwCustomerDataId = JwCustomer.Id;
                    }
                    jwCustDesignConstData.LianjieCompentType = (LianjieCompentType)lianjiecompenttypecbb.SelectedValue;
                    jwCustDesignConstData.Gap200 = uiGap200.Value;
                    await jwqitaService.UpdateJwCustDesignConstDataAsync(jwCustDesignConstData);
                }
            }
            else
            {
                if(JwCustomer != null)
                {
                    var z = uiCbBeamcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamParseColorNumber = z.ColorNumber;
                    var z1 = uiCbTextColor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamSymbolTextColorNumber = z1.ColorNumber;
                    var z2 = uiCbSplitcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamSplitParseColor = z2.ColorNumber;
                    var z3 = uiCbpillarcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.BeamPillarParseColor = z3.ColorNumber;
                    var z4 = uiComboBox2.SelectedItem as JwPenStyle;
                    jwCustDesignConstData.PillarPenStyle = z4.StyleNumber;
                    var z5 = uiComboBox1.SelectedItem as JwPenStyle;
                    jwCustDesignConstData.SplitPenStyle = z5.StyleNumber;
                    jwCustDesignConstData.NearSpliteMax = uiNearSpliteMax.Value;

                    var z6 = uidownpillarcolor.SelectedItem as JwColor;
                    jwCustDesignConstData.DownPillarColorNumber = z6.ColorNumber;

                    var z7 = uiComboBox4.SelectedItem as JwColor;
                    jwCustDesignConstData.LianjieColorNumber = z7.ColorNumber;

                    jwCustDesignConstData.LianjieParsingMethod = (LianjieParsingMethod)uiComboBox5.SelectedValue;
                        jwCustDesignConstData.PillarDrawingMethod = (PillarDrawingMethod)uiComboBox6.SelectedValue;
                    jwCustDesignConstData.SplitDrawingMethod=(PillarDrawingMethod)ucbfgm.SelectedValue;
                    jwCustDesignConstData.LianjieCompentType = (LianjieCompentType)lianjiecompenttypecbb.SelectedValue;
                    jwCustDesignConstData.Gap200 = uiGap200.Value;
                    if (JwCustomer != null)
                    {
                        jwCustDesignConstData.JwCustomerDataId = JwCustomer.Id;
                    }
                    await jwqitaService.UpdateJwCustDesignConstDataAsync(jwCustDesignConstData);
                }
            }
            //if ((int)uiCbBeamcolor.SelectedValue != -1)
            //{
                
            //}
            JwFileConsts.BeamParseColor = uiCbBeamcolor.SelectedItem as JwColor;
            //if ((int)uiCbTextColor.SelectedValue != -1)
            //{

            //}
            JwFileConsts.BeamSymbolTextColor = uiCbTextColor.SelectedItem as JwColor;
            //if ((int)uiCbSplitcolor.SelectedValue != -1)
            //{

            //}
            JwFileConsts.BeamSplitParseColor = uiCbSplitcolor.SelectedItem as JwColor;
            //if ((int)uiCbpillarcolor.SelectedValue != -1)
            //{

            //}
            JwFileConsts.BeamPillarParseColor = uiCbpillarcolor.SelectedItem as JwColor;
            //if ((int)uiComboBox2.SelectedValue != -1)
            //{

            //}
            JwFileConsts.PillarPenStyle = uiComboBox2.SelectedItem as JwPenStyle;

            //if ((int)uiComboBox1.SelectedValue != -1)
            //{

            //}
            JwFileConsts.SplitPenStyle = uiComboBox1.SelectedItem as JwPenStyle;
            //if ((int)uidownpillarcolor.SelectedValue != -1){

            //}
            var qq = uidownpillarcolor.SelectedItem as JwColor;
            JwFileConsts.BRParseColore = qq.ColorNumber;
            //if ((int)uiComboBox4.SelectedValue != -1)
            //{


            //}
            JwFileConsts.LianjieParseColor = uiComboBox4.SelectedItem as JwColor;

            JwFileConsts.NearSpliteMax = uiNearSpliteMax.Value;
            propn.FloorName = uiTextBox1.Text;
            // 2026年12月1日 材料（梁の型番）は解析設定では選ばない。幅 100/200 だけ記録し、予算作成時に型番を選ぶ
            JwFileConsts.Gjianju200 = uiGap200.Value;
            JwFileConsts.MaxBeamScope = JwFileConsts.DefaultMaxBeamScope + uiDoubleUpDown1.Value; // 2026年11月29日 基準値に足す（確定のたびに累積しない）

            JwFileConsts.LianjieParsingMethod= (LianjieParsingMethod)uiComboBox5.SelectedValue;
            JwFileConsts.PillarDrawingMethod = (PillarDrawingMethod)uiComboBox6.SelectedValue;

            //2026年6月10日
            JwFileConsts.SpliteDrawingMethod=(PillarDrawingMethod)ucbfgm.SelectedValue;
            JwFileConsts.Ktype= (KPillarType)uiComboBox7.SelectedValue;
            // 2026年12月1日 自動解析（PersistSettings=false）では Ktype を K柱の間隔から判定する（JwFileHandle.InferKPillarType）
            JwFileConsts.KtypeAuto = !PersistSettings;

            JwFileConsts.EWaiKongColor=uiComboBox8.SelectedItem as JwColor;
            JwFileConsts.LjCompentType=(LianjieCompentType) lianjiecompenttypecbb.SelectedValue;
            JwFileConsts.MinimalStrategy = uiSwitch1.Active;
            ApplyExperimentalOptions(); // 2026年11月21日 退化矩形を除外（試験）
            DialogResult = DialogResult.OK;
        }

        private async void CustomerDesignSetting_Load(object sender, EventArgs e)
        {
            //base.OnLoad(e);
            AddExperimentalOptions(); // 2026年11月21日 见 CustomerDesignSetting.Experimental.cs
            dbContext = ContextFactory.GetContext();
            List<JwColor> ls = JwFileConsts.GetJwColors();
            List<JwPenStyle> ps = JwFileConsts.GetJwPenStyles();

            uiCbBeamcolor.DataSource = ls;
            uiCbBeamcolor.DisplayMember = "JwColorName";
            uiCbBeamcolor.ValueMember = "ColorNumber";

            uiCbTextColor.DataSource = ls;
            uiCbTextColor.DisplayMember = "JwColorName";
            uiCbTextColor.ValueMember = "ColorNumber";

            uidownpillarcolor.DataSource = ls;
            uidownpillarcolor.DisplayMember = "JwColorName";
            uidownpillarcolor.ValueMember = "ColorNumber";

            uiCbpillarcolor.DataSource = ls;
            uiCbpillarcolor.DisplayMember = "JwColorName";
            uiCbpillarcolor.ValueMember = "ColorNumber";

            uiCbSplitcolor.DataSource = ls;
            uiCbSplitcolor.DisplayMember = "JwColorName";
            uiCbSplitcolor.ValueMember = "ColorNumber";

            uiComboBox2.DataSource = ps;
            uiComboBox2.DisplayMember = "JwPenStyleName";
            uiComboBox2.ValueMember = "StyleNumber";

            uiComboBox1.DataSource = ps;
            uiComboBox1.DisplayMember = "JwPenStyleName";
            uiComboBox1.ValueMember = "StyleNumber";

            uiComboBox4.DataSource = ls;
            uiComboBox4.DisplayMember = "JwColorName";
            uiComboBox4.ValueMember = "ColorNumber";
            var items = Enum.GetValues(typeof(LianjieParsingMethod))
                .Cast<LianjieParsingMethod>()
                .Select(e => new { Text = e.GetDescription(), Value = e })
                .ToList();
            uiComboBox5.DataSource = items;
            uiComboBox5.DisplayMember = "Text";
            uiComboBox5.ValueMember = "Value";
            //PillarDrawingMethod
            uiComboBox6.DataSource = Enum.GetValues(typeof(PillarDrawingMethod));
            uiComboBox7.DataSource = Enum.GetValues(typeof(KPillarType));

            ucbfgm.DataSource = Enum.GetValues(typeof(PillarDrawingMethod));

            uiComboBox8.DataSource = ls;
            uiComboBox8.DisplayMember = "JwColorName";
            uiComboBox8.ValueMember = "ColorNumber";

            lianjiecompenttypecbb.DataSource = Enum.GetValues(typeof(LianjieCompentType));

            if (JwCustomer != null)
            {
                var z =await jwqitaService.FindCustDesignConstData(t => t.JwCustomerDataId == JwCustomer.Id);
                if (z != null)
                {
                    jwCustDesignConstData = z;
                    uiCbBeamcolor.SelectedValue = z.BeamParseColorNumber;
                    uiCbTextColor.SelectedValue = z.BeamSymbolTextColorNumber;
                    uiCbpillarcolor.SelectedValue = z.BeamPillarParseColor;
                    uiCbSplitcolor.SelectedValue = z.BeamSplitParseColor;
                    uiComboBox2.SelectedValue = z.PillarPenStyle;
                    uiComboBox1.SelectedValue = z.SplitPenStyle;
                    uiNearSpliteMax.Value = z.NearSpliteMax;
                    uidownpillarcolor.SelectedValue = z.DownPillarColorNumber;
                    uiComboBox4.SelectedValue = z.LianjieColorNumber;
                    uiComboBox5.SelectedValue = z.LianjieParsingMethod;
                    uiComboBox6.SelectedItem = z.PillarDrawingMethod;
                    ucbfgm.SelectedItem = z.SplitDrawingMethod;
                    uiGap200.Value = z.Gap200;
                }
            }
            if (isloadbyparse)
            {
                uiTextBox1.Visible = true;
                uiMarkLabel6.Visible = true;

                string floorname = Path.GetFileNameWithoutExtension(_path);
                propn.FloorName = floorname;
                uiTextBox1.Text= floorname;
            }
            AfterSettingsLoaded(); // 2026年11月22日 CustomerDesignSetting.Import.cs（簡易確認からの自動確定など）

           

        }
    }
}
