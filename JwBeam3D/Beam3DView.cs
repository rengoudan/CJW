using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using JwBeam3D.Building;

namespace JwBeam3D
{
    /// <summary>
    /// H形鋼 1 本を 3D 表示する WPF ビュー（コードのみで構築）。
    /// 回転：右ドラッグ / パン：中ドラッグ / ズーム：ホイール（HelixToolkit 既定）。
    /// </summary>
    public sealed class Beam3DView : Grid
    {
        // 2026年11月21日 鋼材と穴は高コントラストに（鋼材＝濃い青、穴＝明るい黄、問題のある穴＝赤）
        private static readonly Color SteelColor = Color.FromRgb(0x2F, 0x55, 0x97);
        private static readonly Color HoleColor = Color.FromRgb(0xFF, 0xD6, 0x00);
        private static readonly Color ProblemColor = Color.FromRgb(0xFF, 0x2D, 0x2D);
        private static readonly Color HeadColor = Color.FromRgb(0x2E, 0x7D, 0x32);

        private readonly HelixViewport3D _viewport;
        private readonly ModelVisual3D _root = new();
        private readonly TextBlock _info;
        private readonly TextBlock _hover;
        private readonly CheckBox _machineView;
        private readonly CheckBox _showDims;
        private readonly Dictionary<GeometryModel3D, PlacedHole> _holeModels = new();
        private ModelVisual3D? _dims;

        // 2026年12月21日 この梁の金物（B・BG）。建物全体の 3D と同じ形（FittingKit.cs）で、梁の局所座標に移した階のデータから作る
        private readonly CheckBox _showFittings;
        private readonly Dictionary<GeometryModel3D, string> _tips = new();
        private readonly FittingDemoController _demo;
        private BuildingFloor? _fitFloor;
        private BuildingBeam? _fitBeam;
        private string? _fitNote;
        private Model3DGroup? _group;
        private string _infoText = "";
        private static readonly Color GhostColor = Color.FromArgb(0x50, 0x6A, 0x7F, 0xA8);

        // 2026年11月23日 穴間隔の寸法（鋼材の青・穴の黄・問題の赤と区別できる濃い橙）
        private static readonly Color DimColor = Color.FromRgb(0xE6, 0x51, 0x00);

        public Beam3DView()
        {
            Background = Brushes.White;

            _viewport = new HelixViewport3D
            {
                ShowViewCube = true,
                ShowCoordinateSystem = true,
                ModelUpDirection = new Vector3D(0, 0, 1),
                ZoomExtentsWhenLoaded = false,
                IsHeadLightEnabled = true,
                Background = Brushes.White,
            };
            // 2026年11月21日 操作：左ドラッグ＝回転（左下の座標軸も連動）、右ドラッグ＝パン、ホイール＝ズーム
            _viewport.RotateGesture = new MouseGesture(MouseAction.LeftClick);
            _viewport.PanGesture = new MouseGesture(MouseAction.RightClick);
            _viewport.CameraRotationMode = CameraRotationMode.Turntable; // Z 軸（鉛直）を保ったまま回す
            _viewport.Children.Add(new DefaultLights());
            _viewport.Children.Add(_root);
            _viewport.MouseMove += OnMouseMove;
            Children.Add(_viewport);

            _info = new TextBlock
            {
                Margin = new Thickness(10),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF)),
                Padding = new Thickness(6, 4, 6, 4),
            };
            Children.Add(_info);

