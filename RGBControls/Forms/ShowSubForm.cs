using JwCore;
using JwServices;
using JwShapeCommon;
using RGBControls.Classes;
using RGBControls.Controls;

namespace RGBControls.Forms
{
    public partial class ShowSubForm : AntdUI.Window
    {
        private JwProjectSubData _subdata;

        private Sub _sub;

        private JwProjectMainService JwProjectMainService => ServiceFactory.GetInstance().CreateJwProjectMainService();

        public JwProjectSubData Subdata
        {
            get { return _subdata; }
            set
            {
                _subdata = value;
                this.pageHeader1.Text = _subdata.FloorName;
                //this.pageHeader1.Refresh();
            }
        }


        public ShowSubForm(JwProjectSubData subdata, Sub sub)
        {
            InitializeComponent();
            Subdata = subdata;
            _sub = sub;
            GlobalEvent.GetGlobalEvent().WarningEvent += GlobalEvent_WarningEvent;
            GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent += DeleteSelectedSquare;
            // 非模态显示后可能同时开多个窗口：关闭时解除全局事件，避免已关闭的窗口继续响应（泄漏・重复删除）
            FormClosed += (_, _) =>
            {
                GlobalEvent.GetGlobalEvent().WarningEvent -= GlobalEvent_WarningEvent;
                GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent -= DeleteSelectedSquare;
            };
        }

        private void ShowSubForm_Load(object sender, EventArgs e)
        {
            if (_subdata != null)
            {
                this.Controls.Add(_sub);
                _sub.Dock = DockStyle.Fill;
                this.PerformLayout();
                this.BringToFront();
                this.Focus();
                this.PerformLayout(); this.Invalidate(); this.Update();
            }
        }


        /// <summary>
        /// 全局提示
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void GlobalEvent_WarningEvent(object? sender, WarningArgs e)
        {
            AntdUI.Message.warn(Form.ActiveForm ?? FindForm(), e.WarningMsg, Font);
        }

        /// <summary>
        /// 针对于数据的删除，需要同步更新主表里的合计字段的算法
        /// 增加dataoperate类，专门处理数据的增删改查和联动更新
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void DeleteSelectedSquare(object? sender, ControlSelectedSquareArgs e)
        {
            //throw new NotImplementedException();
            // 多个楼层窗口同时打开时，只处理本窗口楼层的删除
            if (_subdata != null && !string.IsNullOrEmpty(e.SubId) && e.SubId != _subdata.Id) return;
            if (!string.IsNullOrEmpty(e.Id))
            {
                var z = await JwProjectMainService.DeleteSquare(e.Id, e.SubId, e.DrawShapeType);
                if (z)
                {
                    this.SuccessModal("指定されたコンテンツは削除されました!");
                    if (GlobalEvent.GetGlobalEvent().RefreshDataEvent != null)
                    {
                        GlobalEvent.GetGlobalEvent().RefreshDataEvent(this, EventArgs.Empty);
                    }
                }
            }
        }

        /// <summary>
        /// 显示设置窗口
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void button1_Click(object sender, EventArgs e)
        {

        }
    }
}
