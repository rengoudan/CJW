using JwCore;
using JwServices;
using JwShapeCommon;
using RGBControls.Classes;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年12月10日 土台梁符号の登録。
    /// 土台の図面は人手で処理するため、土台で使った梁符号をここで登録する。建方の図面を解析するとき、
    /// 計算した梁符号の基準が土台にあれば、土台の最大の尾字母の次へ顺延する（JwShapeCommon.BeamCodeRules）。
    ///   ・1 行に 1 つ（カンマ・空白区切りの貼り付けも可）。全角→半角・大文字に揃える。
    ///   ・同じ基準（B12A と B12C など）は尾字母が最大の 1 つだけ保存する（保存前に確認）。
    ///   ・土台に梁が無い工事は「土台梁符号なし（確認済み）」にチェックする。
    ///   ・内容が変わり、解析済みの階があれば、梁番号の一括付け直しを勧める。
    /// </summary>
    public sealed class DodaiBeamCodeForm : Form
    {
        /// <summary>登録画面を開く。保存したら true。</summary>
        public static bool Edit(IWin32Window? owner, JwProjectMainData main)
        {
            using var f = new DodaiBeamCodeForm(main);
            return f.ShowDialog(owner) == DialogResult.OK;
        }

        private readonly JwProjectMainData _main;
        private readonly TextBox _input;
        private readonly ListView _preview;
        private readonly Label _summary;
        private readonly CheckBox _none;
        private readonly Button _ok;

        private static JwProjectMainService Service => ServiceFactory.GetInstance().CreateJwProjectMainService();

        private DodaiBeamCodeForm(JwProjectMainData main)
        {
            _main = main;
            float k = DeviceDpi / 96f;
            Text = $"土台梁符号　{main.ProjectName}";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size((int)(760 * k), (int)(620 * k));
            MinimumSize = new Size((int)(560 * k), (int)(420 * k));
            ShowInTaskbar = false;
            MinimizeBox = false;
            Font = new Font("Microsoft Sans Serif", 10.5f); // UiFont が日本語 UI フォントへ置き換える

            var header = new Label
            {
                Dock = DockStyle.Top,
                Height = (int)(64 * k),
                Padding = new Padding(10, 8, 10, 0),
                Text = "土台図面で使った梁符号を入力してください（1 行に 1 つ。Excel などからの貼り付け可）。" + Environment.NewLine
                       + "建方図面の梁符号が土台と重なる場合、土台の最大の符号の次へ顺延します（例：土台 B12A → 建方 B12B）。",
            };

            _input = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font(FontFamily.GenericMonospace, 11f),
            };
            _input.TextChanged += (s, e) => RefreshPreview();
            var inputBox = new GroupBox { Text = "入力", Dock = DockStyle.Fill, Padding = new Padding(6) };
            inputBox.Controls.Add(_input);
            var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 4, 0) };
            left.Controls.Add(inputBox);

            _preview = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            _preview.Columns.Add("梁符号", (int)(110 * k));
            _preview.Columns.Add("備考", (int)(170 * k));
            var previewBox = new GroupBox { Text = "保存される内容", Dock = DockStyle.Fill, Padding = new Padding(6) };
            previewBox.Controls.Add(_preview);
            var right = new Panel { Dock = DockStyle.Right, Width = (int)(330 * k), Padding = new Padding(4, 0, 8, 0) };
            right.Controls.Add(previewBox);

            _summary = new Label { AutoSize = true, Location = new Point((int)(12 * k), (int)(6 * k)) };
            _none = new CheckBox { Text = "土台梁符号なし（確認済み）", AutoSize = true, Location = new Point((int)(12 * k), (int)(30 * k)) };
            _none.CheckedChanged += (s, e) => { _input.Enabled = !_none.Checked; RefreshPreview(); };

            _ok = new Button { Text = "保存", AutoSize = true, Padding = new Padding(16, 2, 16, 2) };
            _ok.Click += async (s, e) => await SaveAsync();
            var cancel = new Button { Text = "キャンセル", AutoSize = true, Padding = new Padding(16, 2, 16, 2), DialogResult = DialogResult.Cancel };
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = (int)(64 * k) };
            bottom.Controls.AddRange(new Control[] { _summary, _none, _ok, cancel });
            bottom.Layout += (s, e) =>
            {
                cancel.Location = new Point(bottom.ClientSize.Width - cancel.Width - 12, (int)(16 * k));
                _ok.Location = new Point(cancel.Left - _ok.Width - 8, cancel.Top);
            };
            CancelButton = cancel;

            Controls.Add(left);
            Controls.Add(right);
            Controls.Add(bottom);
            Controls.Add(header);
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FormLayoutHelper.FitToWorkingArea(this);
            try
            {
                var codes = await Service.GetDodaiBeamCodesAsync(_main.Id);
                var status = await Service.GetDodaiStatusAsync(_main.Id);
                _input.Text = string.Join(Environment.NewLine, codes);
                _none.Checked = status.NoDodaiBeamCode && codes.Count == 0;
                RefreshPreview();
            }
            catch (Exception ex)
            {
                RGBControls.Errors.ErrorReporter.Report(ex, "土台梁符号を読み込めませんでした。");
            }
        }

        private static IEnumerable<string> SplitInput(string text) =>
            text.Split(new[] { '\r', '\n', ',', '、', '，', '\t', ' ', '　', ';' }, StringSplitOptions.RemoveEmptyEntries);

        private (List<string> Kept, List<(string Removed, string KeptAs)> Merged, List<string> Invalid) Current() =>
            _none.Checked ? (new List<string>(), new List<(string, string)>(), new List<string>())
                          : BeamCodeRules.Consolidate(SplitInput(_input.Text));

        private void RefreshPreview()
        {
            var (kept, merged, invalid) = Current();
            _preview.BeginUpdate();
            _preview.Items.Clear();
            foreach (var c in kept)
            {
                var merges = merged.Where(m => m.KeptAs == c).Select(m => m.Removed).ToList();
                _preview.Items.Add(new ListViewItem(new[] { c, merges.Count > 0 ? $"{string.Join("・", merges)} をまとめる" : "" }));
            }
            foreach (var c in invalid)
                _preview.Items.Add(new ListViewItem(new[] { c, "⚠ 梁符号の形式ではありません" }) { ForeColor = Color.Firebrick });
            _preview.EndUpdate();

            _summary.Text = _none.Checked
                ? "土台梁符号なしとして保存します。"
                : $"保存 {kept.Count} 件" + (merged.Count > 0 ? $"・まとめる {merged.Count} 件" : "") + (invalid.Count > 0 ? $"・形式エラー {invalid.Count} 件" : "");
            _summary.ForeColor = invalid.Count > 0 ? Color.Firebrick : SystemColors.ControlText;
        }

        private async Task SaveAsync()
        {
            var (kept, merged, invalid) = Current();
            if (invalid.Count > 0)
            {
                UiMsg.ShowError("梁符号の形式ではないものがあります。直してから保存してください。" + Environment.NewLine + string.Join("、", invalid));
                return;
            }
            if (!_none.Checked && kept.Count == 0)
            {
                UiMsg.ShowWarning("土台梁符号を 1 つ以上入力するか、「土台梁符号なし（確認済み）」にチェックしてください。");
                return;
            }
            if (merged.Count > 0)
            {
                var lines = merged.GroupBy(m => m.KeptAs)
                    .Select(g => $"{string.Join("・", g.Select(m => m.Removed))} → {g.Key} のみ残します");
                if (!UiMsg.ShowAsk("同じ梁符号（基準が同じもの）は尾字母が最大の 1 つだけ保存します。" + Environment.NewLine
                                   + string.Join(Environment.NewLine, lines) + Environment.NewLine + "よろしいですか？"))
                    return;
            }

            _ok.Enabled = false;
            try
            {
                var service = Service;
                bool changed = await service.SaveDodaiBeamCodesAsync(_main.Id, kept, _none.Checked);
                _main.NoDodaiBeamCode = kept.Count == 0 && _none.Checked;
                if (changed && await service.GetParsedFloorCountAsync(_main.Id) > 0
                    && UiMsg.ShowAsk("土台梁符号が変更されました。" + Environment.NewLine
                                     + "取り込み済みの階の梁番号は、まだ以前の土台梁符号で付けられています。" + Environment.NewLine
                                     + "今すぐ梁番号を一括で付け直しますか？（後で工事一覧の右クリック「梁番号の一括付け直し」からも実行できます）"))
                {
                    await service.UnifyBeamCode(_main.Id);
                    UiMsg.ShowOk($"工事 {_main.ProjectName} の梁番号を付け直しました。");
                }
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                RGBControls.Errors.ErrorReporter.Report(ex, "土台梁符号を保存できませんでした。");
            }
            finally
            {
                _ok.Enabled = true;
            }
        }
    }
}
