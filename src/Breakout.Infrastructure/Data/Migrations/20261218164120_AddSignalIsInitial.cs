using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Breakout.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSignalIsInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsInitial",
                table: "Signals",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsInitial",
                table: "Signals");
        }
    }
}
