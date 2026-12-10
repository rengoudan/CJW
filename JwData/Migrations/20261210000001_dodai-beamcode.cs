using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations
{
    /// <summary>
    /// 2026年12月10日 土台梁符号。
    ///   ・JwDodaiBeamCodeDatas：工事ごとの土台梁符号
    ///   ・JwProjectMainDatas.NoDodaiBeamCode：土台梁符号なし（確認済み）
    ///   ・JwBeamDatas.RawInitialBeamCode / IsDodaiShifted：顺延前の初期梁符号・顺延したか（既存の梁は "" / false）
    /// dotnet ef（net6 用）が使えない環境で手書きしたため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261210000001_dodai-beamcode")]
    public partial class dodaibeamcode : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "NoDodaiBeamCode", table: "JwProjectMainDatas", type: "INTEGER", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>(name: "IsDodaiShifted", table: "JwBeamDatas", type: "INTEGER", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<string>(name: "RawInitialBeamCode", table: "JwBeamDatas", type: "TEXT", nullable: false, defaultValue: "");

            migrationBuilder.CreateTable(
                name: "JwDodaiBeamCodeDatas",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    JwProjectMainDataId = table.Column<long>(type: "INTEGER", nullable: false),
                    BeamCode = table.Column<string>(type: "TEXT", nullable: false),
                    SortNo = table.Column<int>(type: "INTEGER", nullable: false),
                    Remark = table.Column<string>(type: "TEXT", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JwDodaiBeamCodeDatas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JwDodaiBeamCodeDatas_JwProjectMainDatas_JwProjectMainDataId",
                        column: x => x.JwProjectMainDataId,
                        principalTable: "JwProjectMainDatas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JwDodaiBeamCodeDatas_JwProjectMainDataId",
                table: "JwDodaiBeamCodeDatas",
                column: "JwProjectMainDataId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "JwDodaiBeamCodeDatas");
            migrationBuilder.DropColumn(name: "RawInitialBeamCode", table: "JwBeamDatas");
            migrationBuilder.DropColumn(name: "IsDodaiShifted", table: "JwBeamDatas");
            migrationBuilder.DropColumn(name: "NoDodaiBeamCode", table: "JwProjectMainDatas");
        }
    }
}
