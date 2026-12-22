using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExamImportLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExamImportPerMonth",
                table: "ai_settings",
                type: "integer",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "ai_settings",
                keyColumn: "Id",
                keyValue: 1,
                column: "ExamImportPerMonth",
                value: null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExamImportPerMonth",
                table: "ai_settings");
        }
    }
}
