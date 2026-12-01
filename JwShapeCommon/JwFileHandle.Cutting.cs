using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 切断（梁在中途断开制作）的识别与切断梁的生成。
    ///
    /// 业务规则：
    ///   · 切断标记是一个有朝向的三角形（JwDirected），来源按「切断的绘制方式」与颜色设置决定：
    ///       绘制方式=线                   → 切断色的线围成的三角形
    ///       绘制方式=solid 且与柱同色      → 柱识别后剩下的三角形 solid
    ///       绘制方式=solid 且图纸上有切断色 solid → 这些 solid
    ///       否则                          → 块定义内的切断 solid / 切断线
    ///   · 标记接触某根梁、且朝向与梁垂直（水平梁朝上/下，垂直梁朝左/右）时，该梁在标记点切断。
    ///     一个标记只作用于第一根符合条件的梁。
    ///   · 有切断点的梁拆成子梁（BeamSpliteDouble），原梁作为父梁不再输出。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>识别出的切断标记</summary>
        public List<JwDirected> Directeds = new List<JwDirected>();

        /// <summary>被切断的父梁</summary>
        public List<JwBeam> ParentQieGeBeam = new List<JwBeam>();

        /// <summary>正在拆分的父梁（只接收这些梁在拆分时发出的部材追加通知）</summary>
        private HashSet<JwBeam>? _splittingBeams;

        #region 切断标记

        private void DetectCuttings()
        {
            var marks = JwFileConsts.SpliteDrawingMethod == PillarDrawingMethod.Line
                ? FindCuttingTrianglesFromLines()
                : CollectCuttingMarksFromSolids();
            Directeds = marks.Distinct(new JwDirectedComparint()).ToList();
            AssignCuttingsToBeams(Directeds);
        }

        private IEnumerable<JwDirected> FindCuttingTrianglesFromLines()
        {
            var lines = SenLst.Where(t => t.m_nPenColor == JwFileConsts.BeamSplitParseColor.ColorNumber).Select(ToXian).ToList();
            return new TriangleDetector().FindTriangles(lines);
        }

        /// <summary>2025年11月19日 针对切割柱子进行处理 增加三角线围成三角的识别</summary>
        private IEnumerable<JwDirected> CollectCuttingMarksFromSolids()
        {
            if (_pillarAndCuttingSameColor)
            {
                return _leftoverPillarTriangles.Select(b => new JwDirected(b)).Where(d => d.IsDirected).ToList();
            }
            if (_cuttingSolids.Count > 0)
            {
                return _cuttingSolids.Select(s => new JwDirected(s)).Where(d => d.IsDirected).ToList();
            }

            // 切断标记画在块（ブロック）定义内
            var marks = new List<JwDirected>();
            foreach (var block in JWWBlockLst)
            {
                if (_blockCuttingSolids.TryGetValue(block.m_nNumber, out var solids))
                    marks.Add(new JwDirected(block, solids));
            }
            foreach (var block in JWWBlockLst)
            {
                if (_blockCuttingSens.TryGetValue(block.m_nNumber, out var sens))
                    marks.Add(new JwDirected(block, sens));
            }
            return marks;
        }

        private void AssignCuttingsToBeams(IEnumerable<JwDirected> marks)
        {
            foreach (var mark in marks)
            {
                foreach (var beam in _tempBeams)
                {
                    if (beam.ContainsDirected(mark) || !beam.JieChuDirected(mark)) continue;

                    bool acrossBeam = beam.DirectionType == BeamDirectionType.Horizontal
                        ? mark.TaggDirect is TaggDirect.Up or TaggDirect.Down
                        : mark.TaggDirect is TaggDirect.Left or TaggDirect.Right;
                    if (!acrossBeam) continue;

                    beam.HasQieGe = true;
                    beam.QieGePoints.Add(mark.DirectPoint);
                    break;
                }
            }
        }

        #endregion

        #region 切断梁

        /// <summary>
        /// 有切断点的梁拆成子梁；Beams = 子梁 + 未切断的梁。
        /// 拆分时梁会通过全局事件通知新增的 B 部材，只在拆分期间订阅，且只接收本次正在拆分的梁发出的通知
        /// （原来在构造时订阅且从不退订：同一进程里先前创建的 JwFileHandle 也会收到之后其他图纸的部材）。
        /// </summary>
        private void SplitCutBeams()
        {
            var cutBeams = _tempBeams.Where(t => t.HasQieGe).ToList();
            var globalEvent = GlobalEvent.GetGlobalEvent();
            _splittingBeams = new HashSet<JwBeam>(cutBeams, ReferenceEqualityComparer.Instance);
            globalEvent.AddLinkPartEvent += OnSplitLinkPartAdded;
            try
            {
                foreach (var beam in cutBeams)
                {
                    Beams.AddRange(beam.BeamSpliteDouble());
                }
            }
            finally
            {
                globalEvent.AddLinkPartEvent -= OnSplitLinkPartAdded;
                _splittingBeams = null;
            }

            Beams.AddRange(_tempBeams.Where(t => !t.IsParentBeam));
            ParentQieGeBeam = cutBeams;

            HorizontalBeams = Beams.Where(t => t.DirectionType == BeamDirectionType.Horizontal).ToList();
            VerticalBeams = Beams.Where(t => t.DirectionType == BeamDirectionType.Vertical).ToList();
            BeamsCount = Beams.Count;
            HorizontalBeamsCount = HorizontalBeams.Count;
            VerticalBeamsCount = VerticalBeams.Count;
            JwLogging.AppLog.Debug("{Msg}", $"HorizontalBeams total:{HorizontalBeams.Count}");
            JwLogging.AppLog.Debug("{Msg}", $"VerticalBeams:{VerticalBeams.Count}");
            JwLogging.AppLog.Debug("{Msg}", $"Beams:{Beams.Count}");
        }

        /// <summary>拆分梁时新增的部材：同位置同方向没有部材时加入 AllLinkPart</summary>
        private void OnSplitLinkPartAdded(object? sender, AddLinkPartArgs e)
        {
            if (_splittingBeams == null || sender is not JwBeam beam || !_splittingBeams.Contains(beam)) return;
            if (e.LinkPart == null) return;
            if (!AllLinkPart.Any(t => t.BjCenterPoint == e.LinkPart.BjCenterPoint && t.Directed == e.LinkPart.Directed))
            {
                AllLinkPart.Add(e.LinkPart);
            }
        }

        #endregion
    }
}
