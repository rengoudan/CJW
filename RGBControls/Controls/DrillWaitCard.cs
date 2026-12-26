using System.Runtime.InteropServices;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月26日 画面を開くまでの待ち表示：ドリルの動き（DrillAnimation）と文字を小さなカードで中央に出す。
    /// 読み込みも画面の作成も UI スレッドで行うので、同じスレッドに出すと動きが止まる
    /// → カードだけ別のスレッド（専用のメッセージループ）で動かす。
    /// 互いの部品には触らず、文字と終了の合図だけを共有する（UI スレッドを待たせない・待たない）。
    /// 使い方：using var card = DrillWaitCard.Show(...); card.Step = "..."; Dispose で消える。
    /// 開く画面があるときは card.CloseWhenReady(form) → その画面が表示され、最初の描画（と読み込み）が終わると消える。
    /// using も付けておくと、画面を作る途中で失敗しても残らない（二重の Dispose は問題ない）。
    /// </summary>
    internal sealed class DrillWaitCard : IDisposable
    {
        /// <summary>これより早く終われば何も出さない（一瞬だけ出てちらつくのを防ぐ）。</summary>
        private const int DelayMs = 200;

        private readonly ManualResetEventSlim _closed = new(false);
        private volatile string _step;

        /// <summary>2 行目の文字（今していること）。</summary>
        public string Step { set => _step = value; }

        private DrillWaitCard(string step) => _step = step;

        /// <summary>owner の中央に出す（UI スレッドで呼ぶ）。</summary>
        public static DrillWaitCard Show(Control? owner, string title, string step)
        {
            var card = new DrillWaitCard(step);
            var top = owner?.TopLevelControl ?? owner ?? Form.ActiveForm ?? Application.OpenForms.Cast<Form>().LastOrDefault();
            if (top == null) return card; // 出す場所が無い（表示だけなので何もしない）
            // 最小化中などは画面の中央
            var area = top is Form { WindowState: not FormWindowState.Minimized, Visible: true } ? top.Bounds : Screen.FromControl(top).WorkingArea;
            int dpi = top.DeviceDpi;
            var thread = new Thread(() =>
            {
                try
                {
                    if (card._closed.Wait(DelayMs)) return;
                    using var form = new CardForm(card, title, area, dpi);
                    Application.Run(form);
                }
                catch (Exception ex)
                {
                    JwLogging.AppLog.Warn(ex, "待ち表示を出せませんでした"); // 表示だけなので、開く処理は続ける
                }
            })
            { IsBackground = true, Name = "DrillWaitCard" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return card;
        }

        public void Dispose() => _closed.Set();

        /// <summary>
        /// 2026年12月27日 form が表示され、最初の描画が終わるまで出し続ける（ShowDialog／Show の前に呼ぶ）。
        /// 表示した後に読み込む画面は loaded も待つ（失敗したときも完了にすること：エラー画面に重ならないように）。
        /// </summary>
        public void CloseWhenReady(Form form, Task? loaded = null)
        {
            form.FormClosed += (_, _) => Dispose();
            // Shown は使わない：画面の Load で例外が出ると発生せず、待ち表示が残る。
            // 窓ができたときに予約しておけば、Load・表示の後のメッセージ処理で動く
            bool started = false;
            void Start()
            {
                if (started) return;
                started = true;
                form.BeginInvoke(new Action(CloseAfterPaint));
            }
            if (form.IsHandleCreated) Start();
            else form.HandleCreated += (_, _) => Start();

            async void CloseAfterPaint()
            {
                try
                {
                    if (loaded != null) await loaded;
                    await FirstPaintAsync();
                }
                finally { Dispose(); }
            }
        }

        /// <summary>たまっている処理（最初の描画・待っている間のクリックを含む）がすべて終わるまで待つ。</summary>
        public static async Task FirstPaintAsync()
        {
            var idle = new TaskCompletionSource();
            void OnIdle(object? s, EventArgs e) => idle.TrySetResult();
            Application.Idle += OnIdle;
            try { await Task.WhenAny(idle.Task, Task.Delay(5000)); } // 描画が続いて暇にならなくても、待ち表示は必ず消す
            finally { Application.Idle -= OnIdle; }
        }

        private sealed class CardForm : Form
        {
            private readonly DrillWaitCard _card;
            private readonly DrillAnimation _drill;
            private readonly Label _step;
            private readonly System.Windows.Forms.Timer _timer = new() { Interval = 40 };

            public CardForm(DrillWaitCard card, string title, Rectangle area, int dpi)
            {
                int px(float v) => (int)Math.Round(v * dpi / 96f);
                _card = card;
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                BackColor = Color.White;
                Padding = new Padding(px(16), px(18), px(16), px(12));
                Size = new Size(px(320), px(168));
                Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);

                // 文字の大きさはカードの DPI に合わせて px で決める（このスレッドの既定 DPI に頼らない）
                var family = (SystemFonts.MessageBoxFont ?? Font).FontFamily;
                Label Row(float size, FontStyle style, Color color, float height) => new()
                {
                    Dock = DockStyle.Bottom, Height = px(height), ForeColor = color, AutoEllipsis = true, UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleCenter, Font = new Font(family, px(size), style, GraphicsUnit.Pixel),
                };
                _drill = new DrillAnimation { Dock = DockStyle.Fill };
                var head = Row(15, FontStyle.Bold, Color.FromArgb(0x26, 0x32, 0x38), 32);
                head.Text = title;
                _step = Row(12, FontStyle.Regular, Color.FromArgb(0x6B, 0x74, 0x80), 24);
                _step.Text = card._step;
                Controls.Add(_drill);
                Controls.Add(head);
                Controls.Add(_step);

                _timer.Tick += (s, e) => Tick();
                _timer.Start();
            }

            private void Tick()
            {
                if (_card._closed.IsSet)
                {
                    _timer.Stop();
                    Close();
                    return;
                }
                // 開く画面の上に出すため最前面にしているので、ほかのアプリに切り替えている間は隠す
                SetVisibleAlpha(IsOurAppActive());
                if (_step.Text != _card._step) _step.Text = _card._step;
                _drill.Step();
            }

            /// <summary>
            /// WS_EX_LAYERED の窓は SetLayeredWindowAttributes を呼ぶまで画面に出ない（窓はあっても見えない）。
            /// Form.Opacity は 1 のとき何も設定しないので使わず、直接設定する。
            /// </summary>
            private void SetVisibleAlpha(bool visible)
            {
                if (_shown == visible) return;
                if (SetLayeredWindowAttributes(Handle, 0, visible ? (byte)255 : (byte)0, 2 /* LWA_ALPHA */)) _shown = visible;
            }

            private bool? _shown;

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                _shown = null;
                SetVisibleAlpha(IsOurAppActive());
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using var pen = new Pen(Color.FromArgb(0xC5, 0xCC, 0xD3));
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }

            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
                    var cp = base.CreateParams;
                    // フォーカスを取らない・Alt+Tab に出さない・クリックは下の窓へ通す
                    cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
                    return cp;
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _timer.Dispose();
                base.Dispose(disposing);
            }

            private static bool IsOurAppActive()
            {
                var window = GetForegroundWindow();
                if (window == IntPtr.Zero) return true; // 窓の切り替わりの途中
                GetWindowThreadProcessId(window, out uint pid);
                return pid == (uint)Environment.ProcessId;
            }

            [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint colorKey, byte alpha, uint flags);
            [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        }
    }
}
