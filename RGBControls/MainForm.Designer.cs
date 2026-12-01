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
            btnBack = new AntdUI.Button();
            btnLog = new AntdUI.Button();
            contentHost = new Panel();
            pageHeader1.SuspendLayout();
            SuspendLayout();
            //
            // pageHeader1（顶部栏：标题・返回・设置）
            //
            pageHeader1.Controls.Add(button1);
            pageHeader1.Controls.Add(btnLog);
            pageHeader1.Controls.Add(btnBack);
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
            // button1（設定）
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
            // btnLog（ログ：標題栏から開く）
            // 
            btnLog.Dock = DockStyle.Right;
            btnLog.Ghost = true;
            btnLog.Name = "btnLog";
            btnLog.IconSvg = "FileTextOutlined";
            btnLog.Size = new Size(48, 40);
            btnLog.TabIndex = 2;
            btnLog.Click += (s, e) => ShowNav(RGBControls.Pages.WorkbenchNav.Logs);
            // 
            // btnBack（戻る：ホームへ）
            //
            btnBack.Dock = DockStyle.Right;
            btnBack.Ghost = true;
            btnBack.Name = "btnBack";
            btnBack.Size = new Size(112, 40);
            btnBack.TabIndex = 1;
            btnBack.Text = "← ホーム";
            btnBack.Visible = false;
            btnBack.Click += (s, e) => ShowNav(RGBControls.Pages.WorkbenchNav.Home);
            //
            // contentHost（内容：ホーム or 選んだ画面）
            //
            contentHost.BackColor = Color.FromArgb(244, 246, 249);
            contentHost.Dock = DockStyle.Fill;
            contentHost.Location = new Point(0, 40);
            contentHost.Name = "contentHost";
            contentHost.Size = new Size(1261, 794);
            contentHost.TabIndex = 1;
            //
            // MainForm
            //
            AutoScaleDimensions = new SizeF(11F, 24F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1261, 834);
            Controls.Add(contentHost);
            Controls.Add(pageHeader1);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "MainForm";
            Text = "MainForm";
            WindowState = FormWindowState.Maximized;
            pageHeader1.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private AntdUI.PageHeader pageHeader1;
        private AntdUI.Button button1;
        private AntdUI.Button btnBack;
        private AntdUI.Button btnLog;
        private Panel contentHost;
    }
}
