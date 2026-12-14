using JwCore;
using JwShapeCommon;
using RGBControls.Classes;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年12月1日 穴の由来（HoleCreateFrom）ごとに、上・中・下のどこへ穴をあけるかを設定する（全体共通）。
    /// 通常方式と最少方式（階の「穴あけ方式」）の2表。保存先は本機の appconfig.json（HoleRules）。
    /// 変更は再解析したデータから反映される。
    /// 2026年12月15日 ダイアログ（HoleFlagRuleForm）から「設定」画面に載せる部品へ変更。
    /// 「キャンセル」の代わりに「元に戻す」（RevertRequested：画面側で作り直す）。保存すると Saved。
    /// </summary>
    public class HoleFlagRulePanel : UserControl
    {
        public const string Title = "穴の設定（由来ごとの上・中・下）";

        /// <summary>保存した。</summary>
        public event EventHandler? Saved;
        /// <summary>「元に戻す」：保存済みの値で作り直してほしい。</summary>
        public event EventHandler? RevertRequested;

        private static readonly Color ChangedBack = Color.FromArgb(255, 247, 214);
        private static readonly Color HintColor = Color.FromArgb(212, 107, 8);

        private readonly DataGridView _gridNormal;
        private readonly DataGridView _gridMinimal;
        private readonly AntdUI.Button _btnResetRow = new() { Text = "選択行を既定に戻す" };
        private readonly AntdUI.Button _btnResetAll = new() { Text = "すべて既定に戻す" };
        private readonly AntdUI.Button _btnSave = new() { Text = "保存", Type = AntdUI.TTypeMini.Primary };
        private readonly AntdUI.Button _btnCancel = new() { Text = "元に戻す" };

        private const int ColTop = 1, ColCenter = 2, ColBottom = 3;
        private DataGridView? _activeGrid;

        // 2026年12月1日 G 端の上下追加穴と柱（K柱・下階柱）の穴の最小間隔（JwFileConsts.GExtraPillarMinGap）
        private readonly NumericUpDown _gapInput = new()
        {
            Minimum = 0,
            Maximum = (decimal)HoleRuleConfig.MaxGap,
            DecimalPlaces = 1,
            Increment = 1,
            Width = 90,
            TextAlign = HorizontalAlignment.Right,
            Margin = new Padding(6, 4, 4, 0),
        };
        private Panel? _gapPanel;

        public HoleFlagRulePanel()
        {
            SuspendLayout(); // 2026年12月3日 下の寸法（96 DPI 基準）を表示スケールに合わせて拡大する（AutoScaleDimensions が無いと拡大されなかった）
            Text = Title;
            Font = new Font("Meiryo UI", 10F);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(980, 590);
            MinimumSize = new Size(760, 490);

            var hint = new Label
            {
                Dock = DockStyle.Top,
                Height = 52,
                Padding = new Padding(16, 8, 16, 0),
                ForeColor = HintColor,
                Text = "※ 変更は保存後に解析（再解析）したデータから反映されます。解析済みの階の穴は、再解析するまで変わりません。\n" +
                       "　 全体共通の設定です（顧客に関係なく、本機の appconfig.json に保存されます）。黄色の行は既定値から変更されています。",
            };

            _gridNormal = CreateGrid();
            _gridMinimal = CreateGrid();
            Fill(_gridNormal, false);
            Fill(_gridMinimal, true);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(12, 4, 12, 4) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.Controls.Add(Caption("通常の穴あけ方式"), 0, 0);
            body.Controls.Add(Caption("最少の穴あけ方式"), 1, 0);
            body.Controls.Add(_gridNormal, 0, 1);
            body.Controls.Add(_gridMinimal, 1, 1);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 52,
                Padding = new Padding(12, 6, 12, 6),
            };
            foreach (var b in new[] { _btnCancel, _btnSave, _btnResetAll, _btnResetRow })
            {
                b.Size = new Size(b == _btnSave || b == _btnCancel ? 100 : 170, 38);
                buttons.Controls.Add(b);
            }

            Controls.Add(body);
            Controls.Add(hint);
            Controls.Add(CreateGapPanel());
            Controls.Add(buttons);

            _btnResetRow.Click += (_, _) => ResetSelectedRows();
            _btnResetAll.Click += (_, _) => ResetAll();
            _btnSave.Click += (_, _) => Save();
            _btnCancel.Click += (_, _) => RevertRequested?.Invoke(this, EventArgs.Empty);
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>
        /// 2026年12月1日 G 端の上下追加穴と柱の穴の最小間隔。表の下に置く。
        /// G 端の上下は G 中心と梁内側 56mm の 2 列。追加列が柱の上下穴とこの値未満なら追加列を削除し、その梁を要確認にする。
        /// </summary>
        private Control CreateGapPanel()
        {
            _gapInput.Value = (decimal)Math.Clamp(JwFileConsts.GExtraPillarMinGap, 0, HoleRuleConfig.MaxGap);
            _gapInput.ValueChanged += (_, _) => UpdateGapColor();

            var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false };
            row.Controls.Add(new Label
            {
                Text = "G 端の上下追加穴と柱（K柱・下階柱）の上下穴の最小間隔",
                AutoSize = true,
                Margin = new Padding(0, 8, 0, 0),
                Font = new Font("Meiryo UI", 10F, FontStyle.Bold),
            });
            row.Controls.Add(_gapInput);
            row.Controls.Add(new Label { Text = $"mm（既定 {JwFileConsts.GExtraPillarMinGapDefault:0}、0 = 削除しない）", AutoSize = true, Margin = new Padding(0, 8, 0, 0) });

            var note = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                ForeColor = HintColor,
                Text = "※ 中心距がこの値未満のとき、柱の上下穴を残して G 端の追加穴（上下 2 個）を削除し、その梁を「要確認」にします。",
            };

            _gapPanel = new Panel { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(16, 4, 16, 0) };
            _gapPanel.Controls.Add(note);
            _gapPanel.Controls.Add(row);
            UpdateGapColor();
            return _gapPanel;
        }

        private double GapValue => (double)_gapInput.Value;

        private void UpdateGapColor()
        {
            if (_gapPanel != null)
                _gapPanel.BackColor = Math.Abs(GapValue - JwFileConsts.GExtraPillarMinGapDefault) > 1e-9 ? ChangedBack : SystemColors.Control;
        }

        private static Label Caption(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Meiryo UI", 10.5F, FontStyle.Bold),
        };

        /// <summary>画面に出す名前（由来の日本語名＋列挙名）。</summary>
        private static string DisplayName(HoleCreateFrom from) => from switch
        {
            HoleCreateFrom.Pillar => "柱",
            HoleCreateFrom.DownPillar => "下階柱",
            HoleCreateFrom.JieChu => "接触（勝方）",
            HoleCreateFrom.JieChuG => "接触 G",
            HoleCreateFrom.FengeJ => "分割 J",
            HoleCreateFrom.AddedHole => "追加穴",
            HoleCreateFrom.Lianjie => "連結",
            _ => from.ToString(),
        } + $"（{from}）";

        private static string FlagsText((bool top, bool center, bool bottom) f)
        {
            var parts = new List<string>();
            if (f.top) parts.Add("上");
            if (f.center) parts.Add("中");
            if (f.bottom) parts.Add("下");
            return parts.Count == 0 ? "なし" : string.Join("・", parts);
        }

        private DataGridView CreateGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Margin = new Padding(4),
            };
            grid.RowTemplate.Height = 32;
            grid.Enter += (_, _) => _activeGrid = grid;
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "穴の由来", ReadOnly = true, FillWeight = 180 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "上", FillWeight = 50 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "中", FillWeight = 50 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "下", FillWeight = 50 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "既定値", ReadOnly = true, FillWeight = 90 });
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;

            // チェックをすぐ確定させて、変更行の色を更新する
            grid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += (_, e) =>
            {
                if (e.RowIndex >= 0) UpdateRowColor(grid, grid.Rows[e.RowIndex]);
            };
            return grid;
        }

        private void Fill(DataGridView grid, bool minimal)
        {
            grid.Rows.Clear();
            foreach (HoleCreateFrom from in Enum.GetValues(typeof(HoleCreateFrom)))
            {
                if (from == HoleCreateFrom.Manual) continue; // 2026年12月4日 手動追加は面をその場で選ぶので、解析ルールの対象外
                var cur = HoleFlagRules.Get(minimal, from);
                var def = HoleFlagRules.GetDefault(minimal, from);
                int i = grid.Rows.Add(DisplayName(from), cur.top, cur.center, cur.bottom, FlagsText(def));
                var row = grid.Rows[i];
                row.Tag = from;
                UpdateRowColor(grid, row);
            }
        }

        private static bool IsMinimal(DataGridView grid, HoleFlagRulePanel form) => grid == form._gridMinimal;

        private (bool top, bool center, bool bottom) RowFlags(DataGridViewRow row) =>
            (row.Cells[ColTop].Value is true, row.Cells[ColCenter].Value is true, row.Cells[ColBottom].Value is true);

        private void UpdateRowColor(DataGridView grid, DataGridViewRow row)
        {
            if (row.Tag is not HoleCreateFrom from) return;
            bool changed = RowFlags(row) != HoleFlagRules.GetDefault(IsMinimal(grid, this), from);
            row.DefaultCellStyle.BackColor = changed ? ChangedBack : Color.White;
        }

        private void SetRow(DataGridView grid, DataGridViewRow row, (bool top, bool center, bool bottom) f)
        {
            row.Cells[ColTop].Value = f.top;
            row.Cells[ColCenter].Value = f.center;
            row.Cells[ColBottom].Value = f.bottom;
            UpdateRowColor(grid, row);
        }

        private void ResetSelectedRows()
        {
            // ボタンを押すとフォーカスが移るので、最後に操作した表を対象にする
            var grid = _activeGrid;
            if (grid == null) return;
            foreach (DataGridViewRow row in grid.SelectedRows)
                if (row.Tag is HoleCreateFrom from)
                    SetRow(grid, row, HoleFlagRules.GetDefault(IsMinimal(grid, this), from));
        }

        private void ResetAll()
        {
            if (MessageBox.Show(this, "通常・最少の両方の表を既定値に戻しますか？（保存するまで反映されません）",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            foreach (var grid in new[] { _gridNormal, _gridMinimal })
                foreach (DataGridViewRow row in grid.Rows)
                    if (row.Tag is HoleCreateFrom from)
                        SetRow(grid, row, HoleFlagRules.GetDefault(IsMinimal(grid, this), from));
            _gapInput.Value = (decimal)JwFileConsts.GExtraPillarMinGapDefault;
        }

        private Dictionary<HoleCreateFrom, (bool top, bool center, bool bottom)> Collect(DataGridView grid)
        {
            grid.EndEdit();
            return grid.Rows.Cast<DataGridViewRow>()
                .Where(r => r.Tag is HoleCreateFrom)
                .ToDictionary(r => (HoleCreateFrom)r.Tag!, RowFlags);
        }

        private void Save()
        {
            var normal = Collect(_gridNormal);
            var minimal = Collect(_gridMinimal);
            bool changed = normal.Any(kv => kv.Value != HoleFlagRules.Get(false, kv.Key))
                        || minimal.Any(kv => kv.Value != HoleFlagRules.Get(true, kv.Key));
            bool gapChanged = Math.Abs(GapValue - JwFileConsts.GExtraPillarMinGap) > 1e-9;
            try
            {
                HoleRuleConfig.Save(normal, minimal, GapValue);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "設定を保存できませんでした。\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (changed || gapChanged)
                MessageBox.Show(this, "保存しました。\n解析済みの階に反映するには、その階を再解析してください。" +
                    (gapChanged ? "\n（G 端追加穴の最小間隔は、階・梁を開き直すと穴の図・CSV に反映されます。工事一覧の「要確認」は再解析・保存で更新されます）" : ""),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show(this, "保存しました（変更はありません）。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Saved?.Invoke(this, EventArgs.Empty);
        }
    }
}
