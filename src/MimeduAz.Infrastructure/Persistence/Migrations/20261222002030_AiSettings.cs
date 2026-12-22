using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MimeduAz.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    CardsPerMonth = table.Column<int>(type: "integer", nullable: true),
                    OpenGradeTotal = table.Column<int>(type: "integer", nullable: true),
                    SolveTotal = table.Column<int>(type: "integer", nullable: true),
                    KeyExtractPerMonth = table.Column<int>(type: "integer", nullable: true),
                    CriteriaPerMonth = table.Column<int>(type: "integer", nullable: true),
                    StandardsPerMonth = table.Column<int>(type: "integer", nullable: true),
                    GlobalDailyRequests = table.Column<int>(type: "integer", nullable: true),
                    MonthlyBudgetUsd = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    BudgetWarnedMonth = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BudgetStoppedMonth = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_settings", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "ai_settings",
                columns: new[] { "Id", "BudgetStoppedMonth", "BudgetWarnedMonth", "CardsPerMonth", "CriteriaPerMonth", "GlobalDailyRequests", "KeyExtractPerMonth", "MonthlyBudgetUsd", "OpenGradeTotal", "SolveTotal", "StandardsPerMonth", "UpdatedAt" },
                values: new object[] { 1, null, null, null, null, null, null, null, null, null, null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_settings");
        }
    }
}
