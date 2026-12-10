using JwShapeCommon;
using RGBControls.Classes;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年12月10日 連結（BR8）取付点の位置を、勝方・敗方の梁の幅（100 / 200）の組み合わせごとに設定する（全体共通）。
    ///   勝方中心線から：取付点と勝方の中心線の距離（勝方の幅方向）
    ///   孔組中心から：敗方の孔組中心（G 孔）から連結孔・取付点までの距離（勝方の長さ方向）
    /// 保存先は本機の appconfig.json（LianjieOffsets）。変更は再解析したデータから反映される。
    /// 2026年12月10日 200×200 の勝方に接する敗方の梁符号：芯長から差し引く量（片端・両端それぞれ）もここで設定する。
    /// </summary>
    public class LianjieOffsetForm : Form
    {
        private static readonly Color ChangedBack = Color.FromArgb(255, 247, 214);
        private static readonly Color HintColor = Color.FromArgb(212, 107, 8);

        // 行：(勝方, 敗方) の添字（0 = 100、1 = 200）
        private static readonly (int w, int l, string label)[] Cases =
        {
            (0, 0, "勝方 200×100 ／ 敗方 200×100"),
            (1, 0, "勝方 200×200 ／ 敗方 200×100"),
            (0, 1, "勝方 200×100 ／ 敗方 200×200"),
            (1, 1, "勝方 200×200 ／ 敗方 200×200"),
        };

        private const int ColSide = 1, ColAlong = 2;

        private readonly DataGridView _grid;
        private readonly TextBox _deductionOne = new() { Width = 80, TextAlign = HorizontalAlignment.Right };
        private readonly TextBox _deductionBoth = new() { Width = 80, TextAlign = HorizontalAlignment.Right };
        private readonly AntdUI.Button _btnResetAll = new() { Text = "既定に戻す" };
        private readonly AntdUI.Button _btnSave = new() { Text = "保存", Type = AntdUI.TTypeMini.Primary };
        private readonly AntdUI.Button _btnCancel = new() { Text = "キャンセル" };

        public LianjieOffsetForm()
        {
            SuspendLayout();
            Text = "連結の設定（BR8 取付点の位置）";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Meiryo UI", 10F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(820, 430);
            MinimumSize = new Size(700, 410);

            var hint = new Label
            {
                Dock = DockStyle.Top,
                Height = 74,
                Padding = new Padding(16, 8, 16, 0),
                ForeColor = HintColor,
                Text = "※ 単位 mm。「勝方中心線から」＝取付点と勝方の中心線の距離、「孔組中心から」＝敗方の孔組中心（G 孔）から連結孔・取付点までの距離。\n" +
                       "　 柱の孔組を避けて外へ移す量は 84 のままです。BR8 のみ対象（VPL は対象外）。\n" +
                       "　 保存後に解析（再解析）したデータから反映されます。全体共通（本機の appconfig.json）。黄色は既定値から変更されています。",
            };

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Margin = new Padding(4),
            };
            _grid.RowTemplate.Height = 34;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "組み合わせ", ReadOnly = true, FillWeight = 220 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "勝方中心線から（mm）", FillWeight = 110 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "孔組中心から（mm）", FillWeight = 110 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "既定値", ReadOnly = true, FillWeight = 90 });
            foreach (DataGridViewColumn c in _grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.Columns[ColSide].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns[ColAlong].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.CellValidating += Grid_CellValidating;
            _grid.CellValueChanged += (_, e) => { if (e.RowIndex >= 0) UpdateRowColor(_grid.Rows[e.RowIndex]); };

            foreach (var (w, l, label) in Cases)
            {
                int i = _grid.Rows.Add(label,
                    Fmt(JwFileConsts.LianjieSide[w, l]), Fmt(JwFileConsts.LianjieAlong[w, l]),
                    $"{Fmt(JwFileConsts.LianjieSideDefault[w, l])} ／ {Fmt(JwFileConsts.LianjieAlongDefault[w, l])}");
                _grid.Rows[i].Tag = (w, l);
                UpdateRowColor(_grid.Rows[i]);
            }

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
            body.Controls.Add(_grid);

            // 2026年12月10日 梁符号の芯長差し引き量（200×200 の勝方に接する敗方。片端・両端それぞれ）
            var codeRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 70,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(16, 8, 16, 0),
            };
            codeRow.Controls.Add(new Label { Text = "梁符号：勝方 200×200 に接する敗方の芯長から差し引く量（mm）　片端", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            codeRow.Controls.Add(_deductionOne);
            codeRow.Controls.Add(new Label { Text = "両端", AutoSize = true, Margin = new Padding(12, 6, 4, 0) });
            codeRow.Controls.Add(_deductionBoth);
            codeRow.Controls.Add(new Label
            {
                Text = $"既定：片端 {Fmt(JwFileConsts.Winner200CodeDeductionOneEndDefault)}、両端 {Fmt(JwFileConsts.Winner200CodeDeductionBothEndsDefault)}。" +
                       "「両端」は敗方の両端とも 200×200 の勝方に接する場合。0 = 差し引かない。",
                AutoSize = true,
                ForeColor = HintColor,
                Margin = new Padding(0, 4, 0, 0),
            });
            _deductionOne.Text = Fmt(JwFileConsts.Winner200CodeDeductionOneEnd);
            _deductionBoth.Text = Fmt(JwFileConsts.Winner200CodeDeductionBothEnds);
            _deductionOne.TextChanged += (_, _) => UpdateDeductionColor(_deductionOne, JwFileConsts.Winner200CodeDeductionOneEndDefault);
            _deductionBoth.TextChanged += (_, _) => UpdateDeductionColor(_deductionBoth, JwFileConsts.Winner200CodeDeductionBothEndsDefault);
            UpdateDeductionColor(_deductionOne, JwFileConsts.Winner200CodeDeductionOneEndDefault);
            UpdateDeductionColor(_deductionBoth, JwFileConsts.Winner200CodeDeductionBothEndsDefault);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 52,
                Padding = new Padding(12, 6, 12, 6),
            };
            foreach (var b in new[] { _btnCancel, _btnSave, _btnResetAll })
            {
                b.Size = new Size(b == _btnResetAll ? 140 : 100, 38);
                buttons.Controls.Add(b);
            }

            Controls.Add(body);
            Controls.Add(codeRow);
            Controls.Add(hint);
            Controls.Add(buttons);

            _btnResetAll.Click += (_, _) => ResetAll();
            _btnSave.Click += (_, _) => SaveAndClose();
            _btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            ResumeLayout(false);
            PerformLayout();
        }

        private static string Fmt(double v) => v.ToString("0.###");

        private static bool TryParse(object? value, out double v) =>
            double.TryParse(value?.ToString(), out v) && v > 0 && v <= LianjieOffsetConfig.MaxValue;

        private void Grid_CellValidating(object? sender, DataGridViewCellValidatingEventArgs e)
        {
            if (e.ColumnIndex != ColSide && e.ColumnIndex != ColAlong) return;
            if (!TryParse(e.FormattedValue, out _))
            {
                e.Cancel = true;
                MessageBox.Show(this, $"0 より大きく {LianjieOffsetConfig.MaxValue:0} 以下の数値を入力してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static bool TryParseDeduction(string text, out double v) =>
            double.TryParse(text, out v) && v >= 0 && v <= LianjieOffsetConfig.MaxValue;

        private static void UpdateDeductionColor(TextBox box, double def)
        {
            bool ok = TryParseDeduction(box.Text, out double v);
            box.BackColor = !ok ? Color.MistyRose : Math.Abs(v - def) > 1e-9 ? ChangedBack : Color.White;
        }

        private void UpdateRowColor(DataGridViewRow row)
        {
            if (row.Tag is not ValueTuple<int, int> key) return;
            var (w, l) = key;
            bool changed = !(TryParse(row.Cells[ColSide].Value, out double s) && Math.Abs(s - JwFileConsts.LianjieSideDefault[w, l]) < 1e-9
                          && TryParse(row.Cells[ColAlong].Value, out double a) && Math.Abs(a - JwFileConsts.LianjieAlongDefault[w, l]) < 1e-9);
            row.DefaultCellStyle.BackColor = changed ? ChangedBack : Color.White;
        }

        private void ResetAll()
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is not ValueTuple<int, int> key) continue;
                var (w, l) = key;
                row.Cells[ColSide].Value = Fmt(JwFileConsts.LianjieSideDefault[w, l]);
                row.Cells[ColAlong].Value = Fmt(JwFileConsts.LianjieAlongDefault[w, l]);
            }
            _deductionOne.Text = Fmt(JwFileConsts.Winner200CodeDeductionOneEndDefault);
            _deductionBoth.Text = Fmt(JwFileConsts.Winner200CodeDeductionBothEndsDefault);
        }

        private void SaveAndClose()
        {
            if (!_grid.EndEdit()) return;
            var side = new double[2, 2];
            var along = new double[2, 2];
            bool changed = false;
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is not ValueTuple<int, int> key) continue;
                var (w, l) = key;
                if (!TryParse(row.Cells[ColSide].Value, out side[w, l]) || !TryParse(row.Cells[ColAlong].Value, out along[w, l]))
                {
                    MessageBox.Show(this, "数値が正しくない行があります。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                changed |= Math.Abs(side[w, l] - JwFileConsts.LianjieSide[w, l]) > 1e-9
                        || Math.Abs(along[w, l] - JwFileConsts.LianjieAlong[w, l]) > 1e-9;
            }
            if (!TryParseDeduction(_deductionOne.Text, out double oneEnd) || !TryParseDeduction(_deductionBoth.Text, out double bothEnds))
            {
                MessageBox.Show(this, $"梁符号の差し引き量（片端・両端）は 0 以上 {LianjieOffsetConfig.MaxValue:0} 以下の数値を入力してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            changed |= Math.Abs(oneEnd - JwFileConsts.Winner200CodeDeductionOneEnd) > 1e-9
                    || Math.Abs(bothEnds - JwFileConsts.Winner200CodeDeductionBothEnds) > 1e-9;
            try
            {
                LianjieOffsetConfig.Save(side, along, oneEnd, bothEnds);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "設定を保存できませんでした。\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (changed)
                MessageBox.Show(this, "保存しました。\n解析済みの階に反映するには、その階を再解析してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
