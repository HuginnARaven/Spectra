using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Spectra.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUrlDailyStatisticsAndUrlDailyMetric : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UrlDailyStatistics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    TotalVisits = table.Column<int>(type: "integer", nullable: false),
                    UrlId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UrlDailyStatistics", x => x.Id);
                    table.CheckConstraint("CK_UrlDailyStatistics_TotalVisits_Min", "\"TotalVisits\" >= 0");
                    table.ForeignKey(
                        name: "FK_UrlDailyStatistics_Urls_UrlId",
                        column: x => x.UrlId,
                        principalTable: "Urls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UrlDailyMetrics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Dimension = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Value = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    VisitsCount = table.Column<int>(type: "integer", nullable: false),
                    UrlDailyStatisticsId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UrlDailyMetrics", x => x.Id);
                    table.CheckConstraint("CK_UrlDailyMetrics_VisitsCount_Min", "\"VisitsCount\" >= 0");
                    table.ForeignKey(
                        name: "FK_UrlDailyMetrics_UrlDailyStatistics_UrlDailyStatisticsId",
                        column: x => x.UrlDailyStatisticsId,
                        principalTable: "UrlDailyStatistics",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UrlDailyMetrics_UrlDailyStatisticsId_Dimension_Value",
                table: "UrlDailyMetrics",
                columns: new[] { "UrlDailyStatisticsId", "Dimension", "Value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UrlDailyStatistics_UrlId_Date",
                table: "UrlDailyStatistics",
                columns: new[] { "UrlId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UrlDailyMetrics");

            migrationBuilder.DropTable(
                name: "UrlDailyStatistics");
        }
    }
}
