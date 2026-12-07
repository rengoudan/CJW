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

namespace JwBeam3D.Building
{
    /// <summary>
    /// 2026年11月27日 建物全体（全階の梁＋単柱・K 柱）の 3D 表示。
    /// 座標：X・Y＝平面（図面の向きそのまま、実寸 mm）、Z＝鉛直。
    /// 各階の梁天端（H 形鋼の右面）を Z＝階番号 ×（階高＋分解距離）に置き、
    /// 柱は下端＝その階の梁天端、上端＝上の階の梁の左面（下フランジ下面）。
    /// 操作は単梁の 3D と同じ（左ドラッグ＝回転、右ドラッグ＝移動、ホイール＝拡大縮小）。
    /// </summary>
    public sealed class Building3DView : Grid
    {
        private static readonly Color SteelA = Color.FromRgb(0x2F, 0x55, 0x97);
        private static readonly Color SteelB = Color.FromRgb(0x4F, 0x7F, 0xC4);
        private static readonly Color PostColor = Color.FromRgb(0x0F, 0x6E, 0x56);
        private static readonly Color BraceColor = Color.FromRgb(0x1D, 0x9E, 0x75);
        private static readonly Color UnmatchedColor = Color.FromRgb(0xEF, 0x9F, 0x27);
        private static readonly Color NoUpperColor = Color.FromArgb(0x90, 0x88, 0x87, 0x80);
        private static readonly Color MarkMissColor = Color.FromRgb(0xE2, 0x4B, 0x4A);
        // 単梁の 3D と同じ：穴＝明るい黄、問題のある穴＝赤
        private static readonly Color HoleColor = Color.FromRgb(0xFF, 0xD6, 0x00);
        private static readonly Color HoleProblemColor = Color.FromRgb(0xFF, 0x2D, 0x2D);
        private static readonly Color LinkColor = Color.FromRgb(0x53, 0x4A, 0xB7); // 連接線＝紫（鋼材の青・柱の緑と区別）
        // 2026年12月8日 金物：docs/b-bg-fittings.svg と同じ色（B＝琥珀、BG＝珊瑚、ボルト＝黒）
        private static readonly Color FittingBColor = Color.FromRgb(0xFA, 0xC7, 0x75);
        private static readonly Color FittingBGColor = Color.FromRgb(0xF0, 0x99, 0x7B);
        private static readonly Color BoltColor = Color.FromRgb(0x2C, 0x2C, 0x2A);

        private readonly HelixViewport3D _viewport;
        private readonly ModelVisual3D _root = new();
        private readonly TextBlock _info;
        private readonly TextBlock _hover;
        private readonly Dictionary<GeometryModel3D, string> _tips = new();
        private bool _hasContent;

        // 2026年12月3日 構築過程：完成形の部材を下の階から 1 本ずつ組み上げて見せる（表示のみ）
        private readonly System.Windows.Threading.DispatcherTimer _buildTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
        private Model3DGroup? _fullGroup;          // 完成形（Show で作る）
        private Model3DGroup? _shownGroup;         // 構築途中の表示
        private readonly List<(int Index, Visual3D Label)> _labelAt = new(); // 階名ラベル（完成形の子の何番目から出すか）
        private int _buildNext, _labelNext, _stepNext;
        private string _summary = "";
        // 構築の 1 手順：梁（穴込み）1 本、または同じ階の柱・連接線・叉線の塊。範囲は完成形の子の添字。
        private readonly List<(int Start, int End, bool IsBeam)> _steps = new();
        private double _buildIntervalSec = 0.5;

        public Building3DView()
        {
            Background = Brushes.White;
            _buildTimer.Tick += OnBuildTick;
            _viewport = new HelixViewport3D
            {
                ShowViewCube = true,
                ShowCoordinateSystem = true,
                ModelUpDirection = new Vector3D(0, 0, 1),
                ZoomExtentsWhenLoaded = false,
                IsHeadLightEnabled = true,
                Background = Brushes.White,
            };
            _viewport.RotateGesture = new MouseGesture(MouseAction.LeftClick);
            _viewport.PanGesture = new MouseGesture(MouseAction.RightClick);
            _viewport.CameraRotationMode = CameraRotationMode.Turntable;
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
        }

