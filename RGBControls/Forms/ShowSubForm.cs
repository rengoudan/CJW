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
                // 2026年12月15日 複数の階を同時に開くため、ヘッダーとタスクバーに「工事名 - 階」を表示して見分けやすくする
                var project = _subdata?.JwProjectMainData?.ProjectName;
                var title = string.IsNullOrEmpty(project) ? _subdata?.FloorName ?? "" : $"{project} - {_subdata!.FloorName}";
                this.pageHeader1.Text = title;
                this.Text = title;
            }
        }


        public ShowSubForm(JwProjectSubData subdata, Sub sub)
        {
            InitializeComponent();
            Subdata = subdata;
            _sub = sub;
            // 2026年12月15日 原来在 Load 里加入 Sub 后再 PerformLayout×2・Invalidate・Update（窗口显示后再排版一次，会闪）。
            // 改为在句柄创建前加入：只排版一次，显示时已是最终布局。
            // 「設定」ボタンは何もしないので隠す。
            button1.Visible = false;
            if (_subdata != null && _sub != null)
            {
                SuspendLayout();
                _sub.Dock = DockStyle.Fill;
                Controls.Add(_sub);
                _sub.BringToFront(); // Fill は最後にドック（ヘッダーの下を埋める）
                ResumeLayout(false);
            }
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
                this.BringToFront();
                this.Focus();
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
