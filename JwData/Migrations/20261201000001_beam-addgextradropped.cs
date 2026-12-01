using JwData;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations
{
    /// <summary>
    /// 2026年12月1日 JwBeamDatas.HasDroppedGExtraHole：G 端の上下追加穴を K柱・下階柱の穴に近すぎるため削除した梁（要確認）。
    /// 既存の梁は false（再解析・保存で設定される）。
    /// dotnet ef（net6 用）が使えない環境で手書きしたため Designer（BuildTargetModel）は無い。モデルのスナップショットは更新済み。
    /// </summary>
    [DbContext(typeof(JwDataContext))]
    [Migration("20261201000001_beam-addgextradropped")]
    public partial class beamaddgextradropped : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "HasDroppedGExtraHole", table: "JwBeamDatas", type: "INTEGER", nullable: false, defaultValue: false);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "HasDroppedGExtraHole", table: "JwBeamDatas");
        }
    }
}