        public void ShowMessage(string message)
        {
            StopBuildTimer();
            _fullGroup = null;
            _labelAt.Clear();
            _root.Content = null;
            _root.Children.Clear();
            _tips.Clear();
            _hasContent = false;
            _info.Text = message;
            _hover.Visibility = Visibility.Collapsed;
        }

        /// <param name="floors">下の階から順。</param>
        /// <param name="offsets">floors と同じ順の平面移動量。</param>
        /// <param name="resetCamera">視点を初期位置に戻すか（階高などの変更では視点を保つ）。</param>
        public void Show(IReadOnlyList<BuildingFloor> floors, IReadOnlyList<FloorOffset> offsets, BuildingViewOptions opt, bool resetCamera)
        {
            StopBuildTimer();
            _tips.Clear();
            _labelAt.Clear();
            _steps.Clear();
            _root.Children.Clear();
            var group = new Model3DGroup();
            double step = opt.FloorHeight + Math.Max(0, opt.Explode);
            double Ztop(int i) => i * step;

            int pillarTotal = 0, pillarMiss = 0, markMiss = 0, beamTotal = 0, holeTotal = 0, holeBad = 0;
            var holeMat = Freeze(MaterialHelper.CreateMaterial(HoleColor));
            var holeBadMat = Freeze(MaterialHelper.CreateMaterial(HoleProblemColor));
            var linkMat = Freeze(MaterialHelper.CreateMaterial(LinkColor));
            int linkTotal = 0;
            var fitBMat = Freeze(MaterialHelper.CreateMaterial(FittingBColor));
            var fitBGMat = Freeze(MaterialHelper.CreateMaterial(FittingBGColor));
            var boltMat = Freeze(MaterialHelper.CreateMaterial(BoltColor));
            int fitB = 0, fitBG = 0, fitMiss = 0;

            for (int i = 0; i < floors.Count; i++)
            {
                var f = floors[i];
                var o = offsets[i];
                bool visible = opt.VisibleFloors == null || opt.VisibleFloors.Contains(f.Id);
                if (!visible) continue;
                double zt = Ztop(i);
                int floorStart = group.Children.Count;

                // 梁
                var steelMat = Freeze(MaterialHelper.CreateMaterial(i % 2 == 0 ? SteelA : SteelB));
                foreach (var b in f.Beams)
                {
                    int stepStart = group.Children.Count;
                    var gm = BeamModel(b, o, zt, steelMat);
                    if (gm == null) continue;
                    group.Children.Add(gm);
                    int bad = b.Holes.Count(h => h.Problems.Count > 0);
                    string tip = $"{f.Name}　梁 {b.Code}　{b.Size.Raw}　長さ {b.Length:0}　穴 {b.Holes.Count}"
                                 + (bad > 0 ? $"（⚠ 位置に問題 {bad}）" : "")
                                 + (b.HoleError != null ? $"\n⚠ 穴を表示できません：{b.HoleError}" : "");
                    _tips[gm] = tip;
                    beamTotal++;
                    holeTotal += b.Holes.Count;
                    holeBad += bad;
                    if (opt.ShowHoles)
                    {
                        foreach (var hm in HoleModels(b, o, zt, holeMat, holeBadMat))
                        {
                            group.Children.Add(hm);
                            _tips[hm] = tip;
                        }
                    }
                    _steps.Add((stepStart, group.Children.Count, true));
                }

                int restStart = group.Children.Count;

                // 2026年11月27日 連接線：始点・終点ともこの階の梁の左面（下フランジ下面）の高さ。棒が下フランジに接するよう半径分下げる
                if (opt.ShowLinks && f.Links.Count > 0)
                {
                    double zLeft = zt - (f.Beams.FirstOrDefault()?.Size.H ?? BuildingDefaults.BeamSize.H);
                    double r = BuildingDefaults.LinkRadius, z = zLeft - r;
                    foreach (var l in f.Links)
                    {
                        var p0 = new Point3D(l.X0 + o.Dx, l.Y0 + o.Dy, z);
                        var p1 = new Point3D(l.X1 + o.Dx, l.Y1 + o.Dy, z);
                        if ((p1 - p0).Length < 1) continue;
                        var mb = new MeshBuilder(false, false);
                        mb.AddCylinder(p0, p1, r, 12, true, true);
                        mb.AddSphere(p0, r * 2.5, 12, 8);
                        mb.AddSphere(p1, r * 2.5, 12, 8);
                        var gm = new GeometryModel3D(Freeze(mb.ToMesh()), linkMat) { BackMaterial = linkMat };
                        group.Children.Add(gm);
                        double len3d = (p1 - p0).Length;
                        _tips[gm] = $"{f.Name}　連接線　長さ {(l.Length > 0 ? l.Length : len3d):0}"
                                    + $"\n始点 ({l.X0:0}, {l.Y0:0})　終点 ({l.X1:0}, {l.Y1:0})　Z={zLeft:0}（梁左面）";
                        linkTotal++;
                    }
                }

                // 2026年12月8日 金物（B・BG）：取り付く梁のウェブの片側に 1 個ずつ。ボルトは階ごとに 1 つにまとめる
                fitB += f.Fittings.Count(x => x.Kind == FittingKind.B);
                fitBG += f.Fittings.Count(x => x.Kind == FittingKind.BG);
                if (opt.ShowFittings && f.Fittings.Count > 0)
                {
                    var bolts = new MeshBuilder(false, false);
                    bool anyBolt = false;
                    foreach (var ft in f.Fittings)
                    {
                        var host = FindFittingHost(f, ft);
                        if (host == null) { fitMiss++; continue; }
                        var loser = ft.Kind == FittingKind.BG ? FindFittingLoser(f, ft, host) : null;
                        var mb = new MeshBuilder(false, false);
                        AddFitting(mb, bolts, ft, host, loser, o, zt);
                        anyBolt = true;
                        var mat = ft.Kind == FittingKind.BG ? fitBGMat : fitBMat;
                        var gm = new GeometryModel3D(Freeze(mb.ToMesh()), mat) { BackMaterial = mat };
                        group.Children.Add(gm);
                        string side = ft.Nx > 0 ? "＋X" : ft.Nx < 0 ? "－X" : ft.Ny > 0 ? "＋Y" : "－Y";
                        _tips[gm] = $"{f.Name}　{ft.Kind} 金物　梁 {host.Code} のウェブ {side} 側"
                                    + (ft.IsSplit ? "（梁の分割位置）" : "")
                                    + (ft.Kind != FittingKind.BG ? ""
                                       : loser != null ? $"\n長いリブ → 敗方 梁 {loser.Value.Beam.Code} のウェブ（端面から {FittingDefaults.GEdge:0} の 2 穴）"
                                       : "\n⚠ 敗方の梁が見つかりません（リブは既定の長さで表示）");
                    }
                    if (anyBolt)
                        group.Children.Add(new GeometryModel3D(Freeze(bolts.ToMesh()), boltMat) { BackMaterial = boltMat });
                }

                var bb = FloorAligner.Bbox(f);
                if (bb != null)
                    _labelAt.Add((floorStart, Label(f.Name, new Point3D(bb.Value.MinX + o.Dx - 600, bb.Value.MinY + o.Dy - 600, zt), Color.FromRgb(0x21, 0x21, 0x21))));

                // 柱（この階の梁天端 → 上の階の梁の左面）
                BuildingFloor? up = i + 1 < floors.Count ? floors[i + 1] : null;
                FloorOffset? uo = up != null ? offsets[i + 1] : null;
                double upperH = up?.Beams.FirstOrDefault()?.Size.H ?? BuildingDefaults.BeamSize.H;
                double zb = zt, ztp = Ztop(i + 1) - upperH;
                var upMarks = up != null && uo != null ? up.DownMarks.Select(m => (X: m.X + uo.Dx, Y: m.Y + uo.Dy)).ToList() : new List<(double X, double Y)>();
                double tol2 = opt.MatchTolerance * opt.MatchTolerance;
                bool Near((double X, double Y) p) => upMarks.Any(m => (m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y) <= tol2);

                foreach (var p in f.Pillars)
                {
                    pillarTotal++;
                    var a = (X: p.AX + o.Dx, Y: p.AY + o.Dy);
                    var c = (X: p.BX + o.Dx, Y: p.BY + o.Dy);
                    string state;
                    Color postColor, braceColor;
                    if (up == null)
                    {
                        state = "上の階なし（階高で仮表示）";
                        postColor = braceColor = NoUpperColor;
                    }
                    else if (upMarks.Count == 0 || Near(a) || Near(c) || Near(((a.X + c.X) / 2, (a.Y + c.Y) / 2)))
                    {
                        state = upMarks.Count == 0 ? "上の階に叉線なし" : "上の階の叉線と一致";
                        postColor = PostColor; braceColor = BraceColor;
                    }
                    else
                    {
                        state = "⚠ 上の階の叉線と一致しません";
                        postColor = braceColor = UnmatchedColor;
                        pillarMiss++;
                    }
                    string tip = $"{f.Name}　{(p.IsK ? "K 柱" : "単柱")} {p.Code}　{state}\n下端 Z={zb:0}（梁右面）　上端 Z={ztp:0}（上階梁左面）　柱長 {ztp - zb:0}";
                    foreach (var gm in PillarModels(p.IsK, a, c, zb, ztp, Freeze(MaterialHelper.CreateMaterial(postColor)), Freeze(MaterialHelper.CreateMaterial(braceColor))))
                    {
                        group.Children.Add(gm);
                        _tips[gm] = tip;
                    }
                }

                // 上の階の叉線のうち、この階の柱が無いもの（赤い印）
                if (up != null && (opt.VisibleFloors == null || opt.VisibleFloors.Contains(up.Id)))
                {
                    var pts = f.Pillars.SelectMany(p => new[] { (X: p.AX + o.Dx, Y: p.AY + o.Dy), (X: p.BX + o.Dx, Y: p.BY + o.Dy), (X: p.CX + o.Dx, Y: p.CY + o.Dy) }).ToList();
                    var missMat = Freeze(MaterialHelper.CreateMaterial(MarkMissColor));
                    foreach (var m in upMarks)
                    {
                        if (pts.Any(q => (q.X - m.X) * (q.X - m.X) + (q.Y - m.Y) * (q.Y - m.Y) <= tol2)) continue;
                        markMiss++;
                        var mb = new MeshBuilder(false, false);
                        mb.AddBox(new Point3D(m.X, m.Y, ztp - 40), 160, 160, 80);
                        var gm = new GeometryModel3D(Freeze(mb.ToMesh()), missMat);
                        group.Children.Add(gm);
                        _tips[gm] = $"{up.Name}　叉線（下の階 {f.Name} に対応する柱がありません）";
                    }
                }
                if (group.Children.Count > restStart) _steps.Add((restStart, group.Children.Count, false));
            }

            _fullGroup = group;
            _root.Content = group;
            foreach (var l in _labelAt) _root.Children.Add(l.Label);
            _hasContent = group.Children.Count > 0;

            var sb = new StringBuilder();
            sb.AppendLine($"{floors.Count} 階　梁 {beamTotal} 本　柱 {pillarTotal} 本　階高 {opt.FloorHeight:0} mm" + (opt.Explode > 0 ? $"（分解 +{opt.Explode:0}）" : ""));
            sb.AppendLine($"連接線 {linkTotal} 本" + (opt.ShowLinks ? "" : "（非表示）"));
            sb.AppendLine($"穴 {holeTotal} 個" + (opt.ShowHoles ? "" : "（非表示）") + (holeBad > 0 ? $"　⚠ 位置に問題のある穴 {holeBad} 個（赤）" : ""));
            sb.AppendLine($"金物 B {fitB} 個・BG {fitBG} 個" + (opt.ShowFittings ? "" : "（非表示）") + (fitMiss > 0 ? $"　⚠ 取り付く梁が見つからない金物 {fitMiss} 個（非表示）" : ""));
            if (pillarMiss > 0) sb.AppendLine($"⚠ 上の階の叉線と一致しない柱 {pillarMiss} 本（橙）");
            if (markMiss > 0) sb.AppendLine($"⚠ 下の階に柱が無い叉線 {markMiss} 箇所（赤）");
            sb.Append("操作：左ドラッグ＝回転　右ドラッグ＝移動　ホイール＝拡大縮小");
            _summary = sb.ToString();
            _info.Text = _summary;

            if (resetCamera) ResetCamera();
        }

