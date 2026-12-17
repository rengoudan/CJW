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
        public SingleBeamShow(List<JwwData> datas) : this(datas, null)
        {
        }

        private SingleBeamShow(List<JwwData> datas, BeamPreviewModel? model)
        {
            _model = model;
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
            if (model != null)
            {
                // 左右の余白は画面の画素で取る（SingleBeamShow.DimLayout.cs）
                _minx = Math.Min(0, model.StartCoreX);
                _maxx = Math.Max(model.BeamEndX, model.EndCoreX);
                _miny = model.MinY;
                _maxy = model.MaxY;
                isdraw = true;
                return;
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
        // 2026年12月17日 画面座標で描く。縦方向は寸法の段数に応じて面の間を広げる（SingleBeamShow.DimLayout.cs）
        private void drawBeams(PaintEventArgs pe)
        {
            var layout = GetLayout();
            if (layout == null) return;
            var z = pe.Graphics; // pe.Graphics は WinForms 側で破棄する（穴配置の表示を後から重ねる）
            float scale = layout.Scale;

            if (_model != null) DrawModelFrame(z, _model, layout);

            using var auxPen = new Pen(Color.Cyan, 1) { DashStyle = DashStyle.DashDotDot };
            using var linePen = new Pen(Color.White, 1);
            foreach (var se in _senlst)
            {
                z.DrawLine(se.m_nPenStyle == 2 ? auxPen : linePen,
                    ToScreenX(se.m_start_x, scale), ToScreenY(se.m_start_y, scale),
                    ToScreenX(se.m_end_x, scale), ToScreenY(se.m_end_y, scale));
            }

            // 2026年12月4日 手動追加の穴（線色 ManualPenColor）はマゼンタで区別する
            using var holePen = new Pen(Color.Yellow, 1);
            using var manualPen = new Pen(Color.Magenta, 2);
            foreach (var enko in _enkolst)
            {
                bool manual = enko.m_nPenColor == JwShapeCommon.Model.JwHoleMachining.ManualPenColor;
                float r = (float)(enko.m_dHankei * scale);
                z.DrawEllipse(manual ? manualPen : holePen,
                    ToScreenX(enko.m_start_x, scale) - r, ToScreenY(enko.m_start_y, scale) - r, r * 2, r * 2);
            }

            using var dimPen = new Pen(Color.Cyan, 1);
            const float dot = 3f; // 端点の丸の半径
            foreach (var sunpou in _sunpoulst)
            {
                if (IsZeroDim(sunpou)) continue;
                float x1 = ToScreenX(sunpou.m_Sen.m_start_x, scale), y1 = ToScreenY(sunpou.m_Sen.m_start_y, scale);
                float x2 = ToScreenX(sunpou.m_Sen.m_end_x, scale), y2 = ToScreenY(sunpou.m_Sen.m_end_y, scale);
                z.DrawLine(dimPen, x1, y1, x2, y2);
                z.FillEllipse(Brushes.White, x1 - dot, y1 - dot, dot * 2, dot * 2);
                z.FillEllipse(Brushes.White, x2 - dot, y2 - dot, dot * 2, dot * 2);
            }
            DrawDimLabels(z, layout);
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
