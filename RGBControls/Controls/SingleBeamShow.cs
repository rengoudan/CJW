using JwShapeCommon;
using JwwHelper;
using System.Drawing.Drawing2D;

namespace RGBJWMain.Controls
{
    public partial class SingleBeamShow : Control
    {
        public SingleBeamShow()
        {
            this.BackColor = Color.Black;

            InitializeComponent();
            
            
            //if(sscale)

            //this.MouseWheel += RGBJwwShow_MouseClick;
            isdraw = false;
        }

        private float sscale=1.0f;
        private float jscale = 1.0f;

        private PointF origin = new PointF(0, 0);

        private void RGBJwwShow_MouseClick(object? sender, MouseEventArgs e)
        {
            // 可以根据需要实现缩放或其他功能，这里暂时留空
            // 例如：Invalidate();
            float oldScale = sscale;
            sscale += e.Delta > 0 ? 0.1f : -0.1f;
            sscale = Math.Max(jscale, sscale); // 防止缩得太小
                                           // 以鼠标位置为中心进行缩放
            origin.X = e.X - (e.X - origin.X) * (sscale / oldScale);
            origin.Y = e.Y - (e.Y - origin.Y) * (sscale / oldScale);
            //Invalidate();
        }

        double _minx;
        public double Minx
        {
            get { return _minx; }
            set { _minx = value; }
        }

        double _maxx;
        public double Maxx
        {
            get { return  _maxx; }
            set
            {
                _maxx = value;
            }
        }
        double _miny;
        public double Miny
        {
            get => _miny;
            set
            {
                _miny = value;
            }
        }
        double _maxy;
        public double Maxy
        {
            get => _maxy;
            set { 
                _maxy = value;
            }
        }
        List<JwwSen> _sens;
        public List<JwwSen> Sens
        {
            get => _sens;
            set { 
                _sens = value;
            }
        }
        List<JwwSolid> _solid;
        public List<JwwSolid> Solid
        {
            get=> _solid;
            set => _solid = value;
        }

        bool isdraw = false;
        public bool IsDraw
        {
            get { return isdraw; }
            set  { isdraw = value;
                Invalidate();
            }
        }
        List<int> _colors;
        public List<int> Colors
        {
            get=> _colors;
            set => _colors = value;
        }
        Dictionary<int,System.Drawing.Color> _colors2 = new Dictionary<int,Color>();
        List<JwBlock> _blocks;
        public List<JwBlock> Blocks
        {
            get
            {
                return _blocks;
            }
            set
            {
                _blocks = value;
            }
        }

        private bool _showSen;
        public bool ShowSen
        {
            get
            {
                return _showSen;
            }
            set
            {
                _showSen = value;
                Invalidate();
            }
        }


        private bool _showShape;
        public bool ShowShape
        {
            get
            {
                return _showShape;
            }
            set
            {
                _showShape = value;
                Invalidate();
            }
        }


        public SingleBeamShow(double minx,double maxx,double miny,double maxy,List<JwwSen> sens,List<JwwSolid> solids,List<int> colors,List<JwBlock> blocks) 
        {
            this.BackColor = System.Drawing.Color.Black;
            InitializeComponent();
            _minx = minx;
            _maxx = maxx;
            _miny = miny;
            _maxy = maxy;
            _sens = sens;
            _solid = solids;

            isdraw = true;
            _blocks = blocks;
            _colors = colors;
            createcolors();
        }

        List<JwwSen> _senlst;
        List<JwwEnko> _enkolst;
        List<JwwSunpou> _sunpoulst;
        List<double> xlst;
        List<double> ylst;
        public SingleBeamShow(List<JwwData> datas)
        {
            this.BackColor = System.Drawing.Color.Black;
            xlst = new List<double>();
            ylst = new List<double>();
            _senlst = new List<JwwSen>();
            _enkolst = new List<JwwEnko>();
             _sunpoulst = new List<JwwSunpou>();
            InitializeComponent();
            foreach (var data in datas)
            {
                string typename = data.GetType().Name;
                if(typename == "JwwSen")
                {
                    if(_senlst == null)
                    {
                        _senlst = new List<JwwSen>();
                    }
                    _senlst.Add((JwwSen)data);
                    xlst.Add(((JwwSen)data).m_start_x);
                    xlst.Add(((JwwSen)data).m_end_x);
                    ylst.Add(((JwwSen)data).m_start_y);
                    ylst.Add(((JwwSen)data).m_end_y);
                }
                else if(typename == "JwwEnko")
                {
                    if(_enkolst == null)
                    {
                        _enkolst = new List<JwwEnko>();
                    }
                    _enkolst.Add((JwwEnko)data);
                }
                else if(typename== "JwwSunpou")
                {
                    var sunpou = (JwwSunpou)data;
                    _sunpoulst.Add(sunpou);
                    xlst.Add(sunpou.m_Sen.m_end_x);
                    ylst.Add(sunpou.m_Sen.m_end_y);
                    xlst.Add(sunpou.m_Sen.m_start_x);
                    ylst.Add(sunpou.m_Sen.m_start_y);

                }
            }
            _minx = xlst.Min() - 2;
            _maxx = xlst.Max() + 2;
            _miny = ylst.Min() - 2;
            _maxy = ylst.Max() + 2;
            if(datas.Count>0)
            {
                isdraw = true;
            }
        }


        public void init()
        {
            _showSen = true;
            _showShape = true;
        }

        public void createcolors()
        {
            if (_colors != null)
            {
                if(_colors.Count> 0)
                {
                    if (_colors.Count < JwFileConsts.JwFileColors.Length)
                    {
                        for (int i = 0; i < _colors.Count; i++)
                        {
                            _colors2.Add(_colors[i], JwFileConsts.JwFileColors[i]);
                        }
                    }
                }
            }
        }



