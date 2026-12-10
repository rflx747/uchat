using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Uchat.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskMaterial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MaterialFileName",
                table: "Tasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "MaterialSize",
                table: "Tasks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaterialStoredName",
                table: "Tasks",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaterialFileName",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "MaterialSize",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "MaterialStoredName",
                table: "Tasks");
        }
    }
}
