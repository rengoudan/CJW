using JwData;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations.SqlServer.Migrations
{
    /// <summary>
    /// 2026年12月1日 JwBeamDatas.HasDroppedGExtraHole（SQLite 側 JwData/Migrations/20261201000001_beam-addgextradropped.cs と同じ内容）。
    /// 手書きのため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261201000001_beam-addgextradropped")]
    public partial class beamaddgextradropped : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "HasDroppedGExtraHole", table: "JwBeamDatas", type: "bit", nullable: false, defaultValue: false);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "HasDroppedGExtraHole", table: "JwBeamDatas");
        }
    }
}
