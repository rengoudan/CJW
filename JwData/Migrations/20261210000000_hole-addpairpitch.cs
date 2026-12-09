using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations
{
    /// <summary>
    /// 2026年12月10日 JwHoleDatas.PairPitch：一対の孔の間隔（mm）。連結（BR8）端点の孔で勝方が 200 のとき 156 など。
    /// 既存の孔は従来どおり 56。
    /// dotnet ef（net6 用）が使えない環境で手書きしたため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261210000000_hole-addpairpitch")]
    public partial class holeaddpairpitch : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(name: "PairPitch", table: "JwHoleDatas", type: "REAL", nullable: false, defaultValue: 56.0);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "PairPitch", table: "JwHoleDatas");
        }
    }
}
