using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Librory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ResetPrivateNotesConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Members gave this consent before the setting said that notes are sent to AI, so ask them again.
            migrationBuilder.Sql("""
                UPDATE librory.recommendation_profiles
                SET "UsePrivateNotesInFamilyRecommendations" = FALSE
                WHERE "UsePrivateNotesInFamilyRecommendations";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The earlier choices are not kept, and they must not be restored without asking.
        }
    }
}
