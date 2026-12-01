using JwData;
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

namespace RGBJWMain.Forms
{
    public partial class Base : AntdUI.Window
    {
        public JwDataContext? dbContext;
        public Base()
        {
            InitializeComponent();
        }

        /// <summary>成功・警告の通知（旧 UIForm の ShowSuccessTip 等の代わり。AntdUI の Message）。</summary>
        public void ShowSuccessTip(string msg) => AntdUI.Message.success(this, msg);
        public void ShowWarningTip(string msg) => AntdUI.Message.warn(this, msg);
        public void ShowErrorTip(string msg) => AntdUI.Message.error(this, msg);
        public void ShowInfoTip(string msg) => AntdUI.Message.info(this, msg);
        public bool ShowAskDialog(string msg) => AntdUI.Modal.open(this, "確認", msg, AntdUI.TType.Warn) == System.Windows.Forms.DialogResult.OK;

        //protected override void OnLoad(EventArgs e)
        //{
        //    base.OnLoad(e);
        //    //dbContext = ContextFactory.GetContext();
        //}

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            //ContextFactory.DisposeContext();
            //this.dbContext?.Dispose();
            //this.dbContext = null;
        }

    }
}
