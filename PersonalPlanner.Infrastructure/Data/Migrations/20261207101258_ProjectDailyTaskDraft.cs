using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProjectDailyTaskDraft : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ProjectDayMilestoneId",
                table: "AiDrafts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProjectDayMinutes",
                table: "AiDrafts",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProjectDayMilestoneId",
                table: "AiDrafts");

            migrationBuilder.DropColumn(
                name: "ProjectDayMinutes",
                table: "AiDrafts");
        }
    }
}
