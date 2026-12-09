using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Uchat.Server.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskReviewFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssignmentKey",
                table: "Tasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ChatId",
                table: "Tasks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewComment",
                table: "Tasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewStatus",
                table: "Tasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAtUtc",
                table: "Tasks",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AssignmentKey",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "ChatId",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "ReviewComment",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "ReviewStatus",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "SubmittedAtUtc",
                table: "Tasks");
        }
    }
}
