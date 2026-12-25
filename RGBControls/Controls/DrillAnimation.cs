using System.Drawing.Drawing2D;

namespace RGBControls.Controls
{
    /// <summary>2026年12月26日 保存中の標題の横に出す小さな動き：ドリルが H 鋼に順に穴をあける（くり返し。進み具合とは無関係）。</summary>
    internal sealed class DrillAnimation : Control
    {
        private const int HoleCount = 4;
        private const float FramesPerHole = 16, HoldFrames = 14;
        private static readonly Color Steel = Color.FromArgb(0xBF, 0xD9, 0xF2);
        private static readonly Color Tool = Color.FromArgb(0x6B, 0x74, 0x80);
        private float _frame;
        private bool _finished;

        public DrillAnimation()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void Step()
        {
            if (_finished) return;
            _frame = (_frame + 1) % (HoleCount * FramesPerHole + HoldFrames);
            Invalidate();
        }

        /// <summary>完了：すべての穴があいた形で止める。</summary>
        public void Finish()
        {
            _finished = true;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // 64×32 の座標で描いて、大きさに合わせる
            var g = e.Graphics;
            float k = Math.Min(Width / 64f, Height / 32f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform((Width - 64 * k) / 2, (Height - 32 * k) / 2);
            g.ScaleTransform(k, k);

            using var steel = new SolidBrush(Steel);
            using var flange = new SolidBrush(SaveDrawingAnimation.BeamColor);
            g.FillRectangle(steel, 2, 18, 60, 10);
            g.FillRectangle(flange, 2, 16, 60, 2.4f);
            g.FillRectangle(flange, 2, 27.6f, 60, 2.4f);

            float at = _frame / FramesPerHole;
            int hole = Math.Min(HoleCount - 1, (int)at);
            float part = at - hole; // 0～0.4 移動、0.4～1 穴あけ
            bool drilling = !_finished && at < HoleCount;
            static float X(int i) => 11 + i * 14;

            using var white = new SolidBrush(Color.White);
            using var edge = new Pen(SaveDrawingAnimation.BeamColor, 1);
            for (int i = 0; i < HoleCount; i++)
            {
                if (drilling && (i > hole || (i == hole && part < 0.7f))) continue;
                g.FillEllipse(white, X(i) - 2.4f, 20.4f, 4.8f, 4.8f);
                g.DrawEllipse(edge, X(i) - 2.4f, 20.4f, 4.8f, 4.8f);
            }
            if (!drilling) return;

            float move = Math.Min(1, part / 0.4f), from = hole == 0 ? X(0) : X(hole - 1);
            float x = from + (X(hole) - from) * move;
            float down = part < 0.4f ? 0 : (float)Math.Sin((part - 0.4f) / 0.6f * Math.PI) * 9;
            using var tool = new SolidBrush(Tool);
            using var bit = new SolidBrush(SaveDrawingAnimation.HoleColor);
            g.FillRectangle(bit, x - 1.2f, 6 + down, 2.4f, 8);
            g.FillRectangle(tool, x - 4, 0, 8, 7 + down);
        }
    }
}
