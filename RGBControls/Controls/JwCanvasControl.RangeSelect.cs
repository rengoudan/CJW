using JwShapeCommon;

namespace RGBJWMain.Controls
{
    /// <summary>
    /// 2026年12月2日 ツールバーの「範囲選択」ボタン（EnableRangeSelect のときだけ表示。今は階画面のみ）。
    /// 選択と確定は JwShowBeams.RangeSelect.cs。確定（Enter）は RangeSelectConfirmed で上位の画面へ渡す。
    /// </summary>
    public partial class JwCanvasControl
    {
        private CheckBox? _rangeButton;
        private Control? _rangeSeparator;
        private bool _syncingRange;

        /// <summary>範囲選択で選んだ梁を Enter で確定した。</summary>
        public event EventHandler<IReadOnlyList<JwBeam>>? RangeSelectConfirmed;

        /// <summary>範囲選択ボタンを表示するか。</summary>
        public bool EnableRangeSelect
        {
            get => _rangeButton?.Visible == true;
            set
            {
                if (_rangeButton != null) _rangeButton.Visible = value;
                if (_rangeSeparator != null) _rangeSeparator.Visible = value;
                if (!value) jwShowBeams1.RangeSelectMode = false;
            }
        }

        /// <summary>範囲選択の選択を消す（工区を設定した後など。モードはそのまま）。</summary>
        public void ClearRangeSelection() => jwShowBeams1.ClearRangeSelection();

        /// <summary>工区の色を表示する（工区を設定した結果が図で見えるように）。</summary>
        public void ShowGongquColor()
        {
            if (_layers.Contains(Layer.GongquColor) && _layers.Contains(Layer.Beam)) return;
            _layers.Add(Layer.GongquColor);
            _layers.Add(Layer.Beam);
            _mode = MatchMode();
            ApplyLayers();
            SaveViewState();
        }

        private void InitRangeSelectButton(FlowLayoutPanel bar)
        {
            _rangeSeparator = Separator();
            _rangeButton = new CheckBox
            {
                Text = "範囲選択", Appearance = Appearance.Button, AutoSize = true, FlatStyle = FlatStyle.Flat,
                Padding = new Padding(8, 0, 8, 0), Margin = new Padding(0, 1, 4, 0), TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand, Visible = false,
            };
            _rangeButton.FlatAppearance.BorderColor = Primary;
            _rangeButton.FlatAppearance.CheckedBackColor = Primary;
            _rangeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(225, 238, 255);
            new ToolTip().SetToolTip(_rangeButton, "ドラッグで範囲を囲んで梁を選び、Enter で工区をまとめて設定（Esc で解除・終了）");
            StyleRangeButton();
            _rangeButton.CheckedChanged += (s, e) =>
            {
                StyleRangeButton();
                if (_syncingRange) return;
                if (_rangeButton.Checked && !_layers.Contains(Layer.Beam)) { _layers.Add(Layer.Beam); _mode = MatchMode(); ApplyLayers(); }
                jwShowBeams1.RangeSelectMode = _rangeButton.Checked;
            };
            bar.Controls.Add(_rangeSeparator);
            bar.Controls.Add(_rangeButton);//日期暂时不开放

            // 2026年12月15日 同じ行のボタン（◀ ▶・レイヤー）と高さをそろえる。
            // CheckBox（ボタン表示）の AutoSize は Button と高さの計算が違い、少し低く見えていた。
            // 幅は文字に合わせ、高さは隣の ◀▶ ボタンに合わせる。
            if (_needNext != null)
            {
                _rangeButton.AutoSize = false;
                _rangeButton.Padding = _needNext.Padding;
                _rangeButton.Margin = _needNext.Margin;
                void SyncRangeSize()
                {
                    int w = _rangeButton.GetPreferredSize(Size.Empty).Width;
                    _rangeButton.Size = new Size(w, _needNext.Height);
                }
                SyncRangeSize();
                _needNext.SizeChanged += (s, e) => SyncRangeSize();
                _rangeButton.FontChanged += (s, e) => SyncRangeSize();
            }

            jwShowBeams1.RangeSelectModeChanged += (s, e) =>
            {
                if (_rangeButton.Checked == jwShowBeams1.RangeSelectMode) return;
                _syncingRange = true;
                try { _rangeButton.Checked = jwShowBeams1.RangeSelectMode; }
                finally { _syncingRange = false; }
            };
            jwShowBeams1.RangeSelectionChanged += (s, e) =>
            {
                int n = jwShowBeams1.RangeSelectedBeams.Count;
                SetStatusMessage(n > 0 ? $"範囲選択：{n} 本　Enter で工区設定" : "範囲選択：なし");
            };
            jwShowBeams1.RangeSelectConfirmed += (s, list) => RangeSelectConfirmed?.Invoke(this, list);
        }

        private void StyleRangeButton()
        {
            if (_rangeButton == null) return;
            _rangeButton.ForeColor = _rangeButton.Checked ? Color.White : Primary;
            _rangeButton.BackColor = _rangeButton.Checked ? Primary : Color.White;
        }
    }
}