        public void ResetCamera()
        {
            if (!_hasContent) return;
            var dir = new Vector3D(-1, 1.4, -0.9);
            _viewport.Camera = new PerspectiveCamera
            {
                Position = new Point3D(-dir.X, -dir.Y, -dir.Z),
                LookDirection = dir,
                UpDirection = new Vector3D(0, 0, 1),
                FieldOfView = 45,
            };
            _viewport.ZoomExtents(0);
        }

        /// <summary>構築過程を再生中か。</summary>
        public bool IsBuilding => _buildTimer.IsEnabled;

        /// <summary>構築過程の開始・終了時に発火する（ボタン表示の更新用）。</summary>
        public event EventHandler? BuildStateChanged;

        /// <summary>構築過程で、梁 1 本を置いてから次の梁を置くまでの間隔（秒）。再生中に変えると次の間隔から反映。</summary>
        public double BuildInterval
        {
            get => _buildIntervalSec;
            set
            {
                _buildIntervalSec = Math.Clamp(value, 0.1, 10);
                if (_buildTimer.IsEnabled) _buildTimer.Interval = TimeSpan.FromSeconds(_buildIntervalSec);
            }
        }

        /// <summary>
        /// 構築過程：空の状態から、梁（穴込み）を下の階から 1 本ずつ置く。梁 1 本ごとに設定の秒数だけ待つ。
        /// 同じ階の柱・連接線は、その階の最後の梁の直後にまとめて出る（待たない）。
        /// </summary>
        public void PlayBuild()
        {
            if (_fullGroup == null || _fullGroup.Children.Count == 0) return;
            StopBuildTimer();
            // 視点は完成形が全部入る位置に決めてから、空の状態で始める
            _root.Children.Clear();
            _root.Content = _fullGroup;
            ResetCamera();
            _shownGroup = new Model3DGroup();
            _root.Content = _shownGroup;
            _buildNext = 0;
            _labelNext = 0;
            _stepNext = 0;
            _buildTimer.Interval = TimeSpan.FromSeconds(_buildIntervalSec);
            _info.Text = $"構築中　梁 0 / {_steps.Count(s => s.IsBeam)}";
            _buildTimer.Start();
            BuildStateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>構築過程を止めて、完成形をすべて表示する。</summary>
        public void StopBuild() => FinishBuild();

        private void OnBuildTick(object? sender, EventArgs e)
        {
            if (_fullGroup == null || _shownGroup == null) { FinishBuild(); return; }
            var items = _fullGroup.Children;
            // 1 回の tick で、梁 1 本（と、その後ろに続く同じ階の柱などの塊）を置く
            bool beamDone = false;
            while (_stepNext < _steps.Count && !(beamDone && _steps[_stepNext].IsBeam))
            {
                var s = _steps[_stepNext++];
                for (int k = s.Start; k < s.End; k++) _shownGroup.Children.Add(items[k]);
                _buildNext = s.End;
                while (_labelNext < _labelAt.Count && _labelAt[_labelNext].Index <= _buildNext)
                    _root.Children.Add(_labelAt[_labelNext++].Label);
                if (s.IsBeam) beamDone = true;
            }
            if (_stepNext >= _steps.Count) { FinishBuild(); return; }
            _info.Text = $"構築中　梁 {_steps.Take(_stepNext).Count(s => s.IsBeam)} / {_steps.Count(s => s.IsBeam)}　（間隔 {_buildIntervalSec:0.0} 秒）";
        }

        private void FinishBuild()
        {
            StopBuildTimer();
            _shownGroup = null;
            if (_fullGroup == null) return;
            _root.Children.Clear();
            _root.Content = _fullGroup;
            foreach (var l in _labelAt) _root.Children.Add(l.Label);
            _info.Text = _summary;
        }

        private void StopBuildTimer()
        {
            if (!_buildTimer.IsEnabled) return;
            _buildTimer.Stop();
            BuildStateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>H 形鋼（ウェブ鉛直、上フランジ上面＝zTop）。</summary>
        private static GeometryModel3D? BeamModel(BuildingBeam b, FloorOffset o, double zTop, Material mat)
        {
            var s = b.Size;
            double L = b.Length;
            if (L < 1) return null;
            double H = s.H, B = s.B, tw = s.Tw, tf = s.Tf;
            double cx = (b.X0 + b.X1) / 2 + o.Dx, cy = (b.Y0 + b.Y1) / 2 + o.Dy;
            double zb = zTop - H;
            var mb = new MeshBuilder(false, false);
            if (b.Horizontal)
            {
                mb.AddBox(new Point3D(cx, cy, zb + tf / 2), L, B, tf);
                mb.AddBox(new Point3D(cx, cy, zTop - tf / 2), L, B, tf);
                mb.AddBox(new Point3D(cx, cy, zb + H / 2), L, tw, H - 2 * tf);
            }
            else
            {
                mb.AddBox(new Point3D(cx, cy, zb + tf / 2), B, L, tf);
                mb.AddBox(new Point3D(cx, cy, zTop - tf / 2), B, L, tf);
                mb.AddBox(new Point3D(cx, cy, zb + H / 2), tw, L, H - 2 * tf);
            }
            return new GeometryModel3D(Freeze(mb.ToMesh()), mat) { BackMaterial = mat };
        }

        /// <summary>
        /// 梁の穴（局所座標 → 全体座標）。局所 X＝先端（X0,Y0）からの材軸方向、局所 Y＝横方向、局所 Z＝梁下端から。
        /// 横方向の正の向きは材軸の左側（水平梁＝+Y、垂直梁＝-X）とする。フランジの穴は中心に対して左右対称の対なので、
        /// どちら向きでも見た目は変わらない。ウェブの穴は貫通なので横方向の向きに依らない。
        /// 梁ごとに 1 つ（問題のある穴は別の 1 つ）にまとめて描く（穴の数が多いので）。
        /// </summary>
        private static IEnumerable<GeometryModel3D> HoleModels(BuildingBeam b, FloorOffset o, double zTop, Material ok, Material bad)
        {
            if (b.Holes.Count == 0) yield break;
            double sx = b.X0 + o.Dx, sy = b.Y0 + o.Dy, zb = zTop - b.Size.H;
            double ux = b.Horizontal ? 1 : 0, uy = b.Horizontal ? 0 : 1;   // 材軸
            double nx = b.Horizontal ? 0 : -1, ny = b.Horizontal ? 1 : 0;  // 横方向
            Point3D G((double X, double Y, double Z) p) => new(sx + ux * p.X + nx * p.Y, sy + uy * p.X + ny * p.Y, zb + p.Z);

            var good = new MeshBuilder(false, false);
            var wrong = new MeshBuilder(false, false);
            int ng = 0, nw = 0;
            foreach (var h in b.Holes)
            {
                var mb = h.Problems.Count > 0 ? wrong : good;
                // cap 付きの AddCylinder の第 3 引数は半径（Beam3DView と同じ）
                mb.AddCylinder(G(h.P1), G(h.P2), h.Source.Diameter / 2, 16, true, true);
                if (h.Problems.Count > 0) nw++; else ng++;
            }
            if (ng > 0) yield return new GeometryModel3D(Freeze(good.ToMesh()), ok);
            if (nw > 0) yield return new GeometryModel3D(Freeze(wrong.ToMesh()), bad);
        }

        /// <summary>
        /// 金物が取り付く梁（勝方）。金物の向きが上下なら水平梁、左右なら垂直梁で、接合の中心がその梁の上にあるもの。
        /// 保存されている BeamId は分割前の親梁のことがあるので位置で探し、Id が合う梁を優先する。
        /// </summary>
        private static BuildingBeam? FindFittingHost(BuildingFloor f, BuildingFitting ft)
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
        private static (BuildingBeam Beam, double EndDist)? FindFittingLoser(BuildingFloor f, BuildingFitting ft, BuildingBeam host)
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
        private static void AddFitting(MeshBuilder mb, MeshBuilder bolts, BuildingFitting ft, BuildingBeam host,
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

            // 底板の 4 本のボルト（頭だけ見える。軸は底板とウェブの中）
            foreach (double a in new[] { -bp, bp })
                foreach (double z in new[] { zMid - bp, zMid + bp })
                    bolts.AddCylinder(P(a, nBase, z), P(a, nBase + bh, z), br, 6, true, true);

            if (ft.Kind != FittingKind.BG)
            {
                Box(-hr, hr, nBase, nOut, zLo + cap, zHi - cap); // 中リブ
                return;
            }

            // BG：長い中リブ。敗方の端面から GEdge の位置に 2 穴、そこから GEdge 先までリブ
            double endDist = loser?.EndDist ?? s.B / 2 + FittingDefaults.DefaultGap;
            double lw = (loser?.Beam.Size.Tw ?? s.Tw) / 2;
            double nHole = endDist + FittingDefaults.GEdge, nEnd = nHole + FittingDefaults.GEdge;
            double ra = lw + hr; // リブの厚さ中心（敗方のウェブの + 側の面に当てる）
            Box(ra - hr, ra + hr, nBase, nEnd, zLo + cap, zHi - cap);
            foreach (double z in new[] { zMid - bp, zMid + bp })
            {
                bolts.AddCylinder(P(ra + hr, nHole, z), P(ra + hr + bh, nHole, z), br, 6, true, true);        // リブ側の頭
                if (loser != null)
                    bolts.AddCylinder(P(-lw - bh, nHole, z), P(-lw, nHole, z), br, 6, true, true);            // 敗方のウェブ側のナット
            }
        }

        /// <summary>
        /// 単柱：竖柱 1 本。K 柱：竖柱 2 本（A・B）＋斜撑 2 本（B の上端 → A の中間 → B の下端）。
        /// 向きは当面 A／B の順のまま（左右の入れ替えは考慮しない）。
        /// </summary>
        private static List<GeometryModel3D> PillarModels(bool isK, (double X, double Y) a, (double X, double Y) b, double zb, double zt, Material postMat, Material braceMat)
        {
            double ps = BuildingDefaults.PostSize, len = Math.Max(zt - zb, 1);
            var posts = new MeshBuilder(false, false);
            posts.AddBox(new Point3D(a.X, a.Y, zb + len / 2), ps, ps, len);
            var result = new List<GeometryModel3D>();
            if (isK)
            {
                posts.AddBox(new Point3D(b.X, b.Y, zb + len / 2), ps, ps, len);
                double dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Sqrt(dx * dx + dy * dy);
                if (d > ps)
                {
                    double ux = dx / d, uy = dy / d, h = ps / 2, bs = BuildingDefaults.BraceSize;
                    var pa = new Point3D(a.X + ux * h, a.Y + uy * h, zb + len / 2);
                    var pTop = new Point3D(b.X - ux * h, b.Y - uy * h, zt - bs);
                    var pBot = new Point3D(b.X - ux * h, b.Y - uy * h, zb + bs);
                    var br = new MeshBuilder(false, false);
                    double r = bs / Math.Sqrt(2); // 4 分割の円柱＝一辺 bs の角管
                    br.AddCylinder(pTop, pa, r, 4, true, true);
                    br.AddCylinder(pa, pBot, r, 4, true, true);
                    result.Add(new GeometryModel3D(Freeze(br.ToMesh()), braceMat) { BackMaterial = braceMat });
                }
            }
            result.Insert(0, new GeometryModel3D(Freeze(posts.ToMesh()), postMat) { BackMaterial = postMat });
            return result;
        }

        private static T Freeze<T>(T f) where T : Freezable
        {
            if (f.CanFreeze) f.Freeze();
            return f;
        }

        private static BillboardTextVisual3D Label(string text, Point3D pos, Color color) => new()
        {
            Text = text,
            Position = pos,
            Foreground = new SolidColorBrush(color),
            Background = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)),
            FontSize = 14,
            FontWeight = FontWeights.Bold,
        };

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var hits = Viewport3DHelper.FindHits(_viewport.Viewport, e.GetPosition(_viewport.Viewport));
            var tip = hits.Select(h => h.Model as GeometryModel3D)
                          .Where(m => m != null && _tips.ContainsKey(m))
                          .Select(m => _tips[m!])
                          .FirstOrDefault();
            if (tip == null) { _hover.Visibility = Visibility.Collapsed; return; }
            _hover.Text = tip;
            _hover.Visibility = Visibility.Visible;
        }
    }
}
