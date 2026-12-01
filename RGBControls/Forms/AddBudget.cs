using JwCore;
using RGBControls.Classes;
using JwData;
using JwServices;
using NPOI.HSSF.Record;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RGBJWMain.Forms
{
    public partial class AddBudget : Base
    {
        public AddBudget()
        {
            InitializeComponent();
        }

        private JwBudgetMainData jwBudgetMainData;

        public JwqitaService jwqitaService => ServiceFactory.GetInstance().CreateJwqitaService();

        public AddBudget(JwBudgetMainData maindata)
        {
            InitializeComponent();
            jwBudgetMainData = maindata;
        }

        private void AddBudget_Load(object sender, EventArgs e)
        {
            //dbContext = ContextFactory.GetContext();
            //this.dbContext.Database.EnsureCreated();

            
            //this.bindingSource1.DataSource=this.dbContext.JwMaterialDatas.Local.ToBindingList();
            var lst = jwqitaService.GetMaterialData();
            lst.Add(new JwMaterialData { Id = "-1", MaterialName = "予算項目を選択", MaterialParameter = "" });
            _materials = lst;
            foreach (var m in lst) uiComboBox1.Items.Add(m.MaterialDescription ?? "");
            uiComboBox1.SelectedIndex = lst.Count - 1; // 「予算項目を選択」（末尾）
            uiComboBox1.SelectedIndexChanged += (s, ev) => uiComboBox1_SelectedIndexChanged(s, EventArgs.Empty);
            uiMarkLabel1.Visible = false;
            uiMarkLabel2.Visible = false;
        }

        /// <summary>AntdUI.Select の選択肢（工事の材料一覧と同じ順）。</summary>
        private List<JwMaterialData> _materials = new();

        private void uiComboBox1_SelectedIndexChanged(object sender, EventArgs e)
        {
            int i = uiComboBox1.SelectedIndex;
            if (i < 0 || i >= _materials.Count) return;
            var sdata = _materials[i];
            if (sdata.Id != "-1")
            {
                //UiMsg.ShowSuccess(sdata.MaterialDescription);
                uiMarkLabel1.Visible = true;
                uiMarkLabel2.Visible = true;
                uiLabel1.Text = sdata.UnitName;
                uiLabel2.Text = sdata.UnitPrice.ToString();
                isselecteditem = true;
                jwMaterial = sdata;
            }
        }

        private bool isselecteditem = false;
        private JwMaterialData jwMaterial;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void uiSymbolButton1_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(uiTextBox1.Text))
            {
                string nr=uiTextBox1.Text;
                if (decimal.TryParse(nr, out _) && isselecteditem)
                {
                    decimal sl=Convert.ToDecimal(nr);
                    saveNewBudget(sl);
                    this.DialogResult = DialogResult.OK;
                }
                else
                {
                    UiMsg.ShowError("正しい番号を入力してください");
                    uiTextBox1.Focus();
                }
            }
        }

        private void saveNewBudget(decimal num)
        {
            JwBudgetSubData subData = new JwBudgetSubData();
            subData.JwMaterialDataId = jwMaterial.Id;
            subData.JwBudgetMainDataId = jwBudgetMainData.Id;
            subData.BudgetItemName = jwMaterial.MaterialName;
            subData.MaterialType = jwMaterial.MaterialType;
            subData.ModelParm = jwMaterial.MaterialParameter;
            subData.UnitPrice=jwMaterial.UnitPrice;
            subData.UnitName = jwMaterial.UnitName;
            subData.Number = num;
            subData.Amount = num * subData.UnitPrice;
            subData.BudgetType = BudgetFrom.カスタム予算;

            dbContext.JwBudgetSubDatas.Add(subData);
            dbContext.SaveChanges();
        }
    }
}
