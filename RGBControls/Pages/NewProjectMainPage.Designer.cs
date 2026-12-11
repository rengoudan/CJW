namespace RGBControls.Pages
{
    partial class NewProjectMainPage
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// 2026年12月11日 見出し・操作ボタン・カードは NewProjectMainPage.Layout.cs（BuildPage）で組み立てる。
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            projectmaintable = new AntdUI.Table();
            jwProjectMainDataBindingSource = new BindingSource(components);
            panel3 = new Panel();
            table1 = new AntdUI.Table();
            jwProjectSubDatasBindingSource = new BindingSource(components);
            ((System.ComponentModel.ISupportInitialize)jwProjectMainDataBindingSource).BeginInit();
            panel3.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)jwProjectSubDatasBindingSource).BeginInit();
            SuspendLayout();
            // 
            // projectmaintable
            // 
            projectmaintable.Dock = DockStyle.Fill;
            projectmaintable.Gap = 12;
            projectmaintable.Location = new Point(0, 0);
            projectmaintable.Name = "projectmaintable";
            projectmaintable.Size = new Size(1422, 381);
            projectmaintable.TabIndex = 0;
            projectmaintable.CellClick += projectmaintable_CellClick;
            projectmaintable.SelectIndexChanged += projectmaintable_SelectIndexChanged;
            // 
            // jwProjectMainDataBindingSource
            // 
            jwProjectMainDataBindingSource.DataSource = typeof(JwCore.JwProjectMainData);
            // 
            // panel3
            // 
            panel3.Controls.Add(table1);
            panel3.Dock = DockStyle.Fill;
            panel3.Location = new Point(0, 381);
            panel3.Name = "panel3";
            panel3.Size = new Size(1422, 412);
            panel3.TabIndex = 1;
            // 
            // table1
            // 
            table1.Dock = DockStyle.Fill;
            table1.Gap = 12;
            table1.Location = new Point(0, 0);
            table1.Name = "table1";
            table1.Size = new Size(1422, 412);
            table1.TabIndex = 0;
            table1.Text = "table1";
            table1.CellClick += table1_CellClick;
            table1.CellHover += table1_CellHover;
            table1.CellDoubleClick += table1_CellDoubleClick;
            // 
            // jwProjectSubDatasBindingSource
            // 
            jwProjectSubDatasBindingSource.DataMember = "JwProjectSubDatas";
            jwProjectSubDatasBindingSource.DataSource = jwProjectMainDataBindingSource;
            // 
            // NewProjectMainPage
            // 
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(1422, 865);
            Name = "NewProjectMainPage";
            Text = "工事一覧";
            FormClosed += NewProjectMainPage_FormClosed;
            Load += NewProjectMainPage_Load;
            ((System.ComponentModel.ISupportInitialize)jwProjectMainDataBindingSource).EndInit();
            panel3.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)jwProjectSubDatasBindingSource).EndInit();
            ResumeLayout(false);
        }

        #endregion

        private AntdUI.Table projectmaintable;
        private BindingSource jwProjectMainDataBindingSource;
        private Panel panel3;
        private BindingSource jwProjectSubDatasBindingSource;
        private AntdUI.Table table1;
    }
}