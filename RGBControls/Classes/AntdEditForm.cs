using System.Collections;
using System.Reflection;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月2日 新規・編集ダイアログの項目定義（SunnyUI の AntdEditOption の代わり。表示のみ）。
    /// 対応：文字列・小数・整数・選択肢（コンボ）。値の取り出しは <see cref="AntdEditForm"/> のインデクサ。
    /// </summary>
    public sealed class AntdEditOption
    {
        public string Text { get; set; } = "";
        public bool AutoLabelWidth { get; set; } = true;

        internal enum Kind { Text, Double, Integer, Combo, Folder }

        internal sealed class Field
        {
            public string Key = "";
            public string Label = "";
            public Kind Kind;
            public object? Value;
            public bool Required;
            public List<string> ItemTexts = new();
            public List<object?> ItemValues = new();
            public string? Placeholder;
        }

        internal readonly List<Field> Fields = new();

        public void AddText(string key, string label, string? value, bool required = false) =>
            Fields.Add(new Field { Key = key, Label = label, Kind = Kind.Text, Value = value ?? "", Required = required });

        public void AddDouble(string key, string label, double value, bool required = false) =>
            Fields.Add(new Field { Key = key, Label = label, Kind = Kind.Double, Value = value, Required = required });

        public void AddInteger(string key, string label, int value) =>
            Fields.Add(new Field { Key = key, Label = label, Kind = Kind.Integer, Value = value });

        /// <summary>2026年12月5日 フォルダ（入力欄＋「参照…」）。値は文字列（空欄可）。</summary>
        public void AddFolder(string key, string label, string? value, string? placeholder = null) =>
            Fields.Add(new Field { Key = key, Label = label, Kind = Kind.Folder, Value = value ?? "", Placeholder = placeholder });

        /// <summary>選択肢。selected は valueMember の値（一致が無ければ先頭）。</summary>
        public void AddCombobox(string key, string label, IEnumerable items, string displayMember, string valueMember, object? selected)
        {
            var f = new Field { Key = key, Label = label, Kind = Kind.Combo };
            foreach (var item in items)
            {
                if (item == null) continue;
                var t = item.GetType();
                var disp = t.GetProperty(displayMember, BindingFlags.Public | BindingFlags.Instance)?.GetValue(item);
                var val = t.GetProperty(valueMember, BindingFlags.Public | BindingFlags.Instance)?.GetValue(item);
                f.ItemTexts.Add(Convert.ToString(disp) ?? "");
                f.ItemValues.Add(val);
            }
            int idx = selected == null ? -1 : f.ItemValues.FindIndex(v => Equals(v, selected) || (v != null && Convert.ToString(v) == Convert.ToString(selected)));
            f.Value = idx < 0 ? (f.ItemValues.Count > 0 ? f.ItemValues[0] : null) : f.ItemValues[idx];
            Fields.Add(f);
        }
    }

    /// <summary>
    /// 2026年12月2日 新規・編集ダイアログ（SunnyUI の AntdEditForm の代わり。AntdUI で描画）。
    /// Render() で項目を作り、ShowDialog() で表示する。OK 時に CheckedData で検証し、false なら閉じない。
    /// </summary>
    public sealed class AntdEditForm : AntdUI.Window
    {
        public delegate bool EditFormCheckHandler(object sender, EditFormEventArgs e);

        public sealed class EditFormEventArgs : EventArgs
        {
            public EditFormEventArgs(AntdEditForm form) { Form = form; }
            public AntdEditForm Form { get; }
        }

        private readonly AntdEditOption _option;
        private readonly Dictionary<string, Control> _editors = new();
        private readonly Dictionary<string, AntdEditOption.Field> _fields = new();
        private readonly TableLayoutPanel _grid = new();
        private readonly FlowLayoutPanel _footer = new();
        private bool _rendered;

        public event EditFormCheckHandler? CheckedData;

        /// <summary>OK で閉じたときに true。</summary>
        public bool IsOK { get; private set; }

        public AntdEditForm(AntdEditOption option)
        {
            _option = option;
            Text = option.Text;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
        }

        /// <summary>項目を組み立てる。ShowDialog の前に一度呼ぶ。</summary>
        public void Render()
        {
            if (_rendered) return;
            _rendered = true;

            const int rowHeight = 52;
            const int headerHeight = 56;
            const int footerHeight = 64;

            // 見出し（ダイアログのタイトル）
            var header = new AntdUI.Label
            {
                Text = _option.Text,
                Font = new Font("Microsoft Sans Serif", 14F, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = headerHeight,
                Padding = new Padding(24, 0, 24, 0),
                TextAlign = ContentAlignment.MiddleLeft,
            };

            // 項目の表（左：項目名 固定幅、右：入力欄 残り全部）
            _grid.Dock = DockStyle.Fill;
            _grid.ColumnCount = 2;
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _grid.Padding = new Padding(24, 8, 24, 8);

            foreach (var f in _option.Fields)
            {
                _fields[f.Key] = f;
                var label = new AntdUI.Label
                {
                    Text = f.Required ? "* " + f.Label : f.Label,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                };
                Control editor = CreateEditor(f);
                editor.Dock = DockStyle.Fill;
                editor.Margin = new Padding(0, 8, 0, 8);
                _editors[f.Key] = editor;
                int row = _grid.RowCount++;
                _grid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
                _grid.Controls.Add(label, 0, row);
                _grid.Controls.Add(editor, 1, row);
            }

            // 下部のボタン
            var ok = new AntdUI.Button { Text = "OK", Type = AntdUI.TTypeMini.Primary, Width = 110, Height = 38 };
            var cancel = new AntdUI.Button { Text = "キャンセル", Width = 120, Height = 38 };
            ok.Click += (s, e) => OnOk();
            cancel.Click += (s, e) => { IsOK = false; DialogResult = DialogResult.Cancel; Close(); };
            _footer.Dock = DockStyle.Bottom;
            _footer.Height = footerHeight;
            _footer.FlowDirection = FlowDirection.RightToLeft;
            _footer.Padding = new Padding(24, 12, 24, 12);
            _footer.Controls.Add(ok);
            _footer.Controls.Add(cancel);

            // Dock は後に追加したものが先に配置される（Fill の表は最初に追加）
            Controls.Add(_grid);
            Controls.Add(_footer);
            Controls.Add(header);

            int rows = _option.Fields.Count;
            ClientSize = new Size(560, headerHeight + footerHeight + rows * rowHeight + 16 + 16);
        }

        private static Control CreateEditor(AntdEditOption.Field f)
        {
            switch (f.Kind)
            {
                case AntdEditOption.Kind.Double:
                case AntdEditOption.Kind.Integer:
                    return new AntdUI.InputNumber
                    {
                        Value = Convert.ToDecimal(f.Value ?? 0),
                        DecimalPlaces = f.Kind == AntdEditOption.Kind.Integer ? 0 : 2,
                        Minimum = 0,
                    };
                case AntdEditOption.Kind.Folder:
                    var input = new AntdUI.Input { Text = Convert.ToString(f.Value) ?? "", PlaceholderText = f.Placeholder ?? "", Dock = DockStyle.Fill };
                    var browse = new AntdUI.Button { Text = "参照…", Dock = DockStyle.Right, Width = 80 };
                    browse.Click += (s, e) =>
                    {
                        using var d = new FolderBrowserDialog();
                        if (Directory.Exists(input.Text)) d.SelectedPath = input.Text;
                        if (d.ShowDialog(input.FindForm()) == DialogResult.OK) input.Text = d.SelectedPath;
                    };
                    var panel = new Panel { Tag = input };
                    panel.Controls.Add(input);
                    panel.Controls.Add(browse);
                    return panel;
                case AntdEditOption.Kind.Combo:
                    var sel = new AntdUI.Select();
                    foreach (var t in f.ItemTexts) sel.Items.Add(t);
                    int idx = f.ItemValues.FindIndex(v => Equals(v, f.Value));
                    sel.SelectedIndex = idx < 0 ? 0 : idx;
                    return sel;
                default:
                    return new AntdUI.Input { Text = Convert.ToString(f.Value) ?? "" };
            }
        }

        private void OnOk()
        {
            if (CheckedData != null)
            {
                foreach (EditFormCheckHandler h in CheckedData.GetInvocationList())
                {
                    if (!h(this, new EditFormEventArgs(this))) return;
                }
            }
            IsOK = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>項目の値。小数・整数は数値、選択肢は選んだ値、文字列は文字列。</summary>
        public object? this[string key]
        {
            get
            {
                if (!_fields.TryGetValue(key, out var f) || !_editors.TryGetValue(key, out var c)) return null;
                switch (f.Kind)
                {
                    case AntdEditOption.Kind.Double:
                        return (double)((AntdUI.InputNumber)c).Value;
                    case AntdEditOption.Kind.Integer:
                        return (int)((AntdUI.InputNumber)c).Value;
                    case AntdEditOption.Kind.Combo:
                        int i = ((AntdUI.Select)c).SelectedIndex;
                        return i >= 0 && i < f.ItemValues.Count ? f.ItemValues[i] : null;
                    case AntdEditOption.Kind.Folder:
                        return ((AntdUI.Input)c.Tag!).Text;
                    default:
                        return ((AntdUI.Input)c).Text;
                }
            }
        }

        /// <summary>検証で不備だった項目へ入力位置を移す。</summary>
        public void SetEditorFocus(string key)
        {
            if (_editors.TryGetValue(key, out var c)) (c.Tag as Control ?? c).Focus();
        }

        /// <summary>2026年12月5日 項目の入力欄（Render 後。フォルダ項目は中の入力欄）。他の項目に合わせて表示を変えるときに使う。</summary>
        public Control? GetEditor(string key) =>
            _editors.TryGetValue(key, out var c) ? c.Tag as Control ?? c : null;
    }
}
