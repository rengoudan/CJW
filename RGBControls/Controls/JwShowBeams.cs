using JwCore;
using JwShapeCommon;
using NPOI.SS.Formula.Functions;
using RGBJWMain.Forms;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RGBJWMain.Controls
{
    public partial class JwShowBeams : Control
    {
        public JwShowBeams()
        {
            _startpoint = new Point(10, 10);
            this.BackColor = Color.Black;
            InitializeComponent();
            GlobalEvent.GetGlobalEvent().ControlSelectedSquareEvent += controlSelectedEvent;
            //GlobalEvent.GetGlobalEvent().RefreshShowBeamsEvent += GlobalEvent_RefreshShowBeamsEvent;
            this.MouseWheel += JwShowBeams_MouseWheel;
            this.MouseClick += JwShowBeams_MouseClick;
            InitInteraction(); // 2026年11月23日 ホイール拡大・ドラッグ移動・ホバー情報など（JwShowBeams.Interaction.cs）
            this.SetStyle(ControlStyles.AllPaintingInWmPaint |
              ControlStyles.UserPaint |
              ControlStyles.OptimizedDoubleBuffer, true);
            this.UpdateStyles();
        }

        private void GlobalEvent_RefreshShowBeamsEvent(object? sender, EventArgs e)
        {
            // 2026年11月23日 色も取り直す（JwShowBeams.Colors.cs）。購読は OnHandleCreated で行う
            if (IsDisposed || !IsHandleCreated) return;
            Rehua();
        }

        private void controlSelectedEvent(object sender, ControlSelectedSquareArgs e)
        {
            if (e.IsLianjie)
            {
                if(CanvasDraw != null && CanvasDraw.LianjieLines != null)
                {
                    var lianjies = CanvasDraw.LianjieLines;
                    if (lianjies.Count > 0)
                    {
                        foreach (var lj in lianjies)
                        {
                            if(lj.Id == e.Id&&lj.IsSelected)
                            {
                                
                            }
                            else
                            {
                                lj.IsSelected = false;
                                if (lj.Id==e.Id)
                                {
                                    lj.IsSelected = true;
                                }
                                Invalidate();
                            }
                        }
                        //Invalidate();
                    }
                    
                }
                
            }
            else
            {
                if (e.DrawShapeType == DrawShapeType.LinkPart)
                {
                    if(_canvasDraw != null)
                    {
                        if(_canvasDraw.links != null)
                        {
                            if (_canvasDraw.links.Count > 0)
                            {
                                foreach (var link in _canvasDraw.links)
                                {
                                    if (link.LinkPart.Id == e.Id)
                                    {
                                        link.IsSelected = true;
                                    }
                                    else
                                    {
                                        link.IsSelected = false;
                                    }
                                    Invalidate();
                                }
                            }
                        }
                        
                    }
                    
                }
                else
                {
                    if (HasCreated && _bounds != null)
                    {
                        if (_bounds.Count(t => t.ShapeType == e.DrawShapeType) > 0)
                        {
                            var fwlst = _bounds.Where(t => t.ShapeType == e.DrawShapeType).ToList();
                            foreach (var t in fwlst)
                            {
                                if (t.JwSquareBase.Id == e.Id && t.IsSelected)
                                {

                                }
                                else
                                {
                                    t.IsSelected = false;
                                    if (t.JwSquareBase.Id == e.Id)
                                    {
                                        t.IsSelected = true;
                                    }
                                    Invalidate();
                                }
                            }
                        }
                    }
                }
                
            }
        }

        private List<ControlDraw> _bounds;

        private JwCanvasDraw _canvasDraw;

        private bool HasCreated;

        public JwCanvasDraw CanvasDraw
        {
            get { return _canvasDraw; }
            set
            {
                _canvasDraw = value;
                setcanvas(_canvasDraw);
                //if(_canvasDraw != null)
                //{
                //    _canvasDraw.Draw(Width, Height, 40, 40);
                //    //_jwDrawShape.Draw();
                //    if (_canvasDraw.controls != null)
                //    {
                //        HasCreated = true;  
                //        _bounds = _canvasDraw.controls;
                //        Invalidate();
                //    }
                //}
            }
        }

        private void setcanvas(JwCanvasDraw canvasDraw)
        {
            if (canvasDraw != null)
            {
                // 2026年12月1日 寸法を表示するときは、寸法の段数に合わせて図の周りに余白を空ける（左右・上下で合計）
                var margin = DimensionFitMargin(canvasDraw);
                canvasDraw.Draw(Width, Height, margin.X, margin.Y);
                //_jwDrawShape.Draw();
                if (canvasDraw.controls != null)
                {
                    HasCreated = true;
                    _bounds = canvasDraw.controls;
                    _rangeSelected.Clear(); // 2026年12月2日 図を作り直したら範囲選択も解除
                    UpdateBeamColors(); // 2026年11月23日 表示モードに合わせた梁の色
                    Invalidate();
                }
            }
        }

        public bool IsNewCanvas = false;

        private bool _showBeams;
        public bool ShowBeams
        {
            get
            {
                return _showBeams;
            }
            set
            {
                _showBeams = value;
                Invalidate();
            }
        }

        private bool _showmsg;
        public bool Showmsg
        {
            get
            {
                return _showmsg;
            }
            set
            {
                _showmsg = value;
                Invalidate();
            }
        }

        private bool _showPillar;
        public bool ShowPillar
        {
            get
            {
                return _showPillar;
            }
            set
            {
                _showPillar = value;
                Invalidate();
            }
        }

        private bool _showGoujian;
        public bool ShowGoujian
        {
            get { return _showGoujian; }

            set
            {
                _showGoujian = value;
                Invalidate();
            }
        }

        private bool _showGoujiantext;
        public bool ShowGoujiantext
        {
            get { return _showGoujiantext; }
            set
            {
                _showGoujiantext = value;
                Invalidate();
            }
        }

        private bool _showDownB;
        public bool ShowDownB
        {
            get => _showDownB;
            set
            {
                _showDownB = value;
                Invalidate() ;
            }
        }

        private bool _showCutting;
        public bool ShowCutting
        {
            get => _showCutting;
            set
            {
                _showCutting = value;
                Invalidate();
            }
        }

        private bool _showDownPillar;

        public bool ShowDownPillar
        {
            get => _showDownPillar;
            set
            {
                _showDownPillar = value;
                Invalidate();
            }
        }

        private bool _showFuzhu;
        public bool ShowFuzhu
        {
            get=> _showFuzhu;
            set
            { 
                _showFuzhu = value;
                Invalidate();
            }
        }

        private bool _showcolor;
        /// <summary>
        /// 颜色标记显示
        /// </summary>
        public bool ShowColor
        {
            get => _showcolor;
            set
            {
                _showcolor = value;
                UpdateBeamColors(); // 2026年11月23日 工区の色の表示を切り替える
                Invalidate();
            }
        }

        public bool HasItems { get; set; }

        private Point _centerpoint;

        private double _minbeilv;
        private bool HasMinBeilv = false;   

        private string _changejwitemerror = "";

        private Point _startpoint;

        private double axisX = 0;
        private double axisY = 0;

        private bool _canCreatebeams = false;

        public JwBeam SelectedBeam { get; set; }

        public JwPillar SelectPillar { get; set; }

        /// <summary>
        /// 通用 同时使用pillar 和beam
        /// </summary>
        public ControlDraw? SelectedSquare { get;set; }


        Pen pens = new Pen(new SolidBrush(Color.DarkSeaGreen), 1);//线条的粗细

        /// <summary>
        /// 选中的线条颜色
        /// </summary>
        Pen penselected = new Pen(new SolidBrush(Color.OrangeRed), 2);//线条的粗细

        Pen pensr = new Pen(new SolidBrush(Color.Red), 1);//线条的粗细

        Pen penx = new Pen(new SolidBrush(Color.Gray), 0.5f);//线条的粗细

        Pen penlj = new Pen(new SolidBrush(Color.Purple), 0.5f);//线条的粗细

        Pen penljselected = new Pen(new SolidBrush(Color.White), 1f);//线条的粗细

        Pen penjt = new Pen(new SolidBrush(Color.Green), 0.5f);//线条的粗细

        int fontSize = 8;
        Font biaozhuFont;
        Font subdataFont;
        Font labelFont;
        Brush bushred = new SolidBrush(Color.Red);
        Brush bushwhite = new SolidBrush(Color.White);

        public void CreateBeams()
        {
            if(_canCreatebeams) 
            {
                pens.DashStyle = DashStyle.Solid;//线条的线型
                penx.DashStyle = DashStyle.DashDot;//线条的线型
                penjt.DashStyle = DashStyle.Dot;//线条的线型
                penjt.EndCap = System.Drawing.Drawing2D.LineCap.ArrowAnchor;
                penjt.StartCap = System.Drawing.Drawing2D.LineCap.ArrowAnchor;
                Invalidate();
            }
        }
        public void init()
        {
            _showPillar = true;
            _showBeams = true;
            _showFuzhu = true;
            _showGoujian = true;
            _showcolor = true;  
        }

        public void Rehua()
        {
            UpdateBeamColors(); // 2026年11月23日 工区・CSV 出力の変更を色に反映（JwShowBeams.Colors.cs）
            Invalidate();
        }
        private void drawControls(PaintEventArgs pe)
        {
            if (_bounds != null)
            {
                if (_showBeams)
                {
                    foreach (var b in _bounds)
                    {
                        if (b.ShapeType == DrawShapeType.Beam)
                        {
                            if (!b.IsTeshuBeam)
                            {
                                //pe.Graphics.DrawPolygon()
                                if (b.IsSelected)
                                {
                                    //Brush bush = new SolidBrush(Color.Red);
                                    //pe.Graphics.FillRectangle(bush, b.DrawRectangleF.Location.X, b.DrawRectangleF.Location.Y, b.DrawRectangleF.Width, b.DrawRectangleF.Height);
                                    //pe.Graphics.DrawRectangle(penselected, b.DrawRectangleF.Location.X, b.DrawRectangleF.Location.Y, b.DrawRectangleF.Width, b.DrawRectangleF.Height);
                                    pe.Graphics.DrawPolygon(penselected, b.DrawPoints.ToArray());
                                }
                                else
                                {
                                    //pe.Graphics.DrawRectangle(pens, b.DrawRectangleF.Location.X, b.DrawRectangleF.Location.Y, b.DrawRectangleF.Width, b.DrawRectangleF.Height);
                                    var tdcolor = new Pen(new SolidBrush(b.PenColor), 1);
                                    pe.Graphics.DrawPolygon(tdcolor, b.DrawPoints.ToArray());
                                }
                            }
                            else
                            {
                                if (b.IsSelected)
                                {
                                    pe.Graphics.DrawPolygon(penselected, b.DrawPoints.ToArray());
                                }
                                else
                                {
                                    var tdcolor = new Pen(new SolidBrush(b.PenColor), 1);
                                    pe.Graphics.DrawPolygon(tdcolor, b.DrawPoints.ToArray());
                                }
                            }

                        }
                        //pe.Graphics.DrawRectangle(pens, (int)beam.TopLeft.X, (int)beam.TopLeft.Y, (int)beam.Width, (int)beam.Height);
                    }
                }
                if (_showPillar)
                {
                    foreach (var b in _bounds)
                    {
                        if (b.ShapeType == DrawShapeType.Pillar)
                        {
                            if (b.IsSelected)
                            {
                                Brush bush = new SolidBrush(Color.AliceBlue);
                                pe.Graphics.FillRectangle(bush, b.DrawRectangleF.Location.X, b.DrawRectangleF.Location.Y, b.DrawRectangleF.Width, b.DrawRectangleF.Height);
                            }
                            else
                            {
                                Brush bush = new SolidBrush(Color.Yellow);
                                pe.Graphics.FillRectangle(bush, b.DrawRectangleF.Location.X, b.DrawRectangleF.Location.Y, b.DrawRectangleF.Width, b.DrawRectangleF.Height);
                            }

                        }
                    }
                }

            }
            if (CanvasDraw != null)
            {

                if (CanvasDraw.Texts.Count > 0)
                {
                    if (_showmsg)
                    {
                        foreach (var text in CanvasDraw.Texts)
                        {
                            if (text.DirectionType == BeamDirectionType.Horizontal)
                            {
                                var stext = pe.Graphics.MeasureString(text.Text, this.Font);
                                var nl = new PointF(text.Location.X - stext.Width / 2, text.Location.Y);
                                pe.Graphics.DrawString(text.Text, this.Font, Brushes.White, nl);
                            }
                            else
                            {
                                StringFormat sf = new StringFormat();
                                sf.FormatFlags = StringFormatFlags.DirectionVertical;
                                pe.Graphics.DrawString(text.Text, this.Font, Brushes.White, text.Location, sf);
                            }
                        }
                    }
                }
                if (_showFuzhu)
                {
                    if (CanvasDraw.FuzhuXs.Count > 0)
                    {
                        foreach (var x in CanvasDraw.FuzhuXs)
                        {
                            pe.Graphics.DrawLine(penx, x, 0, x, Height);//箭头 s 点和 pr点
                        }
                    }
                    if (CanvasDraw.FuzhuYs.Count > 0)
                    {
                        foreach (var y in CanvasDraw.FuzhuYs)
                        {
                            pe.Graphics.DrawLine(penx, 0, y, Width, y);//箭头 s 点和 pr点
                        }
                    }

                }
                if (_showGoujian)
                {
                    if (CanvasDraw.links.Count > 0)
                    {
                        int iindex = 1;
                        int bindex = 1;
                        int bgindex = 1;
                        foreach (var link in CanvasDraw.links)
                        {
                            var txtx = link.Bounds.First().Location.X;
                            var txty = link.Bounds.First().Location.Y;
                            string showtxt = "";
                            if (link.LinkPart.GouJianType == GouJianType.B)
                            {
                                showtxt = string.Format("{0}{1}", link.LinkPart.GouJianType.ToString(), bindex);
                                bindex++;
                            }
                            else
                            {
                                showtxt = string.Format("{0}{1}", link.LinkPart.GouJianType.ToString(), bgindex);
                                bgindex++;
                            }
                            if (link.LinkPart.Directed == TaggDirect.Up)
                            {
                                txty -= 18;
                            }
                            if (link.LinkPart.Directed == TaggDirect.Down)
                            {
                                txty += 18;
                            }
                            if (link.LinkPart.Directed == TaggDirect.Right)
                            {
                                txtx += 18;

                            }
                            if (link.LinkPart.Directed == TaggDirect.Left)
                            {
                                txtx -= 18;
                            }
                            Brush bush = new SolidBrush(Color.Red);

                            Brush bushselected = new SolidBrush(Color.Green);
                            foreach (var b in link.Bounds)
                            {
                                Brush sqwhite = new SolidBrush(Color.White);
                                if (link.LinkPart.IsDownPillar)
                                {
                                    if (_showDownB)
                                    {
                                        pe.Graphics.FillRectangle(sqwhite, b.Location.X, b.Location.Y, b.Width, b.Height);
                                    }
                                }
                                else
                                {
                                    if (link.IsSelected)
                                    {
                                        pe.Graphics.FillRectangle(bushselected, b.Location.X, b.Location.Y, b.Width, b.Height);
                                    }
                                    else
                                    {
                                        pe.Graphics.FillRectangle(bush, b.Location.X, b.Location.Y, b.Width, b.Height);
                                    }

                                }


                            }
                            if (_showGoujiantext && ShowDetailText) // 2026年11月23日 縮小時は省く
                            {
                                using var font = new Font("Arial", 12, FontStyle.Regular);
                                pe.Graphics.DrawString(showtxt, font, new SolidBrush(Color.Yellow), new PointF(txtx, txty));
                            }

                            // pe.Graphics.FillPolygon(bush, link.Polygon.ToArray());//箭头 s 点和 pr点
                        }
                    }
                }
                if (CanvasDraw.LianjieLines.Count > 0)
                {
                    foreach (var ljl in CanvasDraw.LianjieLines)
                    {
                        if (ljl.IsSelected)
                        {
                            pe.Graphics.DrawLine(penljselected, ljl.DrawStart, ljl.DrawEnd);
                            if (ShowDetailText) DrawLineWithLength(pe.Graphics, penljselected, ljl.DrawStart, ljl.DrawEnd, this.Font, bushwhite, ljl.Distance); // 2026年11月23日 縮小時は省く
                        }
                        else
                        {
                            pe.Graphics.DrawLine(penlj, ljl.DrawStart, ljl.DrawEnd);
                            if (ShowDetailText) DrawLineWithLength(pe.Graphics, penlj, ljl.DrawStart, ljl.DrawEnd, this.Font, bushwhite, ljl.Distance); // 2026年11月23日 縮小時は省く
                        }
                    }
                    if(CanvasDraw.Vpls.Count> 0)
                    {
                        foreach(var v in CanvasDraw.Vpls)
                        {
                           v.Draw(pe.Graphics, penlj, CanvasDraw.Beilv,CanvasDraw.AxisX,CanvasDraw.AxisY);
                        }
                    }
                    var wjxlst = CanvasDraw.controls.Where(t => t.ShapeType == DrawShapeType.Star).ToList();
                    if (wjxlst?.Count > 0)
                    {
                        {

                            foreach (var t in wjxlst)
                            {
                                //Brush bushdirect = new SolidBrush(t.PenColor);
                                //pe.Graphics.FillPolygon(bushdirect, t.DrawPoints.ToArray());
                                using (Pen pen = new Pen(t.PenColor))
                                {
                                    // 画圆的轮廓
                                    pe.Graphics.DrawEllipse(pen, t.DrawRectangleF);
                                }
                            }
                        }

                    }
                    if (_showDownPillar)
                    {
                        //绘制下方柱
                        if (CanvasDraw.DownPillars.Count > 0)
                        {
                            foreach (var dp in CanvasDraw.DownPillars)
                            {
                                Brush bush = new SolidBrush(Color.Blue);
                                pe.Graphics.DrawLine(penjt, dp.LineAS, dp.LineAE);
                                pe.Graphics.DrawLine(penjt, dp.LineBS, dp.LineBE);
                            }

                        }
                    }

                    if (_showCutting)
                    {
                        if (CanvasDraw.CuttingDraws.Count > 0)
                        {
                            Brush bushdirect = new SolidBrush(Color.Purple);
                            foreach (var cd in CanvasDraw.CuttingDraws)
                            {
                                pe.Graphics.FillPolygon(bushdirect, cd.Polygon.ToArray());
                            }
                        }

                    }
                }
            }
        }

        private void DrawLineWithLength(Graphics g, Pen pen, PointF p1, PointF p2, Font font, Brush textBrush,double length)
        {
            // 2. 计算线段长度
            float dx = p2.X - p1.X;
            float dy = p2.Y - p1.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);

            // 3. 线段中点
            PointF center = new PointF(
                (p1.X + p2.X) / 2f,
                (p1.Y + p2.Y) / 2f
            );

            // 4. 线段角度（弧度 -> 角度）
            float angle = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);

            // 5. 保存原始变换
            Matrix oldTransform = g.Transform.Clone();

            // 6. 平移到中心点，再旋转到线的方向
            g.TranslateTransform(center.X, center.Y);
            g.RotateTransform(angle);

            // 7. 在局部坐标系中绘制文字（沿 X 轴方向），居中对齐
            string text = length.ToString("0.##"); // 可根据需要格式化


            var offset=10f;

            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;      // 水平居中
                sf.LineAlignment = StringAlignment.Center;  // 垂直居中
                
                // 在 (0, 0) 画文字，因为已经把原点移到线段中心
                // 如果想让文字稍微偏离线（比如在线上方一点），可以把 Y 改成负值，比如 new PointF(0, -5)
                g.DrawString(text, font, textBrush, new PointF(-2 * offset, -offset), sf);
            }

            // 8. 恢复变换
            g.Transform = oldTransform;
        }

        protected override void OnAutoSizeChanged(EventArgs e)
        {
            base.OnAutoSizeChanged(e);
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            setcanvas(_canvasDraw);
            Invalidate();
        }

        public override void Refresh()
        {
            base.Refresh();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            base.OnPaint(pe);
            //pe.Graphics.Clear(this.BackColor);
            //setcanvas(_canvasDraw);
            
            pe.Graphics.TranslateTransform(origin.X, origin.Y);
            pe.Graphics.ScaleTransform(scale, scale);
            drawControls(pe);
            DrawGridDimensions(pe.Graphics); // 2026年11月23日 通り芯の寸法（JwShowBeams.Dimensions.cs）
            DrawWorldOverlays(pe.Graphics);  // 2026年11月23日 要確認の枠・ホバー・強調（JwShowBeams.Interaction.cs）
            // 2026年11月23日 凡例・情報カードは画面座標で描く（原来的图例在缩放变换之后绘制，会跟着放大缩小）
            pe.Graphics.ResetTransform();
            DrawScreenOverlays(pe.Graphics);
        }

        private void DrawLetterColorLegend(Graphics g, Rectangle bounds)
        {
            int boxSize = 18;          // 色块大小
            int spacing = 6;           // 色块与文字间距
            int margin = 10;           // 图例距离右下角的边距
            int colCount = 6;          // 每行显示几个字母

            Font font = this.Font;
            int startX = bounds.Right - margin - (colCount * (boxSize + 30));
            int startY = bounds.Bottom - margin - (5 * (boxSize + spacing));

            for (int i = 0; i < 26; i++)
            {
                char letter = (char)('A' + i);
                //Color color = JwShapeHelper.GetHighContrastColor(letter);
                Color color = JwShapeHelper.GetLetterColor(letter);

                int row = i / colCount;
                int col = i % colCount;

                int x = startX + col * (boxSize + 30);
                int y = startY + row * (boxSize + spacing);

                // 绘制颜色方块
                using (Brush b = new SolidBrush(color))
                {
                    g.FillRectangle(b, x, y, boxSize, boxSize);
                }

                // 绘制字母
                g.DrawString(letter.ToString(), font, Brushes.White, x + boxSize + spacing, y);
            }
        }

        private bool HasMouseDownPoint =false;

        private Point MouseDownPoint;

        public bool IsBeamSelected = false; 
        bool nowisleftdown = false;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            // 2026年12月2日 base を呼ばないと MouseDown イベントが発生せず、InitInteraction の処理
            // （範囲選択の開始・ドラッグ移動の開始・Focus）が動かなかった
            base.OnMouseDown(e);
            nowisleftdown = false;
            if (e.Button != MouseButtons.Left)
            {
                //
                //nowisleftdown = true;
                return;
            }
            else
            {
                nowisleftdown = true;
            }
                MouseDownPoint = new Point(e.X, e.Y);
            HasMouseDownPoint = true;
        }

        public bool IsSelectedOneBeam = false;

        protected override void OnClick(EventArgs e)
        {
            // 2026年11月23日 ドラッグで図を動かした後のクリックは選択にしない
            if (_suppressClick) { _suppressClick = false; return; }
            // 2026年12月2日 範囲選択中はクリックで梁画面を開かない（JwShowBeams.RangeSelect.cs）
            if (_rangeMode) { base.OnClick(e); return; }
            if(HasCreated&& nowisleftdown)
            {
                var z = MouseDownPoint;


                float logicX = (MouseDownPoint.X - origin.X) / scale;
                float logicY = (MouseDownPoint.Y - origin.Y) / scale;
                PointF logicPoint = new PointF(logicX, logicY);


                bool re = false;
                IsSelectedOneBeam = false;
                var beamsbs = _bounds.Where(t => t.ShapeType == DrawShapeType.Beam).ToList();
                foreach (var beam in beamsbs)
                {
                    if (beam.DrawRectangleF.Contains(logicPoint))
                    {
                        //beam.NeedReDraw = true;
                        beam.IsNeed = !beam.IsNeed;
                        IsBeamSelected = beam.IsNeed;
                        if (beam.IsNeed)
                        {
                            SelectedBeam = beam.JwSquareBase as JwBeam;
                            if (SelectedBeam.DirectionType == BeamDirectionType.Horizontal)
                            {
                                SelectedBeam.AbsolutePD = SelectedBeam.TopLeft.X;
                            }
                            if (SelectedBeam.DirectionType == BeamDirectionType.Vertical)
                            {
                                SelectedBeam.AbsolutePD = SelectedBeam.BottomLeft.Y;
                            }
                            // 2026年11月22日 同じ階の梁を「前へ／次へ」で切り替えられるよう、梁の一覧も渡す
                            NewJwBeamForm jsForm = new NewJwBeamForm(SelectedBeam, _canvasDraw.jwCanvas, _canvasDraw.jwCanvas.Beams);
                            //JwSingleBeamForm jwSingleBeamDraw = new JwSingleBeamForm(SelectedBeam);
                            //jwSingleBeamDraw.Show();
                            jsForm.IsNewBeam = IsNewCanvas;
                            jsForm.Show();
                        }
                        else
                        {
                            SelectedBeam = null;
                        }
                        IsSelectedOneBeam = true;
                        re = true;
                        break;
                    }

                }
                if (re)
                {
                    Invalidate();

                }
                // 2026年12月1日 空いている所（梁・柱の外）をクリックしたら、柱一覧で選んだ柱の強調と Tagg を消す
                if (!re && !_bounds.Any(t => t.ShapeType == DrawShapeType.Pillar && Box(t).Contains(logicPoint)))
                    ClearPillarFocus();
            }
            base.OnClick(e);
        }
        bool candeletebeam = false;
        bool candeletepillar = false;   
        //AntdUI.IContextMenuStripItem[] menulist = { };
        List<AntdUI.IContextMenuStripItem> menulist = new List<AntdUI.IContextMenuStripItem>();
        ControlDraw _selectcontroldraw;
        LinkDrawModel _selectedlinkpart;
        bool candeletelinkpart = false;
        private void JwShowBeams_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                menulist.Clear();
                float logicX = (e.X - origin.X) / scale;
                float logicY = (e.Y - origin.Y) / scale;
                PointF logicPoint = new PointF(logicX, logicY);
                bool re = false;
                IsSelectedOneBeam = false;
                var beamsbs = _bounds.Where(t => t.ShapeType == DrawShapeType.Beam).ToList();
                var bj= beamsbs.FirstOrDefault(t => t.DrawRectangleF.Contains(logicPoint));
                if(bj != null)
                {
                    bj.IsNeed = true;
                    _selectcontroldraw = bj;
                    SelectedBeam = bj.JwSquareBase as JwBeam;
                    candeletebeam = true;
                    //AntdUI.ContextMenuStrip.open(this, it =>
                    //{
                    //    RightKey(it);
                    //}, menulist);
                    menulist.Add(new AntdUI.ContextMenuStripItem("削除-梁"));
                }
                var pillarsbs = _bounds.Where(t => t.ShapeType == DrawShapeType.Pillar).ToList();
                if (pillarsbs.Count > 0)
                {
                    var pl= pillarsbs.FirstOrDefault(t => t.DrawRectangleF.Contains(logicPoint));
                    if (pl != null)
                    {
                        pl.IsNeed = true;
                        _selectcontroldraw = pl;
                        candeletepillar = true;
                        SelectPillar = pl.ParentSquareBase as JwPillar;
                        //AntdUI.ContextMenuStrip.open(this, it =>
                        //{
                        //    RightKey(it);
                        //}, menulist);
                        menulist.Add(new AntdUI.ContextMenuStripItem("削除-柱"));
                    }
                }
                
                if(CanvasDraw.links.Count > 0)
                {
                    var lp= CanvasDraw.links.FirstOrDefault(t => t.VirtualArea.Contains(logicPoint));
                    if (lp != null)
                    {
                        //lp.IsNeed = true;
                        //_selectcontroldraw = lp;
                        //AntdUI.ContextMenuStrip.open(this, it =>
                        //{
                        //    RightKey(it);
                        //}, menulist);
                        _selectedlinkpart= lp;
                        candeletelinkpart = true;
                        menulist.Add(new AntdUI.ContextMenuStripItem("削除-B/BG"));
                    }
                }


                if (candeletebeam|| candeletepillar)
                {
                    AntdUI.ContextMenuStrip.open(this, it =>
                    {
                        RightKey(it);
                    }, menulist.ToArray());
                }
                // 重置缩放和位置
                //AntdUI.ContextMenuStrip.Config config = new AntdUI.ContextMenuStrip.Config(this, RightKey, menulist);
                //config.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
                //AntdUI.ContextMenuStrip.open(config);

            }
        }
        private void RightKey(AntdUI.ContextMenuStripItem it)
        {
            if (it.Text.Equals("削除-梁"))
            {

                if(GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent!=null)
                {
                    if(_selectcontroldraw != null)
                    {
                        _bounds.Remove(_selectcontroldraw);
                        Invalidate();
                        
                    }
                    if (candeletebeam && SelectedBeam != null)
                    {
                        ControlSelectedSquareArgs args = new ControlSelectedSquareArgs();
                        args.DrawShapeType = DrawShapeType.Beam;
                        args.Id = SelectedBeam.Id;
                        args.IsLianjie = false;
                        args.SubId = this._canvasDraw.jwCanvas.JwProjectSubData.Id;
                        GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent(this, args);
                    }
                }
                // 执行对应的操作
                //MessageBox.Show("你点击了新增按钮！");
            }
            if (it.Text.Equals("削除-柱"))
            {
                if (GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent != null)
                {
                    if (_selectcontroldraw != null)
                    {
                        _bounds.Remove(_selectcontroldraw);
                        Invalidate();

                    }
                    if (candeletebeam && SelectedBeam != null)
                    {
                        ControlSelectedSquareArgs args = new ControlSelectedSquareArgs();
                        args.DrawShapeType = DrawShapeType.Pillar;
                        args.Id = SelectPillar.Id;
                        args.IsLianjie = false;
                        args.SubId = this._canvasDraw.jwCanvas.JwProjectSubData.Id;
                        GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent(this, args);
                    }
                }
            }
            if (it.Text.Equals("削除-B/BG"))
            {
                if (GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent != null)
                {
                    if (_selectedlinkpart != null)
                    {
                        CanvasDraw.links.Remove(_selectedlinkpart);
                        //_bounds.Remove(_selectcontroldraw);
                        Invalidate();

                    }
                    if (candeletebeam && SelectedBeam != null)
                    {
                        ControlSelectedSquareArgs args = new ControlSelectedSquareArgs();
                        args.DrawShapeType = DrawShapeType.LinkPart;
                        args.Id = _selectedlinkpart.LinkPart.Id;
                        args.IsLianjie = false;
                        args.SubId = this._canvasDraw.jwCanvas.JwProjectSubData.Id;
                        GlobalEvent.GetGlobalEvent().DeleteSelectedSquareEvent(this, args);
                    }
                }
            }
            if (it.Text.Equals("删除"))
            {

            }
            if (it.Text.Equals("刷新"))
            {

            }
            if (it.Text.Equals("重置"))
            {

            }
        }

        private float scale = 1.0f;

        private PointF origin = new PointF(0, 0);

        // 添加缺失的 JwShowBeams_MouseWheel 事件处理方法
        private void JwShowBeams_MouseWheel(object sender, MouseEventArgs e)
        {
            // 2026年11月23日 Ctrl なしでホイール拡大縮小（カーソル位置を中心に 1.2 倍ずつ）。
            // 原来要按 Ctrl，而且不按 Ctrl 滚动时每次都会弹出提示
            ZoomAt(e.Location, e.Delta > 0 ? 1.2f : 1 / 1.2f);
        }
    }
}
