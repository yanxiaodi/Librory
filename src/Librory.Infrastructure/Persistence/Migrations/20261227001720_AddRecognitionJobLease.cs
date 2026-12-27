using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Librory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecognitionJobLease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AttemptCount",
                schema: "librory",
                table: "book_recognition_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LeaseExpiresAt",
                schema: "librory",
                table: "book_recognition_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseId",
                schema: "librory",
                table: "book_recognition_jobs",
                type: "uuid",
                nullable: true);

            // Jobs that were left running before leases existed are stuck. An expired lease lets them start again.
            migrationBuilder.Sql("""
                UPDATE librory.book_recognition_jobs SET "LeaseExpiresAt" = now() WHERE "Status" = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AttemptCount",
                schema: "librory",
                table: "book_recognition_jobs");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresAt",
                schema: "librory",
                table: "book_recognition_jobs");

            migrationBuilder.DropColumn(
                name: "LeaseId",
                schema: "librory",
                table: "book_recognition_jobs");
        }
    }
}
