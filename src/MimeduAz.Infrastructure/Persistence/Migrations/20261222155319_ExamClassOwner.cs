using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExamClassOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerId",
                table: "exam_classes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_exam_classes_OwnerId",
                table: "exam_classes",
                column: "OwnerId");

            migrationBuilder.AddForeignKey(
                name: "FK_exam_classes_users_OwnerId",
                table: "exam_classes",
                column: "OwnerId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_exam_classes_users_OwnerId",
                table: "exam_classes");

            migrationBuilder.DropIndex(
                name: "IX_exam_classes_OwnerId",
                table: "exam_classes");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "exam_classes");
        }
    }
}
