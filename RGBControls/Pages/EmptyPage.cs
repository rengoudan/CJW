using JwShapeCommon;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RGBJWMain.Pages
{
    using RGBControls.Classes;
    public partial class EmptyPage : AppPage
    {
        public EmptyPage()
        {
            InitializeComponent();
        }

        /// <summary>2026年11月24日 ワークベンチ（ホーム）として開く（EmptyPage.Workbench.cs）。</summary>
        public EmptyPage(RGBControls.Pages.IWorkbenchHost host)
        {
            InitializeComponent();
            BuildWorkbench(host);
        }
    }
}
