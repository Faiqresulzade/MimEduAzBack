using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrainingExam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TrainingId",
                table: "exams",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_exams_TrainingId",
                table: "exams",
                column: "TrainingId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_exams_trainings_TrainingId",
                table: "exams",
                column: "TrainingId",
                principalTable: "trainings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_exams_trainings_TrainingId",
                table: "exams");

            migrationBuilder.DropIndex(
                name: "IX_exams_TrainingId",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "TrainingId",
                table: "exams");
        }
    }
}
