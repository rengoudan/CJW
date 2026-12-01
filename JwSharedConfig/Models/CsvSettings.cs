using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace JwSharedConfig.Models
{
    public class CsvSettings
    {
        public int Hxnum { get; set; } = 1;

        public double Hxjianju { get; set; } = 0.0;

        public int Zxnum { get; set; } = 1;
        public double Zxjianju { get;set; } = 0.0;

        public double Ytiaozheng { get; set;} = 0.0;

        public double Kongjing { get; set; } = 0.0;

        /// <summary>
        /// 2026年12月1日 穴位置（先端からの距離）に小数を許可するか。false なら CSV 出力時に整数へ四捨五入する。既定 true（従来どおり）。
        /// </summary>
        public bool AllowDecimal { get; set; } = true;
    }
}
