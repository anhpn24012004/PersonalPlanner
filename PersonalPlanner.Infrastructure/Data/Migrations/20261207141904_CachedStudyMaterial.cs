using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CachedStudyMaterial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StudyScheduleId",
                table: "AiDrafts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AiDrafts_UserId_StudyScheduleId_CreatedAt",
                table: "AiDrafts",
                columns: new[] { "UserId", "StudyScheduleId", "CreatedAt" },
                filter: "[StudyScheduleId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AiDrafts_UserId_StudyScheduleId_CreatedAt",
                table: "AiDrafts");

            migrationBuilder.DropColumn(
                name: "StudyScheduleId",
                table: "AiDrafts");
        }
    }
}
