using System.Drawing;
using System.Windows.Forms;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年12月3日 窓のヘッダーを AntdUI.PageHeader にする。
    /// AntdUI.Window はネイティブのタイトルバーを持たないため、最小化・最大化・閉じるは PageHeader が担う
    /// （MainForm・ShowSubForm と同じ作り）。ヘッダー分だけ窓を高くし、既存の部品を下へずらす。
    /// </summary>
    public partial class CustomerDesignSetting
    {
        private const int WindowHeaderHeight = 40;
        private AntdUI.PageHeader? _windowHeader;

        private void AddWindowHeader()
        {
            if (_windowHeader != null) return;

            // 既存の部品（panel1 は下端ドックなので触らない）を、ヘッダーの高さ分だけ下へずらす
            foreach (Control c in Controls)
            {
                if (c == panel1) continue;
                c.Top += WindowHeaderHeight;
            }
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + WindowHeaderHeight);

            _windowHeader = new AntdUI.PageHeader
            {
                Dock = DockStyle.Top,
                Height = WindowHeaderHeight,
                Text = Text,
                ShowIcon = false,
                MinimizeBox = true,
                MaximizeBox = true,
                DragMove = true,
            };
            Controls.Add(_windowHeader);
        }
    }
}
