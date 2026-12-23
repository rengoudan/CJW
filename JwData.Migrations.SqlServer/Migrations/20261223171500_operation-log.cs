using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JwData.Migrations.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class operationlog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwProjectSubDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwProjectSubDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwProjectSubDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwProjectSubDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwProjectSubDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwProjectMainDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwProjectMainDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwProjectMainDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwProjectMainDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwProjectMainDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwMaterialTypeDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwMaterialTypeDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwMaterialTypeDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwMaterialTypeDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwMaterialTypeDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwMaterialDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwMaterialDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwMaterialDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwMaterialDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwMaterialDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwCustomerDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwCustomerDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwCustomerDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwCustomerDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwCustomerDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwCustDesignConstDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwCustDesignConstDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwCustDesignConstDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwCustDesignConstDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwCustDesignConstDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CreatedUserId",
                table: "JwBudgetMainDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreatedUserName",
                table: "JwBudgetMainDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedTime",
                table: "JwBudgetMainDatas",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "UpdatedUserId",
                table: "JwBudgetMainDatas",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UpdatedUserName",
                table: "JwBudgetMainDatas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "JwLocalSyncs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SourceKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MachineName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Time = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Summary = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JwLocalSyncs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "JwOperationLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Time = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    MachineName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Target = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ProjectId = table.Column<long>(type: "bigint", nullable: true),
                    ProjectName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FloorId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    FloorName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JwOperationLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JwLocalSyncs_SourceKey",
                table: "JwLocalSyncs",
                column: "SourceKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JwOperationLogs_ProjectId_Id",
                table: "JwOperationLogs",
                columns: new[] { "ProjectId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JwLocalSyncs");

            migrationBuilder.DropTable(
                name: "JwOperationLogs");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwProjectSubDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwProjectSubDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwProjectSubDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwProjectSubDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwProjectSubDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwProjectMainDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwProjectMainDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwProjectMainDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwProjectMainDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwProjectMainDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwMaterialTypeDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwMaterialTypeDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwMaterialTypeDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwMaterialTypeDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwMaterialTypeDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwMaterialDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwMaterialDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwMaterialDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwMaterialDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwMaterialDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwCustomerDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwCustomerDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwCustomerDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwCustomerDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwCustomerDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwCustDesignConstDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwCustDesignConstDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwCustDesignConstDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwCustDesignConstDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwCustDesignConstDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserId",
                table: "JwBudgetMainDatas");

            migrationBuilder.DropColumn(
                name: "CreatedUserName",
                table: "JwBudgetMainDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedTime",
                table: "JwBudgetMainDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserId",
                table: "JwBudgetMainDatas");

            migrationBuilder.DropColumn(
                name: "UpdatedUserName",
                table: "JwBudgetMainDatas");
        }
    }
}
