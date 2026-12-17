using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Uchat.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageThreadRoot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ThreadRootMessageId",
                table: "Messages",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Messages_ChatId_ThreadRootMessageId_SentAtUtc",
                table: "Messages",
                columns: new[] { "ChatId", "ThreadRootMessageId", "SentAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Messages_ThreadRootMessageId",
                table: "Messages",
                column: "ThreadRootMessageId");

            migrationBuilder.AddForeignKey(
                name: "FK_Messages_Messages_ThreadRootMessageId",
                table: "Messages",
                column: "ThreadRootMessageId",
                principalTable: "Messages",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Messages_Messages_ThreadRootMessageId",
                table: "Messages");

            migrationBuilder.DropIndex(
                name: "IX_Messages_ChatId_ThreadRootMessageId_SentAtUtc",
                table: "Messages");

            migrationBuilder.DropIndex(
                name: "IX_Messages_ThreadRootMessageId",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "ThreadRootMessageId",
                table: "Messages");
        }
    }
}
