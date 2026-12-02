using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月3日 ボタンの文字が切れる・消える問題の共通対策（表示のみ。解析・出力には関与しない）。
    /// 设计器/代码里按钮尺寸是按 96 DPI（100%）写死的像素，而字体按「点」随 DPI 放大，AntdUI 内部留白也按 DPI 放大。
    /// 在 125%/150% 下按钮里放不下文字：宽度不够时文字溢出按钮，高度不够时 AntdUI 干脆不画文字（只剩灰色底）。
    /// 这里在每个 AntdUI.Button 显示前、以及文字/字体/尺寸变化时，检查「文字所需尺寸」，不够就把按钮放大（只放大不缩小）。
    /// 停靠为 Fill 的按钮由父控件决定尺寸，不处理；靠右锚定的按钮放宽时保持右端位置。
    /// </summary>
    internal static class UiButtonFit
    {
        private static readonly ConditionalWeakTable<AntdUI.Button, object> Hooked = new();
        private static bool _installed;
        [ThreadStatic] private static bool _busy;

        public static void Install()
        {
            if (_installed) return;
            _installed = true;
            UiHook.Register(Fix);
        }

        private static void Fix(Control c)
        {
            if (c is not AntdUI.Button b) return;
            if (!Hooked.TryGetValue(b, out _))
            {
                Hooked.Add(b, null!);
                b.TextChanged += (s, e) => Fit(b);
                b.FontChanged += (s, e) => Fit(b);
                b.SizeChanged += (s, e) => Fit(b);
                b.DockChanged += (s, e) => Fit(b);
            }
            Fit(b);
        }

        /// <summary>文字を表示するのに最低限必要な高さ（px）。文字の行の高さ＋AntdUI の上下の余白（WaveSize）＋少しのゆとり。</summary>
        public static int MinHeight(AntdUI.Button b)
        {
            float dpi = b.DeviceDpi / 96f;
            int text = TextRenderer.MeasureText("Ag漢あ", b.Font).Height;
            return text + (int)Math.Ceiling(b.WaveSize * dpi) * 2 + (int)Math.Ceiling(4 * dpi);
        }

        private static void Fit(AntdUI.Button b)
        {
            if (_busy || b.IsDisposed || string.IsNullOrEmpty(b.Text) || b.Dock == DockStyle.Fill) return;
            _busy = true;
            try
            {
                var auto = b.AutoSizeMode;
                bool autoW = auto == AntdUI.TAutoSize.Width || auto == AntdUI.TAutoSize.Auto;
                bool autoH = auto == AntdUI.TAutoSize.Height || auto == AntdUI.TAutoSize.Auto;
                bool fixedW = b.Dock == DockStyle.Top || b.Dock == DockStyle.Bottom;
                bool fixedH = b.Dock == DockStyle.Left || b.Dock == DockStyle.Right;

                int h = b.Height, w = b.Width;
                if (!autoH && !fixedH) h = Math.Max(h, MinHeight(b));
                if (!autoW && !fixedW)
                {
                    int need = 0;
                    try { need = b.PSize.Width; } catch { /* 測れない時は何もしない */ }
                    w = Math.Max(w, need);
                }
                if (b.MaximumSize.Width > 0) w = Math.Min(w, Math.Max(b.MaximumSize.Width, b.Width));
                if (b.MaximumSize.Height > 0) h = Math.Min(h, Math.Max(b.MaximumSize.Height, b.Height));
                if (w == b.Width && h == b.Height) return;

                // 右だけに锚定的按钮：保持右端不动
                bool keepRight = b.Dock == DockStyle.None && b.Parent is not FlowLayoutPanel && b.Parent is not TableLayoutPanel
                                 && (b.Anchor & AnchorStyles.Right) != 0 && (b.Anchor & AnchorStyles.Left) == 0;
                int right = b.Right;
                b.Size = new Size(w, h);
                if (keepRight) b.Left = right - w;
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Debug("UiButtonFit: {Text}: {Error}", b.Text, ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
