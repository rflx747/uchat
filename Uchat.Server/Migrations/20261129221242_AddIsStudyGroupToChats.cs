using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Uchat.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddIsStudyGroupToChats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsStudyGroup",
                table: "Chats",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsStudyGroup",
                table: "Chats");
        }
    }
}
