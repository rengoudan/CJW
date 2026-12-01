namespace RGBJWMain.Forms
{
    partial class AddBudget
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
            uiComboBox1 = new RGBControls.Classes.AntdCombo();
            uiMarkLabel6 = new AntdUI.Label();
            uiMarkLabel1 = new AntdUI.Label();
            uiMarkLabel2 = new AntdUI.Label();
            uiLabel1 = new AntdUI.Label();
            uiLabel2 = new AntdUI.Label();
            uiMarkLabel3 = new AntdUI.Label();
            uiTextBox1 = new AntdUI.Input();
            panel1 = new System.Windows.Forms.Panel();
            uiSymbolButton1 = new AntdUI.Button();
            panel1.SuspendLayout();
            SuspendLayout();
            //
            // uiMarkLabel6（予算項目）
            //
            uiMarkLabel6.Location = new System.Drawing.Point(24, 28);
            uiMarkLabel6.Name = "uiMarkLabel6";
            uiMarkLabel6.Size = new System.Drawing.Size(120, 32);
            uiMarkLabel6.TabIndex = 24;
            uiMarkLabel6.Text = "予算項目";
            //
            // uiComboBox1
            //
            uiComboBox1.Location = new System.Drawing.Point(160, 24);
            uiComboBox1.Name = "uiComboBox1";
            uiComboBox1.Size = new System.Drawing.Size(360, 36);
            uiComboBox1.TabIndex = 0;
            //
            // uiMarkLabel1（単位）
            //
            uiMarkLabel1.Location = new System.Drawing.Point(24, 80);
            uiMarkLabel1.Name = "uiMarkLabel1";
            uiMarkLabel1.Size = new System.Drawing.Size(120, 32);
            uiMarkLabel1.TabIndex = 25;
            uiMarkLabel1.Text = "単 位";
            //
            // uiLabel1
            //
            uiLabel1.Location = new System.Drawing.Point(160, 80);
            uiLabel1.Name = "uiLabel1";
            uiLabel1.Size = new System.Drawing.Size(200, 32);
            uiLabel1.TabIndex = 27;
            //
            // uiMarkLabel2（単価）
            //
            uiMarkLabel2.Location = new System.Drawing.Point(24, 128);
            uiMarkLabel2.Name = "uiMarkLabel2";
            uiMarkLabel2.Size = new System.Drawing.Size(120, 32);
            uiMarkLabel2.TabIndex = 26;
            uiMarkLabel2.Text = "単 価";
            //
            // uiLabel2
            //
            uiLabel2.Location = new System.Drawing.Point(160, 128);
            uiLabel2.Name = "uiLabel2";
            uiLabel2.Size = new System.Drawing.Size(200, 32);
            uiLabel2.TabIndex = 28;
            //
            // uiMarkLabel3（量）
            //
            uiMarkLabel3.Location = new System.Drawing.Point(24, 176);
            uiMarkLabel3.Name = "uiMarkLabel3";
            uiMarkLabel3.Size = new System.Drawing.Size(120, 32);
            uiMarkLabel3.TabIndex = 29;
            uiMarkLabel3.Text = "量";
            //
            // uiTextBox1
            //
            uiTextBox1.Location = new System.Drawing.Point(160, 172);
            uiTextBox1.Name = "uiTextBox1";
            uiTextBox1.Size = new System.Drawing.Size(200, 36);
            uiTextBox1.TabIndex = 30;
            //
            // panel1
            //
            panel1.Controls.Add(uiSymbolButton1);
            panel1.Dock = System.Windows.Forms.DockStyle.Bottom;
            panel1.Location = new System.Drawing.Point(0, 240);
            panel1.Name = "panel1";
            panel1.Size = new System.Drawing.Size(558, 60);
            panel1.TabIndex = 31;
            //
            // uiSymbolButton1
            //
            uiSymbolButton1.Location = new System.Drawing.Point(430, 10);
            uiSymbolButton1.Name = "uiSymbolButton1";
            uiSymbolButton1.Size = new System.Drawing.Size(112, 38);
            uiSymbolButton1.TabIndex = 0;
            uiSymbolButton1.Text = "OK";
            uiSymbolButton1.Type = AntdUI.TTypeMini.Primary;
            uiSymbolButton1.Click += uiSymbolButton1_Click;
            //
            // AddBudget
            //
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            ClientSize = new System.Drawing.Size(558, 300);
            Controls.Add(panel1);
            Controls.Add(uiTextBox1);
            Controls.Add(uiMarkLabel3);
            Controls.Add(uiLabel2);
            Controls.Add(uiLabel1);
            Controls.Add(uiMarkLabel2);
            Controls.Add(uiMarkLabel1);
            Controls.Add(uiMarkLabel6);
            Controls.Add(uiComboBox1);
            Name = "AddBudget";
            Text = "カスタム予算を追加する";
            Load += AddBudget_Load;
            panel1.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private RGBControls.Classes.AntdCombo uiComboBox1;
        private AntdUI.Label uiMarkLabel6;
        private AntdUI.Label uiMarkLabel1;
        private AntdUI.Label uiMarkLabel2;
        private AntdUI.Label uiLabel1;
        private AntdUI.Label uiLabel2;
        private AntdUI.Label uiMarkLabel3;
        private AntdUI.Input uiTextBox1;
        private System.Windows.Forms.Panel panel1;
        private AntdUI.Button uiSymbolButton1;
    }
}
