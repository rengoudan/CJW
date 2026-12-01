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
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            projectmaintable = new AntdUI.Table();
            jwProjectMainDataBindingSource = new BindingSource(components);
            panel3 = new Panel();
            table1 = new AntdUI.Table();
            jwProjectSubDatasBindingSource = new BindingSource(components);
            button1 = new AntdUI.Button();
            button2 = new AntdUI.Button();
            panel1 = new Panel();
            panel2 = new Panel();
            panel1.Dock = DockStyle.Top;
            panel2.Dock = DockStyle.Fill;
            panel1.SuspendLayout();
            panel2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)jwProjectMainDataBindingSource).BeginInit();
            panel3.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)jwProjectSubDatasBindingSource).BeginInit();
            SuspendLayout();
            // 
            // panel1
            // 
            panel1.Controls.Add(button2);
            panel1.Controls.Add(button1);
            panel1.Size = new Size(1422, 43);
            panel1.Controls.SetChildIndex(button1, 0);
            panel1.Controls.SetChildIndex(button2, 0);
            // 
            // panel2
            // 
            panel2.Controls.Add(panel3);
            panel2.Controls.Add(projectmaintable);
            panel2.Size = new Size(1422, 793);
            // 
            // projectmaintable
            // 
            projectmaintable.Dock = DockStyle.Top;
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
            // button1
            // 
            button1.IconSvg = "PlusOutlined";
            button1.Location = new Point(12, 4);
            button1.Name = "button1";
            button1.Size = new Size(150, 36);
            button1.Font = new Font("Microsoft Sans Serif", 10.5f);
            button1.Radius = 6;
            button1.TabIndex = 1;
            button1.Text = "工事を追加";
            button1.Type = AntdUI.TTypeMini.Primary;
            button1.Click += button1_Click;
            // 
            // button2
            // 
            button2.IconSvg = "UploadOutlined";
            button2.Location = new Point(293, 6);
            button2.Name = "button2";
            button2.Size = new Size(188, 36);
            button2.Font = new Font("Microsoft Sans Serif", 10.5f);
            button2.Radius = 6;
            button2.TabIndex = 2;
            button2.Text = "アップロード";
            button2.Type = AntdUI.TTypeMini.Primary;
            button2.Click += button2_Click;
            // 
            // NewProjectMainPage
            // 
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(1422, 865);
            Controls.Add(panel2);
            Controls.Add(panel1);
            Name = "NewProjectMainPage";
            Text = "工事一覧";
            FormClosed += NewProjectMainPage_FormClosed;
            Load += NewProjectMainPage_Load;
            panel1.ResumeLayout(false);
            panel2.ResumeLayout(false);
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
        private AntdUI.Button button1;
        private AntdUI.Button button2;
        private AntdUI.Table table1;
        private Panel panel1;
        private Panel panel2;
    }
}