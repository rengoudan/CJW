namespace RGBJWMain.Forms
{
    partial class JwFileSettingForm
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
            uiPanel1 = new System.Windows.Forms.Panel();
            uiSymbolButton1 = new AntdUI.Button();
            uiMarkLabel1 = new AntdUI.Label();
            uiCbBeamcolor = new RGBControls.Classes.AntdCombo();
            uiMarkLabel2 = new AntdUI.Label();
            uiCbTextColor = new RGBControls.Classes.AntdCombo();
            uiMarkLabel3 = new AntdUI.Label();
            uiCbpillarcolor = new RGBControls.Classes.AntdCombo();
            uiMarkLabel4 = new AntdUI.Label();
            uiCbSplitcolor = new RGBControls.Classes.AntdCombo();
            uiComboBox1 = new RGBControls.Classes.AntdCombo();
            uiComboBox2 = new RGBControls.Classes.AntdCombo();
            uiMarkLabel5 = new AntdUI.Label();
            uiNearSpliteMax = new RGBControls.Classes.AntdNumber();
            uiPanel1.SuspendLayout();
            SuspendLayout();
            // 
            // uiPanel1
            // 
            uiPanel1.Controls.Add(uiSymbolButton1);
            uiPanel1.Dock = DockStyle.Bottom;
            uiPanel1.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiPanel1.Location = new Point(0, 564);
            uiPanel1.Margin = new Padding(4, 5, 4, 5);
            uiPanel1.MinimumSize = new Size(1, 1);
            uiPanel1.Name = "uiPanel1";
            uiPanel1.Size = new Size(557, 63);
            uiPanel1.TabIndex = 0;
            uiPanel1.Text = null;
            // 
            // uiSymbolButton1
            // 
            uiSymbolButton1.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiSymbolButton1.Location = new Point(369, 14);
            uiSymbolButton1.MinimumSize = new Size(1, 1);
            uiSymbolButton1.Name = "uiSymbolButton1";
            uiSymbolButton1.Size = new Size(166, 35);
            uiSymbolButton1.TabIndex = 0;
            uiSymbolButton1.Text = "セーブ";
            uiSymbolButton1.Click += uiSymbolButton1_Click;
            // 
            // uiMarkLabel1
            // 
            uiMarkLabel1.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiMarkLabel1.ForeColor = Color.FromArgb(48, 48, 48);
            uiMarkLabel1.Location = new Point(33, 87);
            uiMarkLabel1.Name = "uiMarkLabel1";
            uiMarkLabel1.Padding = new Padding(5, 0, 0, 0);
            uiMarkLabel1.Size = new Size(168, 23);
            uiMarkLabel1.TabIndex = 1;
            uiMarkLabel1.Text = "梁ペイントカラー";
            uiMarkLabel1.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // uiCbBeamcolor
            // 
            uiCbBeamcolor.DataSource = null;
            uiCbBeamcolor.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiCbBeamcolor.Location = new Point(369, 81);
            uiCbBeamcolor.Margin = new Padding(4, 5, 4, 5);
            uiCbBeamcolor.MinimumSize = new Size(63, 0);
            uiCbBeamcolor.Name = "uiCbBeamcolor";
            uiCbBeamcolor.Padding = new Padding(0, 0, 30, 2);
            uiCbBeamcolor.Size = new Size(119, 29);
            uiCbBeamcolor.TabIndex = 2;
            // 
            // uiMarkLabel2
            // 
            uiMarkLabel2.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiMarkLabel2.ForeColor = Color.FromArgb(48, 48, 48);
            uiMarkLabel2.Location = new Point(33, 154);
            uiMarkLabel2.Name = "uiMarkLabel2";
            uiMarkLabel2.Padding = new Padding(5, 0, 0, 0);
            uiMarkLabel2.Size = new Size(168, 23);
            uiMarkLabel2.TabIndex = 3;
            uiMarkLabel2.Text = "色に注釈を付ける";
            uiMarkLabel2.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // uiCbTextColor
            // 
            uiCbTextColor.DataSource = null;
            uiCbTextColor.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiCbTextColor.Location = new Point(369, 148);
            uiCbTextColor.Margin = new Padding(4, 5, 4, 5);
            uiCbTextColor.MinimumSize = new Size(63, 0);
            uiCbTextColor.Name = "uiCbTextColor";
            uiCbTextColor.Padding = new Padding(0, 0, 30, 2);
            uiCbTextColor.Size = new Size(119, 29);
            uiCbTextColor.TabIndex = 3;
            // 
            // uiMarkLabel3
            // 
            uiMarkLabel3.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiMarkLabel3.ForeColor = Color.FromArgb(48, 48, 48);
            uiMarkLabel3.Location = new Point(33, 216);
            uiMarkLabel3.Name = "uiMarkLabel3";
            uiMarkLabel3.Padding = new Padding(5, 0, 0, 0);
            uiMarkLabel3.Size = new Size(168, 23);
            uiMarkLabel3.TabIndex = 4;
            uiMarkLabel3.Text = "柱識別";
            uiMarkLabel3.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // uiCbpillarcolor
            // 
            uiCbpillarcolor.DataSource = null;
            uiCbpillarcolor.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiCbpillarcolor.Location = new Point(369, 216);
            uiCbpillarcolor.Margin = new Padding(4, 5, 4, 5);
            uiCbpillarcolor.MinimumSize = new Size(63, 0);
            uiCbpillarcolor.Name = "uiCbpillarcolor";
            uiCbpillarcolor.Padding = new Padding(0, 0, 30, 2);
            uiCbpillarcolor.Size = new Size(119, 29);
            uiCbpillarcolor.TabIndex = 4;
            uiCbpillarcolor.Text = "線⾊番号";
            // 
            // uiMarkLabel4
            // 
            uiMarkLabel4.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiMarkLabel4.ForeColor = Color.FromArgb(48, 48, 48);
            uiMarkLabel4.Location = new Point(33, 277);
            uiMarkLabel4.Name = "uiMarkLabel4";
            uiMarkLabel4.Padding = new Padding(5, 0, 0, 0);
            uiMarkLabel4.Size = new Size(168, 23);
            uiMarkLabel4.TabIndex = 5;
            uiMarkLabel4.Text = "分割点";
            uiMarkLabel4.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // uiCbSplitcolor
            // 
            uiCbSplitcolor.DataSource = null;
            uiCbSplitcolor.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiCbSplitcolor.Location = new Point(369, 277);
            uiCbSplitcolor.Margin = new Padding(4, 5, 4, 5);
            uiCbSplitcolor.MinimumSize = new Size(63, 0);
            uiCbSplitcolor.Name = "uiCbSplitcolor";
            uiCbSplitcolor.Padding = new Padding(0, 0, 30, 2);
            uiCbSplitcolor.Size = new Size(119, 29);
            uiCbSplitcolor.TabIndex = 6;
            uiCbSplitcolor.Text = "線⾊番号";
            // 
            // uiComboBox1
            // 
            uiComboBox1.DataSource = null;
            uiComboBox1.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiComboBox1.Location = new Point(239, 277);
            uiComboBox1.Margin = new Padding(4, 5, 4, 5);
            uiComboBox1.MinimumSize = new Size(63, 0);
            uiComboBox1.Name = "uiComboBox1";
            uiComboBox1.Padding = new Padding(0, 0, 30, 2);
            uiComboBox1.Size = new Size(111, 29);
            uiComboBox1.TabIndex = 7;
            uiComboBox1.Text = "線種番号";
            // 
            // uiComboBox2
            // 
            uiComboBox2.DataSource = null;
            uiComboBox2.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiComboBox2.Location = new Point(239, 216);
            uiComboBox2.Margin = new Padding(4, 5, 4, 5);
            uiComboBox2.MinimumSize = new Size(63, 0);
            uiComboBox2.Name = "uiComboBox2";
            uiComboBox2.Padding = new Padding(0, 0, 30, 2);
            uiComboBox2.Size = new Size(111, 29);
            uiComboBox2.TabIndex = 8;
            uiComboBox2.Text = "線種番号";
            // 
            // uiMarkLabel5
            // 
            uiMarkLabel5.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiMarkLabel5.ForeColor = Color.FromArgb(48, 48, 48);
            uiMarkLabel5.Location = new Point(33, 341);
            uiMarkLabel5.Name = "uiMarkLabel5";
            uiMarkLabel5.Padding = new Padding(5, 0, 0, 0);
            uiMarkLabel5.Size = new Size(168, 23);
            uiMarkLabel5.TabIndex = 9;
            uiMarkLabel5.Text = "分割点";
            uiMarkLabel5.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // uiNearSpliteMax
            // 
            uiNearSpliteMax.Font = new Font("宋体", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiNearSpliteMax.Location = new Point(369, 335);
            uiNearSpliteMax.Margin = new Padding(4, 5, 4, 5);
            uiNearSpliteMax.Maximum = 100D;
            uiNearSpliteMax.Minimum = 0D;
            uiNearSpliteMax.MinimumSize = new Size(100, 0);
            uiNearSpliteMax.Name = "uiNearSpliteMax";
            uiNearSpliteMax.Size = new Size(119, 29);
            uiNearSpliteMax.TabIndex = 10;
            uiNearSpliteMax.Text = "uiDoubleUpDown1";
            // 
            // JwFileSettingForm
            // 
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(557, 627);
            Controls.Add(uiNearSpliteMax);
            Controls.Add(uiMarkLabel5);
            Controls.Add(uiComboBox2);
            Controls.Add(uiComboBox1);
            Controls.Add(uiCbSplitcolor);
            Controls.Add(uiMarkLabel4);
            Controls.Add(uiCbpillarcolor);
            Controls.Add(uiMarkLabel3);
            Controls.Add(uiCbTextColor);
            Controls.Add(uiMarkLabel2);
            Controls.Add(uiCbBeamcolor);
            Controls.Add(uiMarkLabel1);
            Controls.Add(uiPanel1);
            Name = "JwFileSettingForm";
            Text = "JwFileSettingForm";
            Load += JwFileSettingForm_Load;
            uiPanel1.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.Panel uiPanel1;
        private AntdUI.Button uiSymbolButton1;
        private AntdUI.Label uiMarkLabel1;
        private RGBControls.Classes.AntdCombo uiCbBeamcolor;
        private AntdUI.Label uiMarkLabel2;
        private RGBControls.Classes.AntdCombo uiCbTextColor;
        private AntdUI.Label uiMarkLabel3;
        private RGBControls.Classes.AntdCombo uiCbpillarcolor;
        private AntdUI.Label uiMarkLabel4;
        private RGBControls.Classes.AntdCombo uiCbSplitcolor;
        private RGBControls.Classes.AntdCombo uiComboBox1;
        private RGBControls.Classes.AntdCombo uiComboBox2;
        private AntdUI.Label uiMarkLabel5;
        private RGBControls.Classes.AntdNumber uiNearSpliteMax;
    }
}