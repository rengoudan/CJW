namespace RGBControls
{
    partial class MainForm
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
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            pageHeader1 = new AntdUI.PageHeader();
            button1 = new AntdUI.Button();
            panel1 = new Panel();
            pageTabs = new AntdUI.Tabs();
            topBar = new Panel();
            navMenu = new AntdUI.Menu();
            pictureBox1 = new PictureBox();
            pageHeader1.SuspendLayout();
            panel1.SuspendLayout();
            topBar.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBox1).BeginInit();
            SuspendLayout();
            //
            // pageHeader1
            //
            pageHeader1.Controls.Add(button1);
            pageHeader1.DividerThickness = 3F;
            pageHeader1.Dock = DockStyle.Top;
            pageHeader1.Icon = (Image)resources.GetObject("pageHeader1.Icon");
            pageHeader1.Location = new Point(0, 0);
            pageHeader1.Name = "pageHeader1";
            pageHeader1.ShowButton = true;
            pageHeader1.ShowIcon = true;
            pageHeader1.Size = new Size(1261, 40);
            pageHeader1.TabIndex = 0;
            pageHeader1.Text = "JW設計図の自動認識-予算を自動生成";
            //
            // button1
            //
            button1.Dock = DockStyle.Right;
            button1.Ghost = true;
            button1.IconSvg = "SettingOutlined";
            button1.Location = new Point(933, 0);
            button1.Name = "button1";
            button1.Size = new Size(112, 40);
            button1.TabIndex = 0;
            button1.Click += button1_Click;
            //
            // panel1
            //
            panel1.Controls.Add(pageTabs);
            panel1.Controls.Add(topBar);
            panel1.Dock = DockStyle.Fill;
            panel1.Location = new Point(0, 40);
            panel1.Name = "panel1";
            panel1.Size = new Size(1261, 794);
            panel1.TabIndex = 1;
            //
            // pageTabs
            //
            pageTabs.Dock = DockStyle.Fill;
            pageTabs.Location = new Point(0, 78);
            pageTabs.Name = "pageTabs";
            pageTabs.Size = new Size(1261, 716);
            pageTabs.TabIndex = 1;
            pageTabs.TabMenuVisible = false;
            pageTabs.SelectedIndexChanged += (s, e) => OnPageTabChanged();
            //
            // topBar
            //
            topBar.Controls.Add(navMenu);
            topBar.Controls.Add(pictureBox1);
            topBar.Dock = DockStyle.Top;
            topBar.Location = new Point(0, 0);
            topBar.Name = "topBar";
            topBar.Size = new Size(1261, 78);
            topBar.TabIndex = 0;
            //
            // navMenu
            //
            navMenu.Dock = DockStyle.Fill;
            navMenu.Location = new Point(264, 0);
            navMenu.Mode = AntdUI.TMenuMode.Horizontal;
            navMenu.Name = "navMenu";
            navMenu.Size = new Size(997, 78);
            navMenu.TabIndex = 0;
            navMenu.SelectChanged += (s, e) => OnNavChanged(e.Value);
            //
            // pictureBox1
            //
            pictureBox1.Dock = DockStyle.Left;
            pictureBox1.Image = (Image)resources.GetObject("pictureBox1.Image");
            pictureBox1.Location = new Point(0, 0);
            pictureBox1.Name = "pictureBox1";
            pictureBox1.Size = new Size(264, 78);
            pictureBox1.SizeMode = PictureBoxSizeMode.Zoom;
            pictureBox1.TabIndex = 4;
            pictureBox1.TabStop = false;
            //
            // MainForm
            //
            AutoScaleDimensions = new SizeF(11F, 24F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1261, 834);
            Controls.Add(panel1);
            Controls.Add(pageHeader1);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "MainForm";
            Text = "MainForm";
            WindowState = FormWindowState.Maximized;
            pageHeader1.ResumeLayout(false);
            panel1.ResumeLayout(false);
            topBar.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)pictureBox1).EndInit();
            ResumeLayout(false);
        }

        #endregion

        private AntdUI.PageHeader pageHeader1;
        private AntdUI.Button button1;
        private Panel panel1;
        private Panel topBar;
        private AntdUI.Menu navMenu;
        private AntdUI.Tabs pageTabs;
        private PictureBox pictureBox1;
    }
}
