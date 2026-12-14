using RGBControls.Classes;
using JwShapeCommon;
using JwSharedConfig.Config;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年11月21日 解析设置窗口中的试验性选项（代码添加，不改 Designer）。
    /// 目前只有「退化矩形を除外」：值保存在 appconfig.json（本机），不写数据库。
    /// </summary>
    public partial class CustomerDesignSetting
    {
        private AntdUI.Label? _excludeDegenerateState;

        /// <summary>在「穴処理方法」一行下方追加一行，并把窗口加高一行（底部按钮面板为 Dock=Bottom，会自动下移）。</summary>
        private void AddExperimentalOptions()
        {
            if (_excludeDegenerateState != null) return;
            const int rowHeight = 52; // 与 Designer 的行距一致（见 CustomerDesignSetting.Designer.cs）

            var label = new AntdUI.Label
            {
                Font = uiMarkLabel15.Font,
                ForeColor = uiMarkLabel15.ForeColor,
                Location = new Point(uiMarkLabel15.Left, uiMarkLabel15.Top + rowHeight),
                Padding = uiMarkLabel15.Padding,
                Size = new Size(320, uiMarkLabel15.Height),
                Text = "退化矩形を除外（試験）",
                TextAlign = ContentAlignment.MiddleLeft,
            };
            // 2026年12月15日 全体共通の設定なので、切り替えは「設定」画面の「試験機能」へ移動。ここでは現在の状態だけを表示する
            _excludeDegenerateState = new AntdUI.Label
            {
                Font = uiMarkLabel15.Font,
                ForeColor = Color.DimGray,
                Location = new Point(uiSwitch1.Left, uiMarkLabel15.Top + rowHeight),
                Size = new Size(560, uiMarkLabel15.Height),
                Text = (AppConfigManager.Current.Parse.ExcludeDegenerateRectangles ? "除外する" : "除外しない") +
                       "（変更は「設定」画面の「試験機能」で）",
                TextAlign = ContentAlignment.MiddleLeft,
            };

            ClientSize = new Size(ClientSize.Width, ClientSize.Height + rowHeight);
            Controls.Add(label);
            Controls.Add(_excludeDegenerateState);
        }

        /// <summary>
        /// 2026年11月22日 绝对布局、纵向约 983px：在较小屏幕或较高缩放比例下收进可用区域，放不下的部分可以滚动。
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            PrepareAutoConfirm(); // 2026年11月22日 簡易確認から開いたときは見せない（CustomerDesignSetting.Import.cs）
            base.OnLoad(e); // CustomerDesignSetting_Load（包括追加试验选项那一行）在这里先执行
            AddColorPreviewButton(); // 2026年11月22日 见 CustomerDesignSetting.ColorPreview.cs
            AddAutoInferButton();    // 2026年11月29日 见 CustomerDesignSetting.AutoInfer.cs
            AddWindowHeader();       // 2026年12月3日 见 CustomerDesignSetting.WindowHeader.cs（最小化・最大化・閉じる）
            RGBControls.Classes.FormLayoutHelper.FitToWorkingArea(this, allowScroll: true);
        }
    }
}
