using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Librory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecommendationJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RecommendationScore",
                schema: "librory",
                table: "scan_candidates");

            migrationBuilder.CreateTable(
                name: "recommendation_jobs",
                schema: "librory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScanSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResultJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recommendation_jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_recommendation_jobs_scan_sessions_ScanSessionId",
                        column: x => x.ScanSessionId,
                        principalSchema: "librory",
                        principalTable: "scan_sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_recommendation_jobs_ScanSessionId",
                schema: "librory",
                table: "recommendation_jobs",
                column: "ScanSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_recommendation_jobs_Status_UpdatedAt",
                schema: "librory",
                table: "recommendation_jobs",
                columns: new[] { "Status", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recommendation_jobs",
                schema: "librory");

            migrationBuilder.AddColumn<decimal>(
                name: "RecommendationScore",
                schema: "librory",
                table: "scan_candidates",
                type: "numeric(5,4)",
                precision: 5,
                scale: 4,
                nullable: true);
        }
    }
}
