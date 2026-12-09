using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations.SqlServer.Migrations
{
    /// <summary>
    /// 2026年12月10日 JwHoleDatas.PairPitch（SQLite 側 JwData/Migrations/20261210000000_hole-addpairpitch.cs と同じ内容）。
    /// 手書きのため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261210000000_hole-addpairpitch")]
    public partial class holeaddpairpitch : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(name: "PairPitch", table: "JwHoleDatas", type: "float", nullable: false, defaultValue: 56.0);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "PairPitch", table: "JwHoleDatas");
        }
    }
}
