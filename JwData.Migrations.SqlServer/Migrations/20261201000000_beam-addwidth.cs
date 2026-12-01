using JwData;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations.SqlServer.Migrations
{
    /// <summary>
    /// 2026年12月1日 梁の幅（100/200）対応（SQLite 側 JwData/Migrations/20261201000000_beam-addwidth.cs と同じ内容）。
    /// 手書きのため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261201000000_beam-addwidth")]
    public partial class beamaddwidth : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(name: "SectionWidth", table: "JwBeamDatas", type: "float", nullable: false, defaultValue: 100.0);
            migrationBuilder.AddColumn<int>(name: "WidthType", table: "JwBeamDatas", type: "int", nullable: false, defaultValue: 100);
            migrationBuilder.AddColumn<double>(name: "StartGOffset", table: "JwBeamDatas", type: "float", nullable: false, defaultValue: 55.0);
            migrationBuilder.AddColumn<double>(name: "EndGOffset", table: "JwBeamDatas", type: "float", nullable: false, defaultValue: 55.0);

            migrationBuilder.AddColumn<double>(name: "Gap200", table: "JwCustDesignConstDatas", type: "float", nullable: false, defaultValue: 5.0);

            migrationBuilder.AddColumn<int>(name: "BeamWidth", table: "JwMaterialDatas", type: "int", nullable: true);
            migrationBuilder.Sql("UPDATE JwMaterialDatas SET BeamWidth = 100 WHERE MaterialType = 0"); // MaterialType.梁
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "SectionWidth", table: "JwBeamDatas");
            migrationBuilder.DropColumn(name: "WidthType", table: "JwBeamDatas");
            migrationBuilder.DropColumn(name: "StartGOffset", table: "JwBeamDatas");
            migrationBuilder.DropColumn(name: "EndGOffset", table: "JwBeamDatas");
            migrationBuilder.DropColumn(name: "Gap200", table: "JwCustDesignConstDatas");
            migrationBuilder.DropColumn(name: "BeamWidth", table: "JwMaterialDatas");
        }
    }
}
