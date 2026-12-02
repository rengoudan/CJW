using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月2日 SunnyUI の UIComboBox の代わり（AntdUI.Select を包む）。
    /// DataSource / DisplayMember / ValueMember / SelectedItem / SelectedValue を従来どおり使えるようにする（表示のみ）。
    /// </summary>
    public class AntdCombo : AntdUI.Select
    {
        private readonly List<object> _items = new();
        private object? _dataSource;
        private string? _displayMember;
        private string? _valueMember;

        public object? DataSource
        {
            get => _dataSource;
            set { _dataSource = value; Rebuild(); }
        }

        public string? DisplayMember
        {
            get => _displayMember;
            set { _displayMember = value; Rebuild(); }
        }

        public string? ValueMember
        {
            get => _valueMember;
            set { _valueMember = value; Rebuild(); }
        }

        private void Rebuild()
        {
            _items.Clear();
            Items.Clear();
            if (_dataSource is IEnumerable src && !(_dataSource is string))
            {
                foreach (var item in src)
                {
                    if (item == null) continue;
                    _items.Add(item);
                    Items.Add(Text1(item, _displayMember));
                }
            }
            SelectedIndex = _items.Count > 0 ? 0 : -1;
        }

        private static string Text1(object item, string? member)
        {
            if (string.IsNullOrEmpty(member)) return Convert.ToString(item) ?? "";
            var p = item.GetType().GetProperty(member, BindingFlags.Public | BindingFlags.Instance);
            return Convert.ToString(p?.GetValue(item)) ?? "";
        }

        private object? ValueOf(object item)
        {
            if (string.IsNullOrEmpty(_valueMember)) return item;
            var p = item.GetType().GetProperty(_valueMember!, BindingFlags.Public | BindingFlags.Instance);
            return p?.GetValue(item);
        }

        /// <summary>
        /// 候補の項目。DataSource で入れた場合は _items、Designer などで Items に直接入れた場合は Items の内容
        /// （SelectedIndex は Items の並びと一致する）。
        /// </summary>
        private IReadOnlyList<object> Candidates()
        {
            if (_items.Count > 0 || Items.Count == 0) return _items;
            return Items.Cast<object>().ToList();
        }

        /// <summary>選んだ項目（データソースの要素）。</summary>
        public object? SelectedItem
        {
            get
            {
                var c = Candidates();
                return SelectedIndex >= 0 && SelectedIndex < c.Count ? c[SelectedIndex] : null;
            }
            set
            {
                int i = value == null ? -1 : Candidates().ToList().IndexOf(value);
                if (i >= 0) SelectedIndex = i;
            }
        }

        /// <summary>選んだ項目の ValueMember の値。</summary>
        public object? SelectedValue
        {
            get
            {
                var c = Candidates();
                return SelectedIndex >= 0 && SelectedIndex < c.Count ? ValueOf(c[SelectedIndex]) : null;
            }
            set
            {
                var c = Candidates();
                if (value == null)
                {
                    SelectedIndex = -1; // null は選択解除
                    return;
                }
                for (int i = 0; i < c.Count; i++)
                {
                    var v = ValueOf(c[i]);
                    if (Equals(v, value) || (v != null && value != null && Convert.ToString(v) == Convert.ToString(value)))
                    {
                        SelectedIndex = i;
                        return;
                    }
                }
            }
        }
    }

    /// <summary>
    /// 2026年12月2日 SunnyUI の UIDoubleUpDown の代わり（AntdUI.InputNumber を包む）。Value・Min・Max は double。
    /// </summary>
    public class AntdNumber : AntdUI.InputNumber
    {
        /// <summary>旧 UIDoubleUpDown.ValueChanged（値が変わったとき）。</summary>
        public event Action<object, double>? ValueChanged;

        public AntdNumber()
        {
            base.ValueChanged += (s, v) => ValueChanged?.Invoke(this, (double)v.Value);
        }

        public new double Value
        {
            get => (double)base.Value;
            set => base.Value = (decimal)value;
        }

        public new double Maximum
        {
            get => (double)(base.Maximum ?? 0);
            set => base.Maximum = (decimal)value;
        }

        public new double Minimum
        {
            get => (double)(base.Minimum ?? 0);
            set => base.Minimum = (decimal)value;
        }
    }

    /// <summary>
    /// 2026年12月2日 SunnyUI の UISwitch の代わり（AntdUI.Switch を包む）。Active / ActiveText / InActiveText を使える。
    /// </summary>
    public class AntdSwitch : AntdUI.Switch
    {
        /// <summary>旧 UISwitch.ValueChanged（オン・オフが変わったとき）。</summary>
        public event Action<object, bool>? ValueChanged;

        public AntdSwitch()
        {
            CheckedChanged += (s, e) => ValueChanged?.Invoke(this, Checked);
        }

        public bool Active
        {
            get => Checked;
            set => Checked = value;
        }

        public string? ActiveText
        {
            get => CheckedText;
            set => CheckedText = value;
        }

        public string? InActiveText
        {
            get => UnCheckedText;
            set => UnCheckedText = value;
        }
    }
}
