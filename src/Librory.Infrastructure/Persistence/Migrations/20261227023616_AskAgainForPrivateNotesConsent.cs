using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Librory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AskAgainForPrivateNotesConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // This is not a rename. Members made the earlier choice before the setting said that notes are sent to AI, so
            // everyone starts without consent.
            migrationBuilder.DropColumn(
                name: "UsePrivateNotesInFamilyRecommendations",
                schema: "librory",
                table: "recommendation_profiles");

            migrationBuilder.AddColumn<bool>(
                name: "SendPrivateNotesToAi",
                schema: "librory",
                table: "recommendation_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SendPrivateNotesToAi",
                schema: "librory",
                table: "recommendation_profiles");

            migrationBuilder.AddColumn<bool>(
                name: "UsePrivateNotesInFamilyRecommendations",
                schema: "librory",
                table: "recommendation_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