            _hover = new TextBlock
            {
                Margin = new Thickness(10),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xE0)),
                Padding = new Thickness(6, 4, 6, 4),
                Visibility = Visibility.Collapsed,
            };
            Children.Add(_hover);

            _machineView = new CheckBox
            {
                Content = "加工機の向き（ウェブ水平）",
                Margin = new Thickness(10),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(4, 0, 0, 0),
            };
            // ViewCube と重ならないよう少し下げる
            _machineView.Margin = new Thickness(10, 10, 140, 10);
            _machineView.Checked += (s, e) => ApplyOrientation(true);
            _machineView.Unchecked += (s, e) => ApplyOrientation(false);
            Children.Add(_machineView);

            // 2026年11月23日 穴間隔の寸法の表示切り替え（既定は表示）
            _showDims = new CheckBox
            {
                Content = "穴間隔の寸法",
                IsChecked = true,
                Margin = new Thickness(10, 34, 140, 10),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(4, 0, 0, 0),
            };
            _showDims.Checked += (s, e) => ApplyDimsVisibility();
            _showDims.Unchecked += (s, e) => ApplyDimsVisibility();
            Children.Add(_showDims);

            // 2026年12月21日 金物（B・BG）の表示切り替え（既定は表示）。マウスを合わせると分解表示
            _showFittings = new CheckBox
            {
                Content = "金物（B・BG）",
                IsChecked = true,
                Margin = new Thickness(10, 58, 140, 10),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(4, 0, 0, 0),
            };
            _showFittings.Checked += (s, e) => Rebuild();
            _showFittings.Unchecked += (s, e) => Rebuild();
            Children.Add(_showFittings);

            _demo = new FittingDemoController(_viewport, _tips,
                () => _group != null && _root.Content == _group ? _group : null,
                text => _info.Text = text == null ? _infoText : _infoText + "\n\n" + text,
                ToModel);
        }

        /// <summary>ヒット位置（ビューポート座標）→ 梁の局所座標（加工機の向きの回転を戻す）。</summary>
        private Point3D ToModel(Point3D p)
        {
            var t = _root.Transform;
            if (t == null || t.Value.IsIdentity) return p;
            var m = t.Value;
            if (!m.HasInverse) return p;
            m.Invert();
            return m.Transform(p);
        }

        private CsvProduct? _lastProduct;
        private IReadOnlyList<PlacedHole>? _lastHoles;

        /// <summary>2026年12月22日 今の梁をカメラはそのままで描き直す（後から読み込んだ金物を足すときなど）。</summary>
        public void RefreshKeepCamera() => Rebuild();

        private void Rebuild()
        {
            if (_lastProduct != null && _lastHoles != null) Show(_lastProduct, _lastHoles, keepCamera: true);
        }

        /// <summary>
        /// 2026年12月21日 この梁の金物。floor・beam は梁の局所座標に移したもの（FittingGeometry.ToBeamLocal）。
        /// null なら金物を表示しない。note は金物を出せないときの説明（情報パネルに出す）。
        /// </summary>
        public void SetFittings(BuildingFloor? floor, BuildingBeam? beam, string? note)
        {
            _fitFloor = floor;
            _fitBeam = beam;
            _fitNote = note;
        }

        /// <summary>B・BG にマウスを合わせたとき、金物の分解とボルトの着脱を再生するか。</summary>
        public bool FittingDemoEnabled { get => _demo.Enabled; set => _demo.Enabled = value; }

        /// <summary>
        /// この梁に付く金物（勝方として）と、この梁のウェブにリブが付く BG（敗方として）を作る。
        /// 相手の梁は接合の近くだけ半透明で添える（参考表示）。
        /// </summary>
        /// <returns>(B の数, BG の数)</returns>
        private (int B, int BG) AddFittings(Model3DGroup group, GeometryModel3D steelModel, double H)
        {
            if (_fitFloor == null || _fitBeam == null || _showFittings.IsChecked != true) return (0, 0);
            var target = _fitBeam;
            var joints = new List<FittingJoint>();
            var own = new List<GeometryModel3D> { steelModel };
            own.AddRange(_holeModels.Keys);
            FittingGeometry.Build(_fitFloor, new FloorOffset(), H, group, _tips, _demo.JointOf,
                b => ReferenceEquals(b, target) ? own : Enumerable.Empty<GeometryModel3D>(),
                (host, loser) => ReferenceEquals(host, target) || ReferenceEquals(loser, target),
                joints);

            // 相手の梁（接合の中心から ±400 の範囲だけ）
            var ghostMat = FittingGeometry.Freeze(MaterialHelper.CreateMaterial(GhostColor));
            foreach (var j in joints)
            {
                foreach (var other in j.Losers.Prepend(j.Host).Where(b => !ReferenceEquals(b, target)).Distinct())
                {
                    var gm = GhostBeam(other, j.Center, 400, H, ghostMat);
                    if (gm == null) continue;
                    group.Children.Add(gm);
                    _tips[gm] = $"{(ReferenceEquals(other, j.Host) ? "勝方" : "敗方")} 梁 {other.Code}（接合の近くだけ参考表示）";
                }
            }
            int nb = joints.Sum(j => j.Parts.Count(p => p.Kind == FittingKind.B && ReferenceEquals(j.Host, target)));
            int ng = joints.Sum(j => j.Parts.Count(p => p.Kind == FittingKind.BG));
            return (nb, ng);
        }

        /// <summary>局所座標の梁を、材軸方向に center ±half の範囲だけ H 形で作る（範囲が梁に重ならなければ null）。</summary>
        private static GeometryModel3D? GhostBeam(BuildingBeam b, Point3D center, double half, double zTop, Material mat)
        {
            var s = b.Size;
            double c = b.Horizontal ? center.X : center.Y;
            double t0 = Math.Max(b.Horizontal ? b.X0 : b.Y0, c - half), t1 = Math.Min(b.Horizontal ? b.X1 : b.Y1, c + half);
            if (t1 - t0 < 1) return null;
            double L = t1 - t0, tm = (t0 + t1) / 2, zb = zTop - s.H;
            var p = b.Horizontal ? new Point3D(tm, b.Y0, 0) : new Point3D(b.X0, tm, 0);
            var mb = new MeshBuilder(false, false);
            double lx(double along, double across) => b.Horizontal ? along : across;
            double ly(double along, double across) => b.Horizontal ? across : along;
            mb.AddBox(new Point3D(p.X, p.Y, zb + s.Tf / 2), lx(L, s.B), ly(L, s.B), s.Tf);
            mb.AddBox(new Point3D(p.X, p.Y, zTop - s.Tf / 2), lx(L, s.B), ly(L, s.B), s.Tf);
            mb.AddBox(new Point3D(p.X, p.Y, zb + s.H / 2), lx(L, s.Tw), ly(L, s.Tw), s.H - 2 * s.Tf);
            return new GeometryModel3D(FittingGeometry.Freeze(mb.ToMesh()), mat) { BackMaterial = mat };
        }

        private void ApplyDimsVisibility()
        {
            if (_dims == null) return;
            bool show = _showDims.IsChecked == true;
            bool shown = _root.Children.Contains(_dims);
            if (show && !shown) _root.Children.Add(_dims);
            else if (!show && shown) _root.Children.Remove(_dims);
        }

        /// <summary>
        /// 2026年11月23日 穴間隔の寸法（各面ごとに「先端 → 穴の X 位置 → 尾端」の連続寸法）。
        /// 値は CSV の穴の X（先端からの距離）そのもの＝加工機に渡る値。同じ X の穴（対の穴など）は 1 か所として数える。
        ///   右面（上フランジ）：梁の上側　左面（下フランジ）：梁の下側　上面（ウェブ）：上面側のフランジ縁の外側
        /// </summary>
        private ModelVisual3D BuildDimensions(IReadOnlyList<PlacedHole> holes, double H, double B, double L)
        {
            var root = new ModelVisual3D();
            const double gap = 30;   // 鋼材から寸法線までの距離
            const double tick = 8;   // 寸法線の端の目印の長さ

            void Chain(CsvFace face, Func<double, Point3D> onLine, Func<double, Point3D> onSteel, Vector3D outward)
            {
                var xs = holes.Where(h => h.Source.Face == face)
                              .Select(h => Math.Round(h.Source.X, 1))
                              .Distinct().OrderBy(x => x).ToList();
                if (xs.Count == 0) return;
                var stations = new List<double> { 0 };
                stations.AddRange(xs.Where(x => x > 0 && x < L));
                stations.Add(L);

                var lines = new LinesVisual3D { Color = DimColor, Thickness = 1.2 };
                // 寸法線
                lines.Points.Add(onLine(stations[0]));
                lines.Points.Add(onLine(stations[^1]));
                foreach (var x in stations)
                {
                    // 引出線（鋼材 → 寸法線を少し越える）と端の目印
                    lines.Points.Add(onSteel(x));
                    lines.Points.Add(onLine(x) + outward * tick);
                }
                root.Children.Add(lines);

                for (int i = 0; i + 1 < stations.Count; i++)
                {
                    double d = stations[i + 1] - stations[i];
                    if (d < 0.05) continue;
                    // 短い区間が続くと数字が重なるので、短い区間は 1 つおきに外側へずらす
                    bool shortSeg = d < 150;
                    double lift = shortSeg && i % 2 == 1 ? 30 : 12;
                    var mid = onLine((stations[i] + stations[i + 1]) / 2) + outward * lift;
                    root.Children.Add(new BillboardTextVisual3D
                    {
                        Text = d.ToString("0.#"),
                        Position = mid,
                        Foreground = new SolidColorBrush(DimColor),
                        Background = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)),
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                    });
                }
            }

            // 右面（上フランジ）：梁の上側
            Chain(CsvFace.Right, x => new Point3D(x, 0, H + gap), x => new Point3D(x, 0, H), new Vector3D(0, 0, 1));
            // 左面（下フランジ）：梁の下側
            Chain(CsvFace.Left, x => new Point3D(x, 0, -gap), x => new Point3D(x, 0, 0), new Vector3D(0, 0, -1));
            // 上面（ウェブ）：上面側（+Y）のフランジ縁の外側、梁せいの中央の高さ
            Chain(CsvFace.Top, x => new Point3D(x, B / 2 + gap, H / 2), x => new Point3D(x, B / 2, H / 2), new Vector3D(0, 1, 0));
            return root;
        }

        /// <summary>加工機の向き（ウェブ水平）で表示するか。</summary>
        public bool MachineOrientation
        {
            get => _machineView.IsChecked == true;
            set => _machineView.IsChecked = value;
        }

        /// <summary>メッセージのみ表示（解析できない場合など）。</summary>
        public void ShowMessage(string message)
        {
            _demo.Reset();
            _tips.Clear();
            _group = null;
            _lastProduct = null;
            _lastHoles = null;
            _root.Content = null;
            _root.Children.Clear();
            _dims = null;
            _holeModels.Clear();
            _info.Text = message;
            _hover.Visibility = Visibility.Collapsed;
        }

        public void Show(CsvProduct product, IReadOnlyList<PlacedHole> holes) => Show(product, holes, keepCamera: false);

        private void Show(CsvProduct product, IReadOnlyList<PlacedHole> holes, bool keepCamera)
        {
            _demo.Reset();
            _tips.Clear();
            _lastProduct = product;
            _lastHoles = holes;
            var s = product.Size!;
            double H = s.H, B = s.B, tw = s.Tw, tf = s.Tf, L = Math.Max(product.Length, 1);

            var group = new Model3DGroup();
            _holeModels.Clear();

            // 鋼材：下フランジ・上フランジ・ウェブの 3 つの直方体
            var steel = new MeshBuilder(false, false);
            steel.AddBox(new Point3D(L / 2, 0, tf / 2), L, B, tf);
            steel.AddBox(new Point3D(L / 2, 0, H - tf / 2), L, B, tf);
            steel.AddBox(new Point3D(L / 2, 0, H / 2), L, tw, H - 2 * tf);
            var steelModel = new GeometryModel3D(steel.ToMesh(), MaterialHelper.CreateMaterial(SteelColor))
            {
                BackMaterial = MaterialHelper.CreateMaterial(SteelColor),
            };
            group.Children.Add(steelModel);

            // 先端の目印（材端に薄い緑の板）
            var head = new MeshBuilder(false, false);
            head.AddBox(new Point3D(-0.5, 0, H / 2), 1, B + 6, H + 6);
            group.Children.Add(new GeometryModel3D(head.ToMesh(), MaterialHelper.CreateMaterial(Color.FromArgb(0x80, HeadColor.R, HeadColor.G, HeadColor.B))));

            // 穴：1 穴ずつ別モデル（ホバーで情報表示するため）
            foreach (var h in holes.Where(h => h.Source.Face != CsvFace.Bottom))
            {
                var mb = new MeshBuilder(false, false);
                // 両端にフタを付けて、板面上で塗りつぶした円として見えるようにする。
                // 注意：このオーバーロード（cap 付き）の第 3 引数は「半径」（XML ドキュメントの説明文は "diameters" だが引数名は radius）。
                // 以前は直径をそのまま渡していたため穴が 2 倍の大きさで表示されていた（2026/11/21 修正）。
                mb.AddCylinder(new Point3D(h.P1.X, h.P1.Y, h.P1.Z), new Point3D(h.P2.X, h.P2.Y, h.P2.Z), h.Source.Diameter / 2, 32, true, true);
                var color = h.Problems.Count > 0 ? ProblemColor : HoleColor;
                var gm = new GeometryModel3D(mb.ToMesh(), MaterialHelper.CreateMaterial(color));
                group.Children.Add(gm);
                _holeModels[gm] = h;
            }

            // 2026年12月21日 この梁の金物（B・BG）
            var (fitB, fitBG) = AddFittings(group, steelModel, H);

            _group = group;
            _root.Content = group;
            _root.Children.Clear();
            _root.Children.Add(Label("先端", new Point3D(-90, -B / 2 - 60, H + 60), HeadColor));
            _root.Children.Add(Label("尾端", new Point3D(L + 90, 0, H + 70), Colors.DimGray));

            // 面の名称（CSV キーワード）。先端の断面の外側に置き、梁本体と重ならないようにする。
            // 姿勢を切り替えても面に付いて回る
            var faceColor = Color.FromRgb(0x21, 0x21, 0x21); // 鋼材（青）と区別できる濃いグレー
            // 2026年11月23日 穴間隔の寸法（材端の外側に並ぶ）と重ならないよう、先端よりさらに外側へ
            _root.Children.Add(Label("上面（ウェブ）", new Point3D(-160, B / 2 + 40, H / 2), faceColor));
            _root.Children.Add(Label("右面（上フランジ）", new Point3D(-160, 0, H + 40), faceColor));
            _root.Children.Add(Label("左面（下フランジ）", new Point3D(-160, 0, -40), faceColor));

            // 両端の I 形断面の輪郭線
            var outline = new LinesVisual3D { Color = Colors.Black, Thickness = 1.5 };
            foreach (var x in new[] { 0.0, L })
            {
                var p = SectionOutline(x, H, B, tw, tf);
                for (int i = 0; i < p.Count; i++) { outline.Points.Add(p[i]); outline.Points.Add(p[(i + 1) % p.Count]); }
            }
            _root.Children.Add(outline);

            // 2026年11月23日 穴間隔の寸法
            _dims = BuildDimensions(holes.Where(h => h.Source.Face != CsvFace.Bottom).ToList(), H, B, L);
            ApplyDimsVisibility();

            // 情報パネル
            var sb = new StringBuilder();
            sb.AppendLine($"{s.Raw}　製品長 {product.Length:0.#} mm");
            int top = holes.Count(h => h.Source.Face == CsvFace.Top);
            int right = holes.Count(h => h.Source.Face == CsvFace.Right);
            int left = holes.Count(h => h.Source.Face == CsvFace.Left);
            sb.AppendLine($"上面(ウェブ) {top}　右面(上フランジ) {right}　左面(下フランジ) {left}");
            if (holes.Any(h => h.IsPairPartner))
                sb.AppendLine($"※ 2D 図と同じく、CSV 1 行を Y 方向ピッチ {holes.First(h => h.IsPairPartner).Y - holes.First(h => h.IsPairPartner).Source.Y:0.#} の 2 穴で表示（計 {holes.Count} 穴）");
            int bad = holes.Count(h => h.Problems.Count > 0);
            if (bad > 0) sb.AppendLine($"⚠ 位置に問題のある穴 {bad} 個（赤表示）");
            foreach (var w in product.Warnings.Take(3)) sb.AppendLine("⚠ " + w);
            if (product.Warnings.Count > 3) sb.AppendLine($"⚠ ほか {product.Warnings.Count - 3} 件");
            if (_showFittings.IsChecked == true)
            {
                if (fitB + fitBG > 0) sb.AppendLine($"金物 B {fitB} 個・BG {fitBG} 個（マウスを合わせると分解とボルトの着脱を表示）");
                else if (_fitNote != null) sb.AppendLine(_fitNote);
                else if (_fitBeam != null) sb.AppendLine("この梁に付く金物はありません");
            }
            sb.AppendLine("操作：左ドラッグ＝回転　右ドラッグ＝移動　ホイール＝拡大縮小");
            _infoText = sb.ToString().TrimEnd();
            _info.Text = _infoText;

            if (keepCamera) _root.Transform = _machineView.IsChecked == true
                ? new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 90))
                : Transform3D.Identity;
            else ApplyOrientation(_machineView.IsChecked == true);
        }

        /// <summary>X 位置での I 形断面の外形（12 点、フィレットは省略）。</summary>
        private static List<Point3D> SectionOutline(double x, double H, double B, double tw, double tf)
        {
            double b = B / 2, w = tw / 2;
            (double y, double z)[] yz =
            {
                (-b, 0), (b, 0), (b, tf), (w, tf), (w, H - tf), (b, H - tf),
                (b, H), (-b, H), (-b, H - tf), (-w, H - tf), (-w, tf), (-b, tf),
            };
            return yz.Select(p => new Point3D(x, p.y, p.z)).ToList();
        }

        private static BillboardTextVisual3D Label(string text, Point3D pos, Color color) => new()
        {
            Text = text,
            Position = pos,
            Foreground = new SolidColorBrush(color),
            Background = Brushes.Transparent,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
        };

        /// <summary>
        /// 建築の取付け姿勢（ウェブ鉛直）／加工機の向き（ウェブ水平、上面が上）を切り替える。
        /// 加工機の向き = X 軸回りに +90°（+Y＝上面側 → 上）。
        /// </summary>
        private void ApplyOrientation(bool machine)
        {
            _root.Transform = machine
                ? new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 90))
                : Transform3D.Identity;
            ResetView(machine);
        }

        private void ResetView(bool machine)
        {
            if (_root.Content == null) return;
            // 取付け姿勢：ウェブの横から斜め上に見下ろす。
            // 加工機の向き：先端側から材軸方向に見る（断面形状と 3 面の位置関係が分かりやすい）。
            // 2026年12月22日 初期表示は 先端＝左・尾端＝右（2D 図と同じ並び）。Z を上に保ったまま +X を画面右へ向けるため、
            // 視点は -Y 側（原来是 +Y 側「上面」から見ていたので先端が右に出ていた）。ウェブの穴は貫通なのでこちらからも見える。
            var dir = machine ? new Vector3D(1.5, 0.6, -0.9) : new Vector3D(1, 1.6, -1.2);
            _viewport.Camera = new PerspectiveCamera
            {
                Position = new Point3D(-dir.X, -dir.Y, -dir.Z),
                LookDirection = dir,
                UpDirection = new Vector3D(0, 0, 1),
                FieldOfView = 45,
            };
            _viewport.ZoomExtents(0);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var hits = Viewport3DHelper.FindHits(_viewport.Viewport, e.GetPosition(_viewport.Viewport));
            var hole = hits.Select(h => h.Model as GeometryModel3D)
                           .Where(m => m != null && _holeModels.ContainsKey(m))
                           .Select(m => _holeModels[m!])
                           .FirstOrDefault();
            _demo.OnMouseMove(hits, e); // 2026年12月21日 金物の分解表示
            if (hole == null)
            {
                // 金物・相手の梁の説明
                var tip = hits.Select(h => h.Model as GeometryModel3D)
                              .Where(m => m != null && _tips.ContainsKey(m))
                              .Select(m => _tips[m!])
                              .FirstOrDefault();
                if (tip == null) _hover.Visibility = Visibility.Collapsed;
                else { _hover.Text = tip; _hover.Visibility = Visibility.Visible; }
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"{hole.FaceName}　φ{hole.Source.Diameter:0.#}");
            sb.AppendLine($"X={hole.Source.X:0.#}（先端から）　Y座={hole.Y:0.#}" +
                          (hole.IsPairPartner ? $"（対の穴：CSV の Y座 {hole.Source.Y:0.#} ＋ピッチ）" : ""));
            sb.Append($"CSV {hole.Source.LineNumber}行: {hole.Source.SourceLine}");
            foreach (var p in hole.Problems) sb.Append("\n⚠ " + p);
            _hover.Text = sb.ToString();
            _hover.Visibility = Visibility.Visible;
        }
    }
}
