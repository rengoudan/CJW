using System.Runtime.CompilerServices;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年11月22日 すべての表の配色をそろえる（表示のみ。解析・出力には関与しない）。
    /// 原来 SunnyUI 的表格是蓝色表头，AntdUI 的表格（工事・階一览、梁统计、楼层标签页、基础数据）和普通 DataGridView、ListView 是灰色表头；
    /// 选中行有的用系统高亮色（随 Windows 设置变化），有的用 AntdUI 默认色。这里统一：
    ///   2026年12月24日 表头：浅灰底 + 深色字（青は主なボタン・リンク・選択だけに使う）　隔行：极浅灰　选中行：浅蓝 + 深色字　悬停：更浅的蓝
    /// 生效时机同 <see cref="UiHook"/>（窗体显示前，之后追加的表格也会处理）。
    /// </summary>
    public static class UiTableTheme
    {
        public static readonly Color HeaderBack = Color.FromArgb(241, 244, 248);
        public static readonly Color HeaderFore = Color.FromArgb(55, 65, 81);
        public static readonly Color Stripe = Color.FromArgb(248, 250, 252);
        public static readonly Color Selected = Color.FromArgb(204, 226, 255);
        public static readonly Color Hover = Color.FromArgb(236, 244, 255);
        public static readonly Color TextDark = Color.FromArgb(48, 48, 48);
        public static readonly Color LightBorder = Color.FromArgb(222, 226, 232);

        private static bool _installed;
        private static readonly ConditionalWeakTable<ListView, object> OwnerDrawn = new();

        /// <summary>起動時に一度だけ呼ぶ。</summary>
        public static void Install()
        {
            if (_installed) return;
            _installed = true;
            UiHook.Register(Fix);
        }

        private static void Fix(Control c)
        {
            switch (c)
            {
                case AntdUI.Table t: FixAntdTable(t); break;
                case DataGridView g: FixGrid(g); break;
                case ListView lv: FixListView(lv); break;
            }
        }

        private static void FixAntdTable(AntdUI.Table t)
        {
            t.ColumnBack = HeaderBack;
            t.ColumnFore = HeaderFore;
            t.RowSelectedBg = Selected;
            t.RowSelectedFore = TextDark;
            t.RowHoverBg = Hover;
            t.BorderColor = LightBorder;
            t.Invalidate();
        }

        private static void FixGrid(DataGridView g)
        {
            // 旧 SunnyUI の表は無くなったため、すべての DataGridView に適用
            {
                g.EnableHeadersVisualStyles = false;
                g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
                g.ColumnHeadersDefaultCellStyle.BackColor = HeaderBack;
                g.ColumnHeadersDefaultCellStyle.ForeColor = HeaderFore;
                g.AlternatingRowsDefaultCellStyle.BackColor = Stripe;
                g.BackgroundColor = Color.White;
                g.GridColor = LightBorder;
                // 行見出し：縞と同じ色、選択時は選択行と同じ色
                g.RowHeadersDefaultCellStyle.BackColor = Stripe;
                g.RowHeadersDefaultCellStyle.SelectionBackColor = Selected;
                g.RowHeadersDefaultCellStyle.SelectionForeColor = TextDark;
            }
            // 見出しは選択されても色を変えない
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = HeaderBack;
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = HeaderFore;
            // 選択行：システムの強調色（Windows の設定で変わる）ではなく、テーマの浅い青
            SetSelection(g.DefaultCellStyle, force: true);
            SetSelection(g.RowsDefaultCellStyle, force: false);
            SetSelection(g.AlternatingRowsDefaultCellStyle, force: false);
        }

        /// <summary>明示的に選択色が指定されているスタイル（または既定スタイル）だけ置き換える。空なら既定から継承させる。</summary>
        private static void SetSelection(DataGridViewCellStyle s, bool force)
        {
            if (!force && s.SelectionBackColor.IsEmpty) return;
            s.SelectionBackColor = Selected;
            s.SelectionForeColor = TextDark;
        }

        private static void FixListView(ListView lv)
        {
            if (lv.View != View.Details || lv.HeaderStyle == ColumnHeaderStyle.None) return;
            if (OwnerDrawn.TryGetValue(lv, out _)) return;
            OwnerDrawn.Add(lv, null!);
            // 見出しと選択行だけ自前で描き、それ以外の行は既定の描画（行ごとの文字色はそのまま）
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += DrawHeader;
            lv.DrawItem += (s, e) => e.DrawDefault = !e.Item.Selected;
            lv.DrawSubItem += DrawSubItem;
            lv.Invalidate();
        }

        private static void DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            var lv = sender as ListView;
            bool selectedCell = e.Item != null && e.Item.Selected && (lv?.FullRowSelect == true || e.ColumnIndex == 0);
            if (!selectedCell || e.SubItem == null || lv == null)
            {
                e.DrawDefault = true;
                return;
            }
            // 選択行：システムの強調色ではなくテーマの浅い青。行の文字色（赤い警告など）は残す
            using (var back = new SolidBrush(Selected)) e.Graphics.FillRectangle(back, e.Bounds);
            var fore = e.Item!.ForeColor;
            if (fore.IsEmpty || fore == SystemColors.WindowText || fore == lv.ForeColor) fore = TextDark;
            var align = lv.Columns.Count > e.ColumnIndex ? lv.Columns[e.ColumnIndex].TextAlign : HorizontalAlignment.Left;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | Align(align);
            var font = e.ColumnIndex == 0 || e.Item.UseItemStyleForSubItems ? e.Item.Font : e.SubItem.Font;
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, font ?? lv.Font, Rectangle.Inflate(e.Bounds, -3, 0), fore, flags);
        }

        private static TextFormatFlags Align(HorizontalAlignment a) => a switch
        {
            HorizontalAlignment.Right => TextFormatFlags.Right,
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            _ => TextFormatFlags.Left,
        };

        private static void DrawHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var back = new SolidBrush(HeaderBack)) e.Graphics.FillRectangle(back, e.Bounds);
            using (var sep = new Pen(LightBorder))
                e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + 3, e.Bounds.Right - 1, e.Bounds.Bottom - 4);

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            flags |= e.Header?.TextAlign switch
            {
                HorizontalAlignment.Right => TextFormatFlags.Right,
                HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
                _ => TextFormatFlags.Left,
            };
            var r = Rectangle.Inflate(e.Bounds, -4, 0);
            var font = (sender as ListView)?.Font ?? e.Font ?? SystemFonts.DefaultFont;
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", font, r, HeaderFore, flags);
        }
    }
}
