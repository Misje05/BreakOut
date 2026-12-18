using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Breakout.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScreeningRunStrategy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StrategyId",
                table: "ScreeningRuns",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScreeningRuns_StrategyId",
                table: "ScreeningRuns",
                column: "StrategyId");

            migrationBuilder.AddForeignKey(
                name: "FK_ScreeningRuns_Strategies_StrategyId",
                table: "ScreeningRuns",
                column: "StrategyId",
                principalTable: "Strategies",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ScreeningRuns_Strategies_StrategyId",
                table: "ScreeningRuns");

            migrationBuilder.DropIndex(
                name: "IX_ScreeningRuns_StrategyId",
                table: "ScreeningRuns");

            migrationBuilder.DropColumn(
                name: "StrategyId",
                table: "ScreeningRuns");
        }
    }
}
