using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StudentVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "VisibleToStudents",
                table: "resources",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Mövcud oyun və xarici linklər (hamısı pulsuzdur) şagirdlərə açıqdır, videolar isə müəllifin seçiminə qalır.
            migrationBuilder.Sql(
                """UPDATE resources SET "VisibleToStudents" = TRUE WHERE "Type" = 'ExternalLink' AND NOT "IsPaid";""");

            // Rol seed-dən asılı qalmasın — qeydiyyat onsuz sınardı.
            migrationBuilder.Sql(
                """
                INSERT INTO roles ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
                SELECT '7d0c1c0e-5b0e-4c55-9a53-2f1f6f0b7a11', 'Pupil', 'PUPIL', '7d0c1c0e-5b0e-4c55-9a53-2f1f6f0b7a12'
                WHERE NOT EXISTS (SELECT 1 FROM roles WHERE "NormalizedName" = 'PUPIL');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VisibleToStudents",
                table: "resources");
        }
    }
}
