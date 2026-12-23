using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExamWrittenAnswers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "CorrectAnswer",
                table: "exam_questions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Points",
                table: "exam_questions",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal[]>(
                name: "GivenPoints",
                table: "exam_class_attempts",
                type: "numeric[]",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PendingCount",
                table: "exam_class_attempts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PendingCount",
                table: "exam_attempts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "AnswerText",
                table: "exam_answers",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Points",
                table: "exam_answers",
                type: "numeric(6,2)",
                precision: 6,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "exam_answer_photos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClassAttemptId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_exam_answer_photos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_exam_answer_photos_exam_attempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "exam_attempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_exam_answer_photos_exam_class_attempts_ClassAttemptId",
                        column: x => x.ClassAttemptId,
                        principalTable: "exam_class_attempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_exam_answer_photos_exam_questions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "exam_questions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_exam_answer_photos_AttemptId",
                table: "exam_answer_photos",
                column: "AttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_exam_answer_photos_ClassAttemptId",
                table: "exam_answer_photos",
                column: "ClassAttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_exam_answer_photos_QuestionId",
                table: "exam_answer_photos",
                column: "QuestionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "exam_answer_photos");

            migrationBuilder.DropColumn(
                name: "Points",
                table: "exam_questions");

            migrationBuilder.DropColumn(
                name: "GivenPoints",
                table: "exam_class_attempts");

            migrationBuilder.DropColumn(
                name: "PendingCount",
                table: "exam_class_attempts");

            migrationBuilder.DropColumn(
                name: "PendingCount",
                table: "exam_attempts");

            migrationBuilder.DropColumn(
                name: "Points",
                table: "exam_answers");

            migrationBuilder.AlterColumn<string>(
                name: "CorrectAnswer",
                table: "exam_questions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "AnswerText",
                table: "exam_answers",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(4000)",
                oldMaxLength: 4000,
                oldNullable: true);
        }
    }
}
