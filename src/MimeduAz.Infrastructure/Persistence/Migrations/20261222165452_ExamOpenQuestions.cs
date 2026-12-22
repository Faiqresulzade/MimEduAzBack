using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExamOpenQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AnswerHint",
                table: "exam_questions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrectAnswer",
                table: "exam_questions",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "exam_questions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Closed");

            migrationBuilder.AddColumn<bool>(
                name: "OrderMatters",
                table: "exam_questions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string[]>(
                name: "TextAnswers",
                table: "exam_class_attempts",
                type: "text[]",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnswerText",
                table: "exam_answers",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnswerHint",
                table: "exam_questions");

            migrationBuilder.DropColumn(
                name: "CorrectAnswer",
                table: "exam_questions");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "exam_questions");

            migrationBuilder.DropColumn(
                name: "OrderMatters",
                table: "exam_questions");

            migrationBuilder.DropColumn(
                name: "TextAnswers",
                table: "exam_class_attempts");

            migrationBuilder.DropColumn(
                name: "AnswerText",
                table: "exam_answers");
        }
    }
}
