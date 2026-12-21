using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace JwBeam3D.Building
{
    // 2026年12月21日 金物（B・BG）の形と分解表示を、建物全体の 3D と単梁の 3D で共用する（表示のみ）。

    /// <summary>ボルト（またはナット）1 本。頭は Seat から Out の向きに HeadH、軸は Seat から -Out の向きに Shank。</summary>
    internal sealed class BoltSpec
    {
        public Point3D Seat;
        public Vector3D Out;
        public double HeadR, HeadH;
        public double Shank;              // 0＝ナット（軸なし）
        public bool IsNut;
        public bool Reverse;              // 頭の円柱を逆向きに作る（従来の見た目に合わせるため）
        public bool FollowsFitting = true;
        public bool IsBase;               // 底板のボルト（表裏の組み合わせで頭／ナットが決まる）
        public double Through, PairedShank, SingleShank;
    }

    internal sealed record FittingPart(GeometryModel3D Body, Vector3D N, List<BoltSpec> Bolts, FittingKind Kind);

    /// <summary>1 つの接合（同じ梁・同じ位置の表裏の金物）。</summary>
    internal sealed class FittingJoint
    {
        public string Title = "";
        public Point3D Center;
        public BuildingBeam Host = null!;
        public readonly List<BuildingBeam> Losers = new();
        public readonly List<FittingPart> Parts = new();
        public readonly List<BoltSpec> Extra = new();            // 片側だけの接合でウェブの裏に置くナット（分解表示のみ）
        public readonly List<GeometryModel3D> Focus = new();     // 勝方・敗方の梁と穴（分解表示でも不透明のまま）
        public GeometryModel3D? BoltModel;
        public int BoltCount => Parts.Sum(p => p.Bolts.Count(b => b.Shank > 0));
        public string Kinds => string.Join("＋", Parts.Select(p => p.Kind));
    }

    internal static class FittingGeometry
    {
        // 2026年12月8日 金物：docs/b-bg-fittings.svg と同じ色（B＝琥珀、BG＝珊瑚、ボルト＝黒）
        public static readonly Color BColor = Color.FromRgb(0xFA, 0xC7, 0x75);
        public static readonly Color BGColor = Color.FromRgb(0xF0, 0x99, 0x7B);
        public static readonly Color BoltColor = Color.FromRgb(0x2C, 0x2C, 0x2A);
        public static readonly Material BMat = Freeze(MaterialHelper.CreateMaterial(BColor));
        public static readonly Material BGMat = Freeze(MaterialHelper.CreateMaterial(BGColor));
        public static readonly Material BoltMat = Freeze(MaterialHelper.CreateMaterial(BoltColor));
        public static readonly Material ShankMat = Freeze(MaterialHelper.CreateMaterial(Color.FromRgb(0x9A, 0x9A, 0x96)));

        public static T Freeze<T>(T f) where T : Freezable
        {
            if (f.CanFreeze) f.Freeze();
            return f;
        }

        /// <summary>
        /// 階の金物を作って group に入れる（金物 1 個ずつ＋接合ごとのボルト 1 つ）。
        /// include：表示する金物か（勝方・敗方で判定。null なら全部）。focusOf：分解表示で不透明のまま残す梁のモデル。
        /// </summary>
        /// <returns>取り付く梁が見つからなかった金物の数。</returns>
        public static int Build(BuildingFloor f, FloorOffset o, double zTop, Model3DGroup group,
            IDictionary<GeometryModel3D, string> tips, IDictionary<GeometryModel3D, FittingJoint> jointOf,
            Func<BuildingBeam, IEnumerable<GeometryModel3D>>? focusOf,
            Func<BuildingBeam, BuildingBeam?, bool>? include,
            List<FittingJoint>? jointsOut = null)
        {
            int miss = 0;
            var joints = new List<FittingJoint>();
            void AddFocus(FittingJoint j, BuildingBeam b)
            {
                if (focusOf == null) return;
                foreach (var m in focusOf(b)) if (!j.Focus.Contains(m)) j.Focus.Add(m);
            }

            foreach (var ft in f.Fittings)
            {
                var host = FindHost(f, ft);
                if (host == null) { miss++; continue; }
                var loser = ft.Kind == FittingKind.BG ? FindLoser(f, ft, host) : null;
                if (include != null && !include(host, loser?.Beam)) continue;
                var mb = new MeshBuilder(false, false);
                var specs = new List<BoltSpec>();
                var center = AddFitting(mb, specs, ft, host, loser, o, zTop);
                var mat = ft.Kind == FittingKind.BG ? BGMat : BMat;
                var gm = new GeometryModel3D(Freeze(mb.ToMesh()), mat) { BackMaterial = mat };
                group.Children.Add(gm);
                string side = ft.Nx > 0 ? "＋X" : ft.Nx < 0 ? "－X" : ft.Ny > 0 ? "＋Y" : "－Y";
                tips[gm] = $"{f.Name}　{ft.Kind} 金物　梁 {host.Code} のウェブ {side} 側"
                           + (ft.IsSplit ? "（梁の分割位置）" : "")
                           + (ft.Kind != FittingKind.BG ? ""
                              : loser != null ? $"\n長いリブ → 敗方 梁 {loser.Value.Beam.Code} のウェブ（端面から {FittingDefaults.GEdge:0} の 2 穴）"
                              : "\n⚠ 敗方の梁が見つかりません（リブは既定の長さで表示）");

                var jt = joints.FirstOrDefault(x => ReferenceEquals(x.Host, host) && (x.Center - center).Length < 30);
                if (jt == null)
                {
                    jt = new FittingJoint { Center = center, Host = host, Title = $"{f.Name}　梁 {host.Code}" };
                    joints.Add(jt);
                    AddFocus(jt, host);
                }
                if (loser != null && !jt.Losers.Contains(loser.Value.Beam))
                {
                    jt.Losers.Add(loser.Value.Beam);
                    AddFocus(jt, loser.Value.Beam);
                }
                jt.Parts.Add(new FittingPart(gm, new Vector3D(ft.Nx, ft.Ny, 0), specs, ft.Kind));
                jointOf[gm] = jt;
            }

            foreach (var jt in joints)
            {
                FinalizeJoint(jt);
                var heads = new MeshBuilder(false, false);
                foreach (var p in jt.Parts)
                    foreach (var b in p.Bolts) AddBoltHead(heads, b);
                var bm = new GeometryModel3D(Freeze(heads.ToMesh()), BoltMat) { BackMaterial = BoltMat };
                group.Children.Add(bm);
                tips[bm] = $"{jt.Title}　{jt.Kinds} 金物のボルト　{jt.BoltCount} 本";
                jointOf[bm] = jt;
                jt.BoltModel = bm;
            }
            jointsOut?.AddRange(joints);
            return miss;
        }

        /// <summary>
        /// 金物が取り付く梁（勝方）。金物の向きが上下なら水平梁、左右なら垂直梁で、接合の中心がその梁の上にあるもの。
        /// 保存されている BeamId は分割前の親梁のことがあるので位置で探し、Id が合う梁を優先する。
        /// </summary>
        public static BuildingBeam? FindHost(BuildingFloor f, BuildingFitting ft)
        {
            bool horizontal = ft.Ny != 0;
            BuildingBeam? best = null;
            double bestScore = double.MaxValue;
            foreach (var b in f.Beams)
            {
                if (b.Horizontal != horizontal || b.Length < 1) continue;
                double cross = Math.Abs(horizontal ? ft.Y - b.Y0 : ft.X - b.X0);
                if (cross > b.Size.B / 2 + 10) continue;
                double t = horizontal ? ft.X : ft.Y, t0 = horizontal ? b.X0 : b.Y0, t1 = horizontal ? b.X1 : b.Y1;
                double outside = t < t0 ? t0 - t : t > t1 ? t - t1 : 0;
                if (outside > FittingDefaults.HostTolerance) continue;
                double score = cross + outside - (b.Id == ft.BeamId ? 1000 : 0);
                if (score < bestScore) { bestScore = score; best = b; }
            }
            return best;
        }

        /// <summary>
        /// BG の敗方：取り付く梁と直交し、中心線が接合の中心を通り、金物の側で端が勝方のすぐ外にある梁。
        /// EndDist＝勝方の中心線から敗方の端面まで（勝方の幅/2＋隙間）。
        /// </summary>
        public static (BuildingBeam Beam, double EndDist)? FindLoser(BuildingFloor f, BuildingFitting ft, BuildingBeam host)
        {
            (BuildingBeam Beam, double EndDist)? best = null;
            foreach (var b in f.Beams)
            {
                if (b.Horizontal == host.Horizontal || b.Length < 1) continue;
                double d;
                if (host.Horizontal)
                {
                    if (Math.Abs(b.X0 - ft.X) > 10) continue;
                    d = ft.Ny > 0 ? b.Y0 - host.Y0 : host.Y0 - b.Y1;
                }
                else
                {
                    if (Math.Abs(b.Y0 - ft.Y) > 10) continue;
                    d = ft.Nx > 0 ? b.X0 - host.X0 : host.X0 - b.X1;
                }
                if (d <= 0 || d > host.Size.B / 2 + 150) continue;
                if (best == null || d < best.Value.EndDist) best = (b, d);
            }
            return best;
        }

        /// <summary>
        /// 金物 1 個の形（docs/b-bg-fittings.svg）。局所座標：a＝取り付く梁の材軸方向（接合の中心が 0）、n＝ウェブ中心から外向き、z＝鉛直。
        ///   底板：ウェブに密着（4 穴＝a ±28・梁せい中央 ±28、ボルトは表裏の金物とウェブを貫通）
        ///   上下の板：上下フランジの内面に沿う
        ///   中リブ：上下の板の間。B はフランジの内側まで。BG は外へ伸ばし、敗方のウェブの横に重ねて 2 穴で留める
        ///           （リブは敗方のウェブの材軸 + 側の面に当てる。図と同じく十字でも両側とも同じ側）。
        /// </summary>
        /// <returns>接合の中心（取り付く梁の中心線上、梁せいの中央）。</returns>
        public static Point3D AddFitting(MeshBuilder mb, List<BoltSpec> bolts, BuildingFitting ft, BuildingBeam host,
            (BuildingBeam Beam, double EndDist)? loser, FloorOffset o, double zTop)
        {
            var s = host.Size;
            bool hz = host.Horizontal;
            double ax = hz ? 1 : 0, ay = hz ? 0 : 1;
            double nx = ft.Nx, ny = ft.Ny;
            // 接合の中心は取り付く梁の中心線上に寄せる（柱の中心が少しずれていることがある）
            double cx = (hz ? ft.X : host.X0) + o.Dx, cy = (hz ? host.Y0 : ft.Y) + o.Dy;
            Point3D P(double a, double n, double z) => new(cx + ax * a + nx * n, cy + ay * a + ny * n, z);
            void Box(double a0, double a1, double n0, double n1, double z0, double z1)
            {
                double la = a1 - a0, ln = n1 - n0;
                mb.AddBox(P((a0 + a1) / 2, (n0 + n1) / 2, (z0 + z1) / 2), hz ? la : ln, hz ? ln : la, z1 - z0);
            }

            double w = s.Tw / 2;
            double zLo = zTop - s.H + s.Tf, zHi = zTop - s.Tf, zMid = zTop - s.H / 2;
            double cap = Math.Min(FittingDefaults.CapThickness, (zHi - zLo) / 4);
            double depth = Math.Clamp((s.B - s.Tw) / 2 - FittingDefaults.FlangeClearance, 15, FittingDefaults.MaxDepth);
            double nBase = w + FittingDefaults.BaseThickness, nOut = w + depth;
            double hb = FittingDefaults.BaseWidth / 2, hc = FittingDefaults.CapWidth / 2, hr = FittingDefaults.RibThickness / 2;
            double bp = FittingDefaults.BoltPitch / 2, br = FittingDefaults.BoltHeadRadius, bh = FittingDefaults.BoltHeadHeight;

            Box(-hb, hb, w, nBase, zLo + cap, zHi - cap);   // 底板
            Box(-hc, hc, w, nOut, zHi - cap, zHi);          // 上の板
            Box(-hc, hc, w, nOut, zLo, zLo + cap);          // 下の板

            var vn = new Vector3D(nx, ny, 0);
            var va = new Vector3D(ax, ay, 0);

            // 底板の 4 本のボルト（頭だけ見える。軸は底板とウェブの中）
            foreach (double a in new[] { -bp, bp })
                foreach (double z in new[] { zMid - bp, zMid + bp })
                    bolts.Add(new BoltSpec
                    {
                        Seat = P(a, nBase, z), Out = vn, HeadR = br, HeadH = bh, IsBase = true,
                        Through = nBase + w,                 // 座面 → ウェブの反対面
                        PairedShank = 2 * nBase + bh + 3,    // 表裏の底板とウェブを貫通し、裏のナットの先まで
                        SingleShank = nBase + w + bh + 3,    // 片側だけのとき（ウェブの裏にナット）
                    });

            if (ft.Kind != FittingKind.BG)
            {
                Box(-hr, hr, nBase, nOut, zLo + cap, zHi - cap); // 中リブ
                return P(0, 0, zMid);
            }

            // BG：長い中リブ。敗方の端面から GEdge の位置に 2 穴、そこから GEdge 先までリブ
            double endDist = loser?.EndDist ?? s.B / 2 + FittingDefaults.DefaultGap;
            double lw = (loser?.Beam.Size.Tw ?? s.Tw) / 2;
            double nHole = endDist + FittingDefaults.GEdge, nEnd = nHole + FittingDefaults.GEdge;
            double ra = lw + hr; // リブの厚さ中心（敗方のウェブの + 側の面に当てる）
            Box(ra - hr, ra + hr, nBase, nEnd, zLo + cap, zHi - cap);
            foreach (double z in new[] { zMid - bp, zMid + bp })
            {
                // リブ側の頭（軸はリブと敗方のウェブを貫通）
                bolts.Add(new BoltSpec { Seat = P(ra + hr, nHole, z), Out = va, HeadR = br, HeadH = bh, Shank = ra + hr + lw + bh + 3 });
                if (loser != null) // 敗方のウェブ側のナット（敗方に付いたまま。金物とは一緒に動かない）
                    bolts.Add(new BoltSpec { Seat = P(-lw, nHole, z), Out = -va, HeadR = br, HeadH = bh, IsNut = true, Reverse = true, FollowsFitting = false });
            }
            return P(0, 0, zMid);
        }

        /// <summary>表裏の組では最初の金物の底板ボルトを頭＋軸、ほかの金物の底板ボルトをナットにする。</summary>
        public static void FinalizeJoint(FittingJoint j)
        {
            for (int i = 0; i < j.Parts.Count; i++)
                foreach (var b in j.Parts[i].Bolts.Where(b => b.IsBase))
                {
                    if (i > 0) { b.IsNut = true; b.Shank = 0; }
                    else b.Shank = j.Parts.Count > 1 ? b.PairedShank : b.SingleShank;
                }
            if (j.Parts.Count == 1)
                foreach (var b in j.Parts[0].Bolts.Where(b => b.IsBase))
                    j.Extra.Add(new BoltSpec { Seat = b.Seat - b.Out * b.Through, Out = -b.Out, HeadR = b.HeadR, HeadH = b.HeadH, IsNut = true, FollowsFitting = false });
        }

        public static void AddBoltHead(MeshBuilder mb, BoltSpec b)
        {
            var tip = b.Seat + b.Out * b.HeadH;
            if (b.Reverse) mb.AddCylinder(tip, b.Seat, b.HeadR, 6, true, true);
            else mb.AddCylinder(b.Seat, tip, b.HeadR, 6, true, true);
        }

        /// <summary>
        /// 単梁の 3D 用：階のデータを、指定の梁の局所座標（X＝先端からの材軸方向、Y＝横方向、単梁の 3D・穴と同じ向き）へ移す。
        /// 横方向の正の向きは建物の 3D の穴と同じ（水平梁＝+Y、垂直梁＝-X）。穴は持たない。
        /// </summary>
        public static (BuildingFloor Floor, BuildingBeam Beam) ToBeamLocal(BuildingFloor f, BuildingBeam target)
        {
            double sx = target.X0, sy = target.Y0;
            double ux = target.Horizontal ? 1 : 0, uy = target.Horizontal ? 0 : 1;    // 材軸
            double nx = target.Horizontal ? 0 : -1, ny = target.Horizontal ? 1 : 0;   // 横方向
            (double X, double Y) P(double x, double y) => (ux * (x - sx) + uy * (y - sy), nx * (x - sx) + ny * (y - sy));
            (int X, int Y) V(int x, int y) => ((int)Math.Round(ux * x + uy * y), (int)Math.Round(nx * x + ny * y));

            var local = new BuildingFloor { Id = f.Id, Name = f.Name };
            BuildingBeam? mapped = null;
            foreach (var b in f.Beams)
            {
                var (x0, y0) = P(b.X0, b.Y0);
                var (x1, y1) = P(b.X1, b.Y1);
                bool hz = Math.Abs(y1 - y0) < Math.Abs(x1 - x0);
                // 水平梁は X0 < X1、垂直梁は Y0 < Y1 に揃える（金物の探し方がこの前提）
                if (hz ? x0 > x1 : y0 > y1) { (x0, x1) = (x1, x0); (y0, y1) = (y1, y0); }
                var nb = new BuildingBeam { Id = b.Id, Code = b.Code, Horizontal = hz, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Size = b.Size };
                local.Beams.Add(nb);
                if (ReferenceEquals(b, target)) mapped = nb;
            }
            foreach (var ft in f.Fittings)
            {
                var (x, y) = P(ft.X, ft.Y);
                var (vx, vy) = V(ft.Nx, ft.Ny);
                local.Fittings.Add(new BuildingFitting { Id = ft.Id, Kind = ft.Kind, X = x, Y = y, Nx = vx, Ny = vy, BeamId = ft.BeamId, IsSplit = ft.IsSplit });
            }
            return (local, mapped!);
        }
    }

    /// <summary>
    /// 2026年12月21日 金物の分解表示：B・BG にマウスを合わせると、その接合（表裏の金物とボルト）だけを残して他を半透明にし、
    /// 「ボルトを外す → 金物を離す → 戻す → ボルトを締める」を繰り返し再生する。表示のみ。
    /// </summary>
    internal sealed class FittingDemoController
    {
        private const double Cycle = 5.0;       // 1 回の長さ（秒）
        private const double Separate = 160;    // 金物を離す距離 mm
        private const double NutPull = 40;      // ナットを外す距離 mm
        private const double Turns = 3;         // ボルトを外す／締めるときの回転数
        private const double NearDist = 400;    // 梁の上でも、接合の中心からこの距離内なら「金物の上」とみなす
        private const byte DimAlpha = 0x30;     // ほかの部材の不透明度

        private readonly HelixViewport3D _viewport;
        private readonly IDictionary<GeometryModel3D, string> _tips;
        private readonly Func<Model3DGroup?> _group;        // 分解表示してよいときだけ、表示中の全体のグループを返す
        private readonly Action<string?> _status;           // 状態の表示（null＝元に戻す）
        private readonly Func<Point3D, Point3D> _toModel;   // ヒット位置（ビューポート座標）→ モデル座標

        private bool _enabled = true;
        private FittingJoint? _demo, _pending;
        private Model3DGroup? _demoGroup;
        private readonly List<Model3D> _front = new();
        private readonly List<(Model3D Model, Vector3D Move, BoltSpec? Bolt)> _anim = new();
        private readonly HashSet<GeometryModel3D> _parts = new();   // 金物・ボルト（どこに当たっても接合の上）
        private readonly HashSet<GeometryModel3D> _near = new();    // 梁（中心の近くだけ接合の上）
        private readonly List<(GeometryModel3D Model, Geometry3D Geometry)> _hidden = new();
        private readonly List<(GeometryModel3D Model, Material Mat, Material Back)> _dimmed = new();
        private readonly Dictionary<Material, Material> _dimCache = new();
        private readonly System.Diagnostics.Stopwatch _clock = new();
        private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
        private readonly System.Windows.Threading.DispatcherTimer _startTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
        private readonly System.Windows.Threading.DispatcherTimer _leaveTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
        private string _phase = "";

        public FittingDemoController(HelixViewport3D viewport, IDictionary<GeometryModel3D, string> tips,
            Func<Model3DGroup?> group, Action<string?> status, Func<Point3D, Point3D>? toModel = null)
        {
            _viewport = viewport;
            _tips = tips;
            _group = group;
            _status = status;
            _toModel = toModel ?? (p => p);
            _timer.Tick += (s, e) => Tick();
            _startTimer.Tick += (s, e) =>
            {
                _startTimer.Stop();
                var j = _pending;
                _pending = null;
                if (j != null && j != _demo) Start(j);
            };
            _leaveTimer.Tick += (s, e) => { _leaveTimer.Stop(); StopDemo(); };
            _viewport.MouseLeave += (s, e) => Stop();
        }

        /// <summary>金物のモデル（本体・ボルト）→ 接合。</summary>
        public Dictionary<GeometryModel3D, FittingJoint> JointOf { get; } = new();

        public bool Enabled
        {
            get => _enabled;
            set { _enabled = value; if (!value) Stop(); }
        }

        /// <summary>再生を止め、待っている開始も取り消す。</summary>
        public void Stop()
        {
            _pending = null;
            _startTimer.Stop();
            StopDemo();
        }

        /// <summary>表示を作り直す前に呼ぶ（接合の対応も消す）。</summary>
        public void Reset()
        {
            Stop();
            JointOf.Clear();
        }

        public void OnMouseMove(IList<Viewport3DHelper.HitResult> hits, MouseEventArgs e)
        {
            if (!_enabled) return;
            // 回転・移動のドラッグ中は始めも終わりもしない
            if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed)
            {
                _pending = null;
                _startTimer.Stop();
                _leaveTimer.Stop();
                return;
            }

            FittingJoint? target = null;
            if (_demo != null && hits.Any(h => h.Model is GeometryModel3D m
                                               && (_parts.Contains(m) || (_near.Contains(m) && (_toModel(h.Position) - _demo.Center).Length <= NearDist))))
                target = _demo;
            else
            {
                var m = hits.Select(h => h.Model as GeometryModel3D).FirstOrDefault(x => x != null && _tips.ContainsKey(x));
                if (m != null) JointOf.TryGetValue(m, out target);
            }

            if (target != null && target == _demo)
            {
                _pending = null;
                _startTimer.Stop();
                _leaveTimer.Stop();
                return;
            }
            if (target != null)
            {
                if (_pending != target) { _pending = target; _startTimer.Stop(); _startTimer.Start(); }
            }
            else
            {
                _pending = null;
                _startTimer.Stop();
            }
            if (_demo != null && !_leaveTimer.IsEnabled) _leaveTimer.Start();
        }

        private static GeometryModel3D Clone(GeometryModel3D m) => new(m.Geometry, m.Material) { BackMaterial = m.BackMaterial };

        private void Start(FittingJoint j)
        {
            StopDemo();
            var group = _group();
            if (group == null) return;
            _demo = j;
            _demoGroup = group;
            _leaveTimer.Stop();

            void Hide(GeometryModel3D m)
            {
                if (m.Geometry == null) return;
                _hidden.Add((m, m.Geometry));
                m.Geometry = null;
            }

            // 勝方・敗方の梁（穴込み）：不透明のまま、動かさない
            foreach (var m in j.Focus)
            {
                if (m.Geometry == null) continue;
                var c = Clone(m);
                if (_tips.TryGetValue(m, out var t)) _tips[c] = t;
                Hide(m);
                _front.Add(c);
                _near.Add(c);
            }
            // 金物
            foreach (var p in j.Parts)
            {
                if (p.Body.Geometry == null) continue;
                var c = Clone(p.Body);
                if (_tips.TryGetValue(p.Body, out var t)) _tips[c] = t;
                Hide(p.Body);
                _front.Add(c);
                _parts.Add(c);
                _anim.Add((c, p.N * Separate, null));
            }
            // ボルト・ナット：1 本ずつ（軸も見せる）
            if (j.BoltModel != null) Hide(j.BoltModel);
            string boltTip = j.BoltModel != null && _tips.TryGetValue(j.BoltModel, out var bt) ? bt : j.Title;
            void AddBolt(BoltSpec b, Vector3D move)
            {
                var g = new Model3DGroup();
                var head = new MeshBuilder(false, false);
                FittingGeometry.AddBoltHead(head, b);
                var hm = new GeometryModel3D(FittingGeometry.Freeze(head.ToMesh()), FittingGeometry.BoltMat) { BackMaterial = FittingGeometry.BoltMat };
                g.Children.Add(hm);
                _parts.Add(hm);
                _tips[hm] = boltTip;
                if (b.Shank > 0)
                {
                    var sh = new MeshBuilder(false, false);
                    sh.AddCylinder(b.Seat - b.Out * b.Shank, b.Seat, FittingDefaults.BoltShankRadius, 12, true, true);
                    var sm = new GeometryModel3D(FittingGeometry.Freeze(sh.ToMesh()), FittingGeometry.ShankMat) { BackMaterial = FittingGeometry.ShankMat };
                    g.Children.Add(sm);
                    _parts.Add(sm);
                    _tips[sm] = boltTip;
                }
                _front.Add(g);
                _anim.Add((g, move, b));
            }
            foreach (var p in j.Parts)
                foreach (var b in p.Bolts)
                    AddBolt(b, b.FollowsFitting ? p.N * Separate : new Vector3D());
            foreach (var b in j.Extra) AddBolt(b, new Vector3D());

            // ほかの部材を半透明に（不透明のものを先に描くため、接合のモデルは先頭に入れる）
            foreach (var m in group.Children.OfType<GeometryModel3D>())
            {
                if (m.Geometry == null) continue;
                _dimmed.Add((m, m.Material, m.BackMaterial));
                m.Material = Dim(m.Material);
                if (m.BackMaterial != null) m.BackMaterial = Dim(m.BackMaterial);
            }
            for (int k = _front.Count - 1; k >= 0; k--) group.Children.Insert(0, _front[k]);

            _phase = "";
            _clock.Restart();
            Tick();
            _timer.Start();
        }

        private void StopDemo()
        {
            _timer.Stop();
            _leaveTimer.Stop();
            if (_demo == null) return;
            if (_demoGroup != null)
                foreach (var m in _front) _demoGroup.Children.Remove(m);
            foreach (var (m, mat, back) in _dimmed) { m.Material = mat; m.BackMaterial = back; }
            foreach (var (m, g) in _hidden) m.Geometry = g;
            foreach (var m in _parts) _tips.Remove(m);
            foreach (var m in _near) _tips.Remove(m);
            _front.Clear();
            _anim.Clear();
            _parts.Clear();
            _near.Clear();
            _hidden.Clear();
            _dimmed.Clear();
            _demo = null;
            _demoGroup = null;
            _status(null);
        }

        private Material Dim(Material m)
        {
            if (_dimCache.TryGetValue(m, out var d)) return d;
            var c = DiffuseColor(m) ?? Colors.Gray;
            byte a = (byte)(DimAlpha * c.A / 255);
            d = FittingGeometry.Freeze(new DiffuseMaterial(FittingGeometry.Freeze(new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)))));
            _dimCache[m] = d;
            return d;
        }

        private static Color? DiffuseColor(Material m) => m switch
        {
            DiffuseMaterial { Brush: SolidColorBrush s } => s.Color,
            MaterialGroup g => g.Children.Select(DiffuseColor).FirstOrDefault(x => x != null),
            _ => null,
        };

        private static double Ease(double x)
        {
            x = Math.Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }

        /// <summary>
        /// 0.0–1.0 秒：ボルトを外す（回しながら抜く）／1.0–1.8：金物を離す／1.8–2.6：分解したまま／
        /// 2.6–3.4：金物を戻す／3.4–4.4：ボルトを締める（回しながら入れる）／4.4–5.0：組み上がったまま。
        /// </summary>
        private void Tick()
        {
            if (_demo == null) { _timer.Stop(); return; }
            double t = _clock.Elapsed.TotalSeconds % Cycle;
            double u, s;
            string phase;
            if (t < 1.0) { u = Ease(t / 1.0); s = 0; phase = "ボルトを外す"; }
            else if (t < 1.8) { u = 1; s = Ease((t - 1.0) / 0.8); phase = "金物を離す"; }
            else if (t < 2.6) { u = 1; s = 1; phase = "分解した状態"; }
            else if (t < 3.4) { u = 1; s = 1 - Ease((t - 2.6) / 0.8); phase = "金物を戻す"; }
            else if (t < 4.4) { u = 1 - Ease((t - 3.4) / 1.0); s = 0; phase = "ボルトを締める"; }
            else { u = 0; s = 0; phase = "組み上がった状態"; }

            foreach (var (model, move, bolt) in _anim)
            {
                var tg = new Transform3DGroup();
                if (bolt != null)
                {
                    double dist = bolt.Shank > 0 ? bolt.Shank + 30 : NutPull;
                    tg.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(bolt.Out, u * Turns * 360), bolt.Seat));
                    tg.Children.Add(new TranslateTransform3D(bolt.Out * (dist * u)));
                }
                tg.Children.Add(new TranslateTransform3D(move * s));
                model.Transform = tg;
            }

            if (phase != _phase)
            {
                _phase = phase;
                _status($"金物の分解表示：{_demo.Title}　{_demo.Kinds}　ボルト {_demo.BoltCount} 本\n▶ {phase}");
            }
        }
    }
}
