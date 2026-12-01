using JwData;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations
{
    /// <summary>
    /// 2026年12月1日 梁の幅（100/200）対応。
    /// ・JwBeamDatas：測った幅・幅の区分・G 端の距離（既存の梁は従来どおり 100 / 55）
    /// ・JwCustDesignConstDatas：200 梁勝方の隙間（既定 5）
    /// ・JwMaterialDatas：梁の幅の区分（既存の梁材料は 100 とする。梁以外は null）
    /// dotnet ef（net6 用）が使えない環境で手書きしたため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261201000000_beam-addwidth")]
    public partial class beamaddwidth : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(name: "SectionWidth", table: "JwBeamDatas", type: "REAL", nullable: false, defaultValue: 100.0);
            migrationBuilder.AddColumn<int>(name: "WidthType", table: "JwBeamDatas", type: "INTEGER", nullable: false, defaultValue: 100);
            migrationBuilder.AddColumn<double>(name: "StartGOffset", table: "JwBeamDatas", type: "REAL", nullable: false, defaultValue: 55.0);
            migrationBuilder.AddColumn<double>(name: "EndGOffset", table: "JwBeamDatas", type: "REAL", nullable: false, defaultValue: 55.0);

            migrationBuilder.AddColumn<double>(name: "Gap200", table: "JwCustDesignConstDatas", type: "REAL", nullable: false, defaultValue: 5.0);

            migrationBuilder.AddColumn<int>(name: "BeamWidth", table: "JwMaterialDatas", type: "INTEGER", nullable: true);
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
