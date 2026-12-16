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
    /// 2026年12月15日 ダイアログ（LianjieOffsetForm）から「設定」画面に載せる部品へ変更。
    /// 「キャンセル」の代わりに「元に戻す」（RevertRequested：画面側で作り直す）。保存すると Saved。
    /// </summary>
    public class LianjieOffsetPanel : UserControl
    {
        public const string Title = "連結の設定（BR8 取付点の位置）";

        /// <summary>保存した。</summary>
        public event EventHandler? Saved;
        /// <summary>「元に戻す」：保存済みの値で作り直してほしい。</summary>
        public event EventHandler? RevertRequested;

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
        // 2026年12月16日 両側の敗方が 100／200 で、100 側だけに連結がある場合
        private readonly CheckBox _opposite200 = new() { Text = "200 側に連結がなく 100 側だけにある場合も、敗方 200×200 の値を使う", AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
        // 2026年12月16日 両側の敗方を「同じ位置」とみなす中心線の差（mm）
        private readonly TextBox _samePosition = new() { Width = 60, TextAlign = HorizontalAlignment.Right, Margin = new Padding(4, 0, 4, 0) };
        // 2026年12月10日 200×200 勝方の連結端点孔の CSV（Y 座以降）
        private readonly CheckBox _csvManual = new() { Text = "手動で設定する（オフ＝自動：Y = -(孔距/2＋Y 調整量)、横ピッチ＝孔距）", AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
        private readonly TextBox _csvY = CsvBox(70);
        private readonly TextBox _csvHCount = CsvBox(40);
        private readonly TextBox _csvHPitch = CsvBox(70);
        private readonly TextBox _csvVCount = CsvBox(40);
        private readonly TextBox _csvVPitch = CsvBox(70);
        private readonly TextBox _csvMark = CsvBox(60, HorizontalAlignment.Left);
        private readonly TextBox _csvFlange = CsvBox(60, HorizontalAlignment.Left);
        private LianjieCsvTail _lastManualCsv = new();
        private bool _hasLastManual;
        private readonly Label _csvSample = new() { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 4, 0, 0) };
        private readonly AntdUI.Button _btnResetAll = new() { Text = "既定に戻す" };
        private readonly AntdUI.Button _btnSave = new() { Text = "保存", Type = AntdUI.TTypeMini.Primary };
        private readonly AntdUI.Button _btnCancel = new() { Text = "元に戻す" };

        public LianjieOffsetPanel()
        {
            SuspendLayout();
            Text = Title;
            Font = new Font("Meiryo UI", 10F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(860, 560);
            MinimumSize = new Size(760, 540);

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

            // 2026年12月16日 同じ位置の両側に敗方（100 と 200）がある場合の「孔組中心から」
            var oppositeRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(16, 4, 16, 0),
            };
            oppositeRow.Controls.Add(new Label { Text = "両側の敗方の中心線の差", AutoSize = true, Margin = new Padding(0, 4, 0, 0) });
            oppositeRow.Controls.Add(_samePosition);
            var samePositionNote = new Label { Text = "mm 未満＝同じ位置（敗方 200×200 の中心線と値を優先、0＝しない）", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
            oppositeRow.Controls.Add(samePositionNote);
            oppositeRow.SetFlowBreak(samePositionNote, true);
            oppositeRow.Controls.Add(_opposite200);
            _samePosition.Text = Fmt(JwFileConsts.LianjieSamePositionTolerance);
            _samePosition.TextChanged += (_, _) => UpdateDeductionColor(_samePosition, JwFileConsts.LianjieSamePositionToleranceDefault);
            UpdateDeductionColor(_samePosition, JwFileConsts.LianjieSamePositionToleranceDefault);
            _opposite200.Checked = JwFileConsts.LianjieOpposite200Always;
            _opposite200.CheckedChanged += (_, _) => UpdateOppositeColor();
            UpdateOppositeColor();

            var csvGroup = BuildCsvGroup();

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
            Controls.Add(oppositeRow);
            Controls.Add(codeRow);
            Controls.Add(csvGroup);
            Controls.Add(hint);
            Controls.Add(buttons);

            _btnResetAll.Click += (_, _) => ResetAll();
            _btnSave.Click += (_, _) => Save();
            _btnCancel.Click += (_, _) => RevertRequested?.Invoke(this, EventArgs.Empty);
            ResumeLayout(false);
            PerformLayout();
        }

        private void UpdateOppositeColor() =>
            _opposite200.BackColor = _opposite200.Checked != JwFileConsts.LianjieOpposite200AlwaysDefault ? ChangedBack : Color.White;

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
            _opposite200.Checked = JwFileConsts.LianjieOpposite200AlwaysDefault;
            _samePosition.Text = Fmt(JwFileConsts.LianjieSamePositionToleranceDefault);
            _csvManual.Checked = false;
            FillCsv(AutoCsv());
        }

        private static TextBox CsvBox(int width, HorizontalAlignment align = HorizontalAlignment.Right) =>
            new() { Width = width, TextAlign = align, Margin = new Padding(0, 2, 10, 0) };

        /// <summary>現在の設定（勝方 200 の取付点）での自動の値</summary>
        private LianjieCsvTail AutoCsv()
        {
            double side = JwFileConsts.LianjieSide[1, 0];
            if (_grid != null)
                foreach (DataGridViewRow row in _grid.Rows)
                    if (row.Tag is ValueTuple<int, int> k && k == (1, 0) && TryParse(row.Cells[ColSide].Value, out double v)) side = v;
            return LianjieCsvTail.Auto(2 * side);
        }

        /// <summary>
        /// 2026年12月10日 200×200 勝方の連結端点孔の CSV 行：Y 座以降を手動で設定する欄
        /// </summary>
        private Control BuildCsvGroup()
        {
            var group = new GroupBox
            {
                Dock = DockStyle.Bottom,
                Height = 150,
                Text = "CSV：勝方 200×200 の連結端点孔（右面・左面）の Y 座以降",
                Padding = new Padding(12, 4, 12, 4),
            };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
            flow.Controls.Add(_csvManual);
            flow.SetFlowBreak(_csvManual, true);
            void Field(string label, TextBox box)
            {
                flow.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
                flow.Controls.Add(box);
            }
            Field("Y座", _csvY);
            Field("横穴数", _csvHCount);
            Field("横ピッチ", _csvHPitch);
            Field("縦穴数", _csvVCount);
            Field("縦ピッチ", _csvVPitch);
            Field("マーク番号", _csvMark);
            Field("フランジ", _csvFlange);
            flow.SetFlowBreak(_csvFlange, true);
            flow.Controls.Add(_csvSample);
            group.Controls.Add(flow);

            var cur = JwFileConsts.Winner200LianjieCsv;
            _csvManual.Checked = cur.Manual;
            FillCsv(cur.Manual ? cur : AutoCsv());
            _lastManualCsv = cur.Clone();
            // 保存済みの手動値（自動に戻して保存した場合も残っている）。未設定（初期値のまま）なら自動値から始める
            _hasLastManual = cur.Manual || cur.ToCsvTail() != new LianjieCsvTail().ToCsvTail();
            _csvManual.CheckedChanged += (_, _) =>
            {
                if (_csvManual.Checked)
                {
                    // 前回の手動値があればそれ、なければ現在の自動値から始める
                    FillCsv(_hasLastManual ? _lastManualCsv : AutoCsv());
                }
                else
                {
                    if (TryReadCsv(out var typed)) { _lastManualCsv = typed; _hasLastManual = true; }
                    FillCsv(AutoCsv());
                }
                UpdateCsvState();
            };
            foreach (var b in new[] { _csvY, _csvHCount, _csvHPitch, _csvVCount, _csvVPitch, _csvMark, _csvFlange })
                b.TextChanged += (_, _) => UpdateCsvState();
            UpdateCsvState();
            return group;
        }

        private void FillCsv(LianjieCsvTail t)
        {
            _csvY.Text = Fmt(t.Y);
            _csvHCount.Text = t.HorizontalCount.ToString();
            _csvHPitch.Text = Fmt(t.HorizontalPitch);
            _csvVCount.Text = t.VerticalCount.ToString();
            _csvVPitch.Text = Fmt(t.VerticalPitch);
            _csvMark.Text = t.Mark;
            _csvFlange.Text = t.Flange;
        }

        private bool TryReadCsv(out LianjieCsvTail t)
        {
            t = new LianjieCsvTail { Manual = _csvManual.Checked, Mark = _csvMark.Text.Trim(), Flange = _csvFlange.Text.Trim() };
            bool ok = double.TryParse(_csvY.Text, out double y)
                    & int.TryParse(_csvHCount.Text, out int hc)
                    & double.TryParse(_csvHPitch.Text, out double hp)
                    & int.TryParse(_csvVCount.Text, out int vc)
                    & double.TryParse(_csvVPitch.Text, out double vp);
            t.Y = y; t.HorizontalCount = hc; t.HorizontalPitch = hp; t.VerticalCount = vc; t.VerticalPitch = vp;
            return ok && LianjieOffsetConfig.IsValidCsvTail(t);
        }

        private void UpdateCsvState()
        {
            bool manual = _csvManual.Checked;
            foreach (var b in new[] { _csvY, _csvHCount, _csvHPitch, _csvVCount, _csvVPitch, _csvMark, _csvFlange })
                b.ReadOnly = !manual;
            bool ok = TryReadCsv(out var t);
            var back = !manual ? SystemColors.Control : ok ? ChangedBack : Color.MistyRose;
            foreach (var b in new[] { _csvY, _csvHCount, _csvHPitch, _csvVCount, _csvVPitch, _csvMark, _csvFlange })
                b.BackColor = back;
            _csvSample.Text = ok
                ? $"出力例：{JwFileConsts.EllipseDiameter:0.0},絶対,先端,(X座),{t.ToCsvTail()}　（CSV 出力時に反映、再解析は不要）"
                : "数値が正しくありません（穴数は 1～99、ピッチは 0 以上）。";
        }

        private void Save()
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
            if (!TryParseDeduction(_samePosition.Text, out double samePosition))
            {
                MessageBox.Show(this, $"同じ位置とみなす中心線の差は 0 以上 {LianjieOffsetConfig.MaxValue:0} 以下の数値を入力してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!TryReadCsv(out var csv))
            {
                if (_csvManual.Checked)
                {
                    MessageBox.Show(this, "CSV（勝方 200×200 の連結端点孔）の値が正しくありません。\n穴数は 1～99、ピッチは 0 以上の数値を入力してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                csv = JwFileConsts.Winner200LianjieCsv.Clone();
            }
            if (!csv.Manual)
            {
                // 自動のときは最後の手動値を残す（次に手動にしたときの初期値）
                csv = _lastManualCsv.Clone();
                csv.Manual = false;
            }
            changed |= Math.Abs(oneEnd - JwFileConsts.Winner200CodeDeductionOneEnd) > 1e-9
                    || Math.Abs(bothEnds - JwFileConsts.Winner200CodeDeductionBothEnds) > 1e-9;
            changed |= _opposite200.Checked != JwFileConsts.LianjieOpposite200Always
                    || Math.Abs(samePosition - JwFileConsts.LianjieSamePositionTolerance) > 1e-9;
            try
            {
                LianjieOffsetConfig.Save(side, along, oneEnd, bothEnds, csv, _opposite200.Checked, samePosition);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "設定を保存できませんでした。\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (changed)
                MessageBox.Show(this, "保存しました。\n解析済みの階に反映するには、その階を再解析してください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show(this, "保存しました。\n（CSV の連結端点孔の設定は、次の CSV 出力から反映されます）", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Saved?.Invoke(this, EventArgs.Empty);
        }
    }
}
