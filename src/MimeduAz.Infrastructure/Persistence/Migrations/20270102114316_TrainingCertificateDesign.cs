using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrainingCertificateDesign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CertificateText",
                table: "trainings",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "certificate_seals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Stamp = table.Column<byte[]>(type: "bytea", nullable: true),
                    Signature = table.Column<byte[]>(type: "bytea", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_certificate_seals", x => x.Id);
                });

            // 5–9 yanvar 2027 təliminin istifadəçi təsdiqlədiyi mətni (admin paneldən dəyişir).
            migrationBuilder.Sql(
                """
                UPDATE trainings SET "CertificateText" =
                '«Müasir müəllim: Süni intellekt baza təlimi»ndə iştirak edərək' || chr(10) ||
                'süni intellekt alətləri ilə icmal, test və tədris resursları hazırlamaq' || chr(10) ||
                'bacarıqlarına yiyələndiyinə və yekun imtahandan uğurla keçdiyinə görə'
                WHERE "Id" = 'e0569d19-5783-46d4-b329-cd3b425bf626' AND "CertificateText" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "certificate_seals");

            migrationBuilder.DropColumn(
                name: "CertificateText",
                table: "trainings");
        }
    }
}
