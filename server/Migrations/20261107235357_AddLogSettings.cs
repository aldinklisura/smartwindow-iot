using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartWindow.Migrations
{
    /// <inheritdoc />
    public partial class AddLogSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LogMaxPerWindow",
                table: "Users",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogRetentionDays",
                table: "Users",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LogMaxPerWindow",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LogRetentionDays",
                table: "Users");
        }
    }
}