        private string _s;
        public string S
        {
            get { return _s; }
            set { _s = value; 
            Invalidate();
            }
        }

        public void draw()
        {
            Invalidate();
        }
        private void drawBeams(PaintEventArgs pe)
        {

            var z = pe.Graphics;
            // 2026年12月4日 pe.Graphics は WinForms 側で破棄する。穴配置の表示（OnPaint）を後から重ねるので using しない
            {
                var wth = _maxx - _minx;
                var hth = _maxy - _miny;
                var wscale = Convert.ToSingle((this.Width ) / wth);
                var hscale = Convert.ToSingle((this.Height) / hth);
                var scale = Math.Min(wscale, hscale);
                Matrix myMatrix = new Matrix(1, 0, 0, -1, 0, 0);
                myMatrix.Scale(scale, scale);
                float flx = Convert.ToSingle(_minx) * scale;
                float fly = Convert.ToSingle(_maxy) * scale;
                z.Transform = myMatrix;
                // 2026年12月7日 図をコントロールの中央に置く（余白を左右・上下に均等に分ける）
                float offx = OffsetX(scale), offy = OffsetY(scale);
                z.TranslateTransform(-flx + offx, fly + offy, MatrixOrder.Append);

                //pe.Graphics.TranslateTransform(-origin.X,  origin.Y/fly);
                //pe.Graphics.ScaleTransform(sscale, sscale);


                Pen myPen = new Pen(Color.GreenYellow, 1 / scale);
                Pen myPen2 = new Pen(Color.Gray, 1 / scale);
                //System.Drawing.Font ftext = new System.Drawing.Font(FontFamily.GenericMonospace, 10F/scale, FontStyle.Bold);

                if (_senlst != null)
                {
                    if (_senlst.Count > 0)
                    {
                        foreach (var se in _senlst)
                        {
                            if (se.m_nPenStyle == 2)
                            {
                                var pen = new Pen(System.Drawing.Color.Cyan, 1 / scale);
                                pen.DashStyle = System.Drawing.Drawing2D.DashStyle.DashDotDot;
                                z.DrawLine(pen, Convert.ToSingle(se.m_start_x), Convert.ToSingle(se.m_start_y), Convert.ToSingle(se.m_end_x), Convert.ToSingle(se.m_end_y));
                            }
                            else
                            {
                                var pen = new Pen(System.Drawing.Color.White, 1 / scale);
                                //pen.DashStyle = System.Drawing.Drawing2D.DashStyle.DashDotDot;
                                //myPen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                                z.DrawLine(pen, Convert.ToSingle(se.m_start_x), Convert.ToSingle(se.m_start_y), Convert.ToSingle(se.m_end_x), Convert.ToSingle(se.m_end_y));
                            }

                        }
                    }
                }

                if(_enkolst?.Count>0)
                {
                    foreach(var enko in _enkolst)
                    {
                        // 2026年12月4日 手動追加の穴（線色 ManualPenColor）はマゼンタで区別する
                        bool manual = enko.m_nPenColor == JwShapeCommon.Model.JwHoleMachining.ManualPenColor;
                        var pen = new Pen(manual ? Color.Magenta : System.Drawing.Color.Yellow, (manual ? 2 : 1) / scale);
                        z.DrawEllipse(pen, Convert.ToSingle(enko.m_start_x - enko.m_dHankei), Convert.ToSingle(enko.m_start_y - enko.m_dHankei), Convert.ToSingle(enko.m_dHankei * 2), Convert.ToSingle(enko.m_dHankei * 2));
                    }
                }

                if(_sunpoulst?.Count>0)
                {
                    var pen = new Pen(Color.Cyan, 1 / scale);
                    foreach (var sunpou in _sunpoulst)
                    {
                        float x1 = (float)sunpou.m_Sen.m_start_x;
                        float y1 = (float)sunpou.m_Sen.m_start_y;
                        float x2 = (float)sunpou.m_Sen.m_end_x;
                        float y2 = (float)sunpou.m_Sen.m_end_y;

                        // 画线
                        z.DrawLine(pen, x1, y1, x2, y2);

                        // 点的半径（随 scale 缩放）
                        float r = 3f / scale;

                        // 画起点
                        z.FillEllipse(Brushes.White, x1 - r, y1 - r, r * 2, r * 2);

                        // 画终点
                        z.FillEllipse(Brushes.White, x2 - r, y2 - r, r * 2, r * 2);

                    }
                    z.ResetTransform();
                    using var ftext = new Font(FontFamily.GenericMonospace, 10f, FontStyle.Bold);

                    // 4. 把“模型坐标”的文字位置转换成屏幕坐标
                    foreach (var sunpou in _sunpoulst)
                    {
                        var smsg = sunpou.m_Moji.m_string;
                        using var brushsolid = new SolidBrush(Color.White);

                        float tx = (float)sunpou.m_Moji.m_start_x; // 逻辑坐标
                        float ty = (float)sunpou.m_Moji.m_start_y;

                        float sx = Convert.ToSingle(scale * (tx - _minx)) + offx;     // 映射到屏幕
                        float sy = Convert.ToSingle(scale * (_maxy - ty)) + offy;

                        z.DrawString(smsg, ftext, brushsolid, new PointF(sx, sy));
                    }
                }





            }

        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            base.OnPaint(pe);
            if (isdraw)
            {
                drawBeams(pe);
                pe.Graphics.ResetTransform();
                DrawManualHoleLegend(pe.Graphics); // 2026年12月4日 手動追加の穴がある時だけ凡例
                DrawHolePlacementOverlay(pe.Graphics); // 穴追加の位置決め中のみ（SingleBeamShow.HolePlacement.cs）
            }
        }
    }
}
