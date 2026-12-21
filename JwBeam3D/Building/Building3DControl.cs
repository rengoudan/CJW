using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace JwBeam3D.Building
{
    /// <summary>2026年11月27日 建物全体の 3D 表示（WinForms 用）。</summary>
    public sealed class Building3DControl : UserControl
    {
        private readonly Building3DView _view = new();
        private bool _shownOnce;

        public Building3DControl()
        {
            Controls.Add(new ElementHost { Dock = DockStyle.Fill, Child = _view });
            _view.BuildStateChanged += (s, e) => BuildStateChanged?.Invoke(this, e);
        }

        /// <summary>構築過程が再生中か。</summary>
        public bool IsBuilding => _view.IsBuilding;

        /// <summary>構築過程の開始・終了（ボタン表示の更新用）。</summary>
        public event EventHandler? BuildStateChanged;

        /// <summary>構築過程を最初から再生する（空の状態から部材を 1 本ずつ組み上げる）。</summary>
        public void PlayBuild() => _view.PlayBuild();

        /// <summary>構築過程を止めて、完成形をすべて表示する。</summary>
        public void StopBuild() => _view.StopBuild();

        /// <summary>梁 1 本ごとの構築間隔（秒）。</summary>
        public double BuildInterval { get => _view.BuildInterval; set => _view.BuildInterval = value; }

        /// <summary>2026年12月21日 B・BG にマウスを合わせたとき、金物の分解とボルトの着脱を再生するか（表示のみ）。</summary>
        public bool FittingDemoEnabled { get => _view.FittingDemoEnabled; set => _view.FittingDemoEnabled = value; }

        /// <summary>表示する。最初の 1 回だけ視点を全体が見える位置にする。</summary>
        public void ShowBuilding(IReadOnlyList<BuildingFloor> floors, IReadOnlyList<FloorOffset> offsets, BuildingViewOptions options)
        {
            try
            {
                if (floors.Count == 0)
                {
                    _view.ShowMessage("表示できる階がありません。");
                    return;
                }
                _view.Show(floors, offsets, options, resetCamera: !_shownOnce);
                _shownOnce = true;
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "建物 3D 表示に失敗");
                _view.ShowMessage("3D 表示に失敗しました: " + ex.Message);
            }
        }

        public void ResetCamera() => _view.ResetCamera();
    }
}
