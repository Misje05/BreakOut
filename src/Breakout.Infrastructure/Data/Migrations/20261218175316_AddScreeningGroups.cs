using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Breakout.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScreeningGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "InitializedGroups",
                table: "Strategies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Group",
                table: "ScreeningRuns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ScreeningGroup",
                table: "Instruments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Strategies that have already run had their first overview for the daily group (the only group so far).
            migrationBuilder.Sql("UPDATE \"Strategies\" SET \"InitializedGroups\" = 1 WHERE \"InitialRunCompletedAt\" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InitializedGroups",
                table: "Strategies");

            migrationBuilder.DropColumn(
                name: "Group",
                table: "ScreeningRuns");

            migrationBuilder.DropColumn(
                name: "ScreeningGroup",
                table: "Instruments");
        }
    }
}
