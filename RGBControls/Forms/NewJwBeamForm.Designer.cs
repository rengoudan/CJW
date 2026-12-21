namespace RGBJWMain.Forms
{
    partial class NewJwBeamForm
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
            panel1 = new Panel();
            toolBar = new FlowLayoutPanel();
            panel7 = new AntdUI.Panel();
            input19 = new AntdUI.Input();
            button3 = new AntdUI.Button();
            switch1 = new RGBControls.Classes.AntdSwitch();
            uiComboBox1 = new RGBControls.Classes.AntdCombo();
            panel4 = new Panel();
            button1 = new AntdUI.Button();
            uiSymbolButton2 = new AntdUI.Button();
            pageHeader1 = new AntdUI.PageHeader();
            panel5 = new Panel();
            select7 = new RGBControls.Classes.AntdCombo();
            button2 = new AntdUI.Button();
            uiSymbolButton1 = new AntdUI.Button();
            panel2 = new Panel();
            splitMain = new SplitContainer();
            splitViews = new SplitContainer();
            viewBar = new FlowLayoutPanel();
            panel6 = new Panel();
            panel3D = new Panel();
            panel3 = new Panel();
            uiTextBox1 = new TextBox();
            divider1 = new AntdUI.Divider();
            panel1.SuspendLayout();
            toolBar.SuspendLayout();
            panel7.SuspendLayout();
            panel4.SuspendLayout();
            panel5.SuspendLayout();
            panel2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)splitMain).BeginInit();
            splitMain.Panel1.SuspendLayout();
            splitMain.Panel2.SuspendLayout();
            splitMain.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)splitViews).BeginInit();
            splitViews.Panel1.SuspendLayout();
            splitViews.Panel2.SuspendLayout();
            splitViews.SuspendLayout();
            panel3.SuspendLayout();
            SuspendLayout();
            // 
            // panel1
            // 
            panel1.Controls.Add(toolBar);
            panel1.Controls.Add(pageHeader1);
            panel1.Dock = DockStyle.Top;
            panel1.Location = new Point(0, 0);
            panel1.Name = "panel1";
            panel1.Size = new Size(1280, 92);
            panel1.TabIndex = 1;
            //
            // toolBar（ボタン類。高さ 36 で統一、幅が足りないときは折り返す）
            //
            toolBar.AutoSize = true;
            toolBar.Controls.Add(uiSymbolButton1);
            toolBar.Controls.Add(panel5);
            toolBar.Controls.Add(uiSymbolButton2);
            toolBar.Controls.Add(panel7);
            toolBar.Controls.Add(uiComboBox1);
            toolBar.Controls.Add(panel4);
            toolBar.Controls.Add(switch1);
            toolBar.Dock = DockStyle.Top;
            toolBar.Location = new Point(0, 44);
            toolBar.Name = "toolBar";
            toolBar.Padding = new Padding(8, 4, 8, 4);
            toolBar.Size = new Size(1280, 48);
            toolBar.TabIndex = 32;
            // 
            // panel7
            // 
            panel7.BackColor = SystemColors.Control;
            panel7.Controls.Add(input19);
            panel7.Controls.Add(button3);
            panel7.Location = new Point(605, 50);
            panel7.Margin = new Padding(0, 0, 12, 0);
            panel7.Name = "panel7";
            panel7.Size = new Size(200, 36);
            panel7.TabIndex = 34;
            panel7.Text = "panel7";
            // 
            // input19
            // 
            input19.Dock = DockStyle.Fill;
            input19.JoinMode = AntdUI.TJoinMode.Left;
            input19.LocalizationPlaceholderText = "Input.{id}";
            input19.Location = new Point(0, 0);
            input19.Margin = new Padding(2);
            input19.Name = "input19";
            input19.PlaceholderText = "梁記号を再設定する";
            input19.Size = new Size(156, 36);
            input19.TabIndex = 0;
            // 
            // button3
            // 
            button3.AutoSizeMode = AntdUI.TAutoSize.Width;
            button3.Dock = DockStyle.Right;
            button3.IconSvg = "CheckOutlined";
            button3.JoinMode = AntdUI.TJoinMode.Right;
            button3.LocalizationText = "Input.Search";
            button3.Location = new Point(156, 0);
            button3.Margin = new Padding(2);
            button3.Name = "button3";
            button3.Size = new Size(44, 36);
            button3.TabIndex = 1;
            button3.Type = AntdUI.TTypeMini.Primary;
            button3.Click += button3_Click;
            // 
            // switch1
            // 
            switch1.Active = false;
            switch1.ActiveText = "CSV出力する";
            switch1.CheckedText = "CSV出力する";
            switch1.InActiveText = "出力なし";
            switch1.Location = new Point(1075, 55);
            switch1.Margin = new Padding(0, 2, 12, 2);
            switch1.Name = "switch1";
            switch1.Size = new Size(142, 32);
            switch1.TabIndex = 33;
            switch1.Text = "switch1";
            switch1.UnCheckedText = "出力なし";
            // 
            // uiComboBox1
            // 
            uiComboBox1.DataSource = null;
            uiComboBox1.DisplayMember = null;
            uiComboBox1.Font = new Font("Meiryo UI", 12F, FontStyle.Regular, GraphicsUnit.Point);
            uiComboBox1.Location = new Point(846, 49);
            uiComboBox1.Margin = new Padding(0, 0, 12, 0);
            uiComboBox1.MinimumSize = new Size(52, 0);
            uiComboBox1.Name = "uiComboBox1";
            uiComboBox1.Padding = new Padding(0, 0, 30, 2);
            uiComboBox1.SelectedItem = null;
            uiComboBox1.Size = new Size(166, 36);
            uiComboBox1.TabIndex = 2;
            uiComboBox1.Text = "uiComboBox1";
            uiComboBox1.ValueMember = null;
            // 
            // panel4
            // 
            panel4.Controls.Add(button1);
            panel4.Location = new Point(846, 53);
            panel4.Margin = new Padding(0, 0, 12, 0);
            panel4.Name = "panel4";
            panel4.Size = new Size(41, 36);
            panel4.Visible = false; // ✓（button1）は使わない（29/35 は選んだ時点で反映。NewJwBeamForm.GDistance.cs）
            panel4.TabIndex = 31;
            panel4.Text = "panel4";
            // 
            // button1
            // 
            button1.Dock = DockStyle.Right;
            button1.IconSvg = "CheckOutlined";
            button1.JoinMode = AntdUI.TJoinMode.Right;
            button1.Location = new Point(0, 0);
            button1.Margin = new Padding(2);
            button1.Name = "button1";
            button1.Size = new Size(41, 36);
            button1.TabIndex = 1;
            button1.Type = AntdUI.TTypeMini.Primary;
            button1.Click += button1_Click;
            // 
            // uiSymbolButton2
            // 
            uiSymbolButton2.Font = new Font("Meiryo UI", 11F, FontStyle.Regular, GraphicsUnit.Point);
            uiSymbolButton2.ForeColor = Color.White;
            uiSymbolButton2.ForeHover = Color.White;
            uiSymbolButton2.Location = new Point(419, 49);
            uiSymbolButton2.Margin = new Padding(0, 0, 12, 0);
            uiSymbolButton2.MinimumSize = new Size(1, 1);
            uiSymbolButton2.Name = "uiSymbolButton2";
            uiSymbolButton2.Size = new Size(150, 36);
            uiSymbolButton2.TabIndex = 32;
            uiSymbolButton2.Text = "梁レシピCSV";
            uiSymbolButton2.Type = AntdUI.TTypeMini.Primary;
            uiSymbolButton2.Click += uiSymbolButton2_Click;
            // 
            // pageHeader1
            // 
            pageHeader1.Dock = DockStyle.Top;
            pageHeader1.Location = new Point(0, 0);
            pageHeader1.Margin = new Padding(2);
            pageHeader1.Name = "pageHeader1";
            pageHeader1.ShowButton = true;
            pageHeader1.Size = new Size(1280, 44);
            pageHeader1.TabIndex = 31;
            pageHeader1.Text = "梁プレビュー";
            // 
            // panel5
            // 
            panel5.Controls.Add(select7);
            panel5.Controls.Add(button2);
            panel5.Location = new Point(195, 57);
            panel5.Margin = new Padding(0, 0, 12, 0);
            panel5.Name = "panel5";
            panel5.Size = new Size(204, 36);
            panel5.TabIndex = 30;
            panel5.Text = "panel4";
            // 
            // select7
            // 
            select7.AllowClear = true;
            select7.DataSource = null;
            select7.DisplayMember = null;
            select7.Dock = DockStyle.Fill;
            select7.JoinMode = AntdUI.TJoinMode.Left;
            select7.LocalizationPlaceholderText = "Select.{id}";
            select7.Location = new Point(0, 0);
            select7.Margin = new Padding(2);
            select7.Name = "select7";
            select7.PlaceholderText = "工区選択";
            select7.SelectedItem = null;
            select7.Size = new Size(163, 36);
            select7.TabIndex = 0;
            select7.ValueMember = null;
            // 
            // button2
            // 
            button2.Dock = DockStyle.Right;
            button2.IconSvg = "CheckOutlined";
            button2.JoinMode = AntdUI.TJoinMode.Right;
            button2.Location = new Point(163, 0);
            button2.Margin = new Padding(2);
            button2.Name = "button2";
            button2.Size = new Size(41, 36);
            button2.TabIndex = 1;
            button2.Type = AntdUI.TTypeMini.Primary;
            button2.Click += button2_Click;
            // 
            // uiSymbolButton1
            // 
            uiSymbolButton1.Font = new Font("Meiryo UI", 11F, FontStyle.Regular, GraphicsUnit.Point);
            uiSymbolButton1.ForeColor = Color.White;
            uiSymbolButton1.ForeHover = Color.White;
            uiSymbolButton1.Location = new Point(11, 49);
            uiSymbolButton1.Margin = new Padding(0, 0, 12, 0);
            uiSymbolButton1.MinimumSize = new Size(1, 1);
            uiSymbolButton1.Name = "uiSymbolButton1";
            uiSymbolButton1.Size = new Size(150, 36);
            uiSymbolButton1.TabIndex = 0;
            uiSymbolButton1.Text = "梁図JW";
            uiSymbolButton1.Type = AntdUI.TTypeMini.Primary;
            uiSymbolButton1.Click += uiSymbolButton1_Click;
            // 
            // panel2
            // 
            panel2.Controls.Add(splitMain);
            panel2.Dock = DockStyle.Fill;
            panel2.Location = new Point(0, 92);
            panel2.Margin = new Padding(2);
            panel2.Name = "panel2";
            panel2.Size = new Size(1280, 669);
            panel2.TabIndex = 2;
            //
            // splitMain（左：2D・3D／右：CSV。右の幅は固定、Layout.cs で 300 に設定）
            //
            splitMain.Dock = DockStyle.Fill;
            splitMain.FixedPanel = FixedPanel.Panel2;
            splitMain.Location = new Point(0, 0);
            splitMain.Name = "splitMain";
            splitMain.Panel1.Controls.Add(splitViews);
            splitMain.Panel1.Controls.Add(viewBar);
            splitMain.Panel2.Controls.Add(panel3);
            splitMain.Size = new Size(1280, 669);
            splitMain.SplitterDistance = 975;
            splitMain.SplitterWidth = 5;
            splitMain.TabIndex = 0;
            //
            // splitViews（上：2D 図／下：3D 表示）
            //
            splitViews.Dock = DockStyle.Fill;
            splitViews.Location = new Point(0, 40);
            splitViews.Name = "splitViews";
            splitViews.Orientation = Orientation.Horizontal;
            splitViews.Panel1.Controls.Add(panel6);
            splitViews.Panel2.Controls.Add(panel3D);
            splitViews.Size = new Size(975, 629);
            splitViews.SplitterDistance = 340;
            splitViews.SplitterWidth = 5;
            splitViews.TabIndex = 1;
            //
            // viewBar（前へ／次へ・穴追加）
            //
            viewBar.Dock = DockStyle.Top;
            viewBar.Location = new Point(0, 0);
            viewBar.Name = "viewBar";
            viewBar.Padding = new Padding(8, 4, 8, 0);
            viewBar.Size = new Size(975, 40);
            viewBar.TabIndex = 0;
            viewBar.WrapContents = false;
            //
            // panel6（2D 図）
            //
            panel6.Dock = DockStyle.Fill;
            panel6.Location = new Point(0, 0);
            panel6.Margin = new Padding(2);
            panel6.Name = "panel6";
            panel6.Size = new Size(975, 340);
            panel6.TabIndex = 2;
            //
            // panel3D（3D 表示）
            //
            panel3D.Dock = DockStyle.Fill;
            panel3D.Location = new Point(0, 0);
            panel3D.Name = "panel3D";
            panel3D.Size = new Size(975, 284);
            panel3D.TabIndex = 0;
            //
            // panel3（CSV）
            //
            panel3.Controls.Add(uiTextBox1);
            panel3.Controls.Add(divider1);
            panel3.Dock = DockStyle.Fill;
            panel3.Location = new Point(0, 0);
            panel3.Margin = new Padding(2);
            panel3.Name = "panel3";
            panel3.Size = new Size(300, 669);
            panel3.TabIndex = 1;
            //
            // uiTextBox1
            //
            uiTextBox1.Dock = DockStyle.Fill;
            uiTextBox1.Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point);
            uiTextBox1.Location = new Point(0, 28);
            uiTextBox1.Margin = new Padding(3, 4, 3, 4);
            uiTextBox1.Multiline = true;
            uiTextBox1.Name = "uiTextBox1";
            uiTextBox1.ScrollBars = ScrollBars.Both;
            uiTextBox1.WordWrap = false;
            uiTextBox1.Size = new Size(300, 641);
            uiTextBox1.TabIndex = 1;
            uiTextBox1.Text = "uiTextBox1";
            //
            // divider1
            //
            divider1.Dock = DockStyle.Top;
            divider1.Location = new Point(0, 0);
            divider1.Margin = new Padding(2);
            divider1.Name = "divider1";
            divider1.Orientation = AntdUI.TOrientation.Left;
            divider1.Size = new Size(300, 28);
            divider1.TabIndex = 0;
            divider1.Text = "プレビューCSV";
            // 
            // NewJwBeamForm
            // 
            AutoScaleDimensions = new SizeF(9F, 20F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1280, 761);
            Controls.Add(panel2);
            Controls.Add(panel1);
            HelpButton = true;
            Margin = new Padding(2);
            Name = "NewJwBeamForm";
            SizeGripStyle = SizeGripStyle.Show;
            Text = "NewJwBeamForm";
            Load += NewJwBeamForm_Load;
            Shown += NewJwBeamForm_Shown;
            toolBar.ResumeLayout(false);
            panel1.ResumeLayout(false);
            panel1.PerformLayout();
            panel7.ResumeLayout(false);
            panel7.PerformLayout();
            panel4.ResumeLayout(false);
            panel5.ResumeLayout(false);
            panel2.ResumeLayout(false);
            splitMain.Panel1.ResumeLayout(false);
            splitMain.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitMain).EndInit();
            splitMain.ResumeLayout(false);
            splitViews.Panel1.ResumeLayout(false);
            splitViews.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitViews).EndInit();
            splitViews.ResumeLayout(false);
            panel3.ResumeLayout(false);
            panel3.PerformLayout();
            ResumeLayout(false);
        }

        #endregion
        private Panel panel1;
        private AntdUI.Button uiSymbolButton1;
        private Panel panel2;
        private Panel panel3;
        private AntdUI.Divider divider1;
        private TextBox uiTextBox1;
        private Panel panel5;
        private RGBControls.Classes.AntdCombo select7;
        private AntdUI.Button button2;
        private AntdUI.PageHeader pageHeader1;
        private AntdUI.Button uiSymbolButton2;
        private Panel panel4;
        private AntdUI.Button button1;
        private RGBControls.Classes.AntdCombo uiComboBox1;
        private Panel panel6;
        private FlowLayoutPanel toolBar;
        private SplitContainer splitMain;
        private SplitContainer splitViews;
        private FlowLayoutPanel viewBar;
        private Panel panel3D;
        private RGBControls.Classes.AntdSwitch switch1;
        private AntdUI.Panel panel7;
        private AntdUI.Input input19;
        private AntdUI.Button button3;
    }
}