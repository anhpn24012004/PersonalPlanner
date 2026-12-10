using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ScheduleTaskAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TaskAssignmentsJson",
                table: "AiDrafts",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ScheduleTasks",
                columns: table => new
                {
                    ScheduleItemId = table.Column<int>(type: "int", nullable: false),
                    ProjectTaskId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    PlannedMinutes = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleTasks", x => new { x.ScheduleItemId, x.ProjectTaskId });
                    table.CheckConstraint("CK_ScheduleTask_Minutes", "[PlannedMinutes] BETWEEN 1 AND 44640");
                    table.ForeignKey(
                        name: "FK_ScheduleTasks_ProjectTasks_ProjectId_ProjectTaskId",
                        columns: x => new { x.ProjectId, x.ProjectTaskId },
                        principalTable: "ProjectTasks",
                        principalColumns: new[] { "ProjectId", "Id" });
                    table.ForeignKey(
                        name: "FK_ScheduleTasks_Projects_UserId_ProjectId",
                        columns: x => new { x.UserId, x.ProjectId },
                        principalTable: "Projects",
                        principalColumns: new[] { "UserId", "Id" });
                    table.ForeignKey(
                        name: "FK_ScheduleTasks_ScheduleItems_UserId_ScheduleItemId",
                        columns: x => new { x.UserId, x.ScheduleItemId },
                        principalTable: "ScheduleItems",
                        principalColumns: new[] { "UserId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleTasks_ProjectId_ProjectTaskId",
                table: "ScheduleTasks",
                columns: new[] { "ProjectId", "ProjectTaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleTasks_ScheduleItemId_SortOrder",
                table: "ScheduleTasks",
                columns: new[] { "ScheduleItemId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleTasks_UserId_ProjectId",
                table: "ScheduleTasks",
                columns: new[] { "UserId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleTasks_UserId_ScheduleItemId",
                table: "ScheduleTasks",
                columns: new[] { "UserId", "ScheduleItemId" });

            migrationBuilder.Sql("""
                INSERT INTO dbo.ScheduleTasks (ScheduleItemId, ProjectTaskId, UserId, ProjectId, PlannedMinutes, SortOrder)
                SELECT s.Id, t.Id, s.UserId, p.Id,
                    CASE WHEN span.Minutes < 1 THEN 1 WHEN span.Minutes > 44640 THEN 44640 ELSE span.Minutes END, 0
                FROM dbo.ScheduleItems s
                INNER JOIN dbo.Projects p ON p.Id = s.ProjectId AND p.UserId = s.UserId
                INNER JOIN dbo.ProjectTasks t ON t.Id = s.ProjectTaskId AND t.ProjectId = p.Id
                CROSS APPLY (SELECT DATEDIFF_BIG(second, s.StartsAt, s.EndsAt) / 60 AS Minutes) span;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ScheduleTasks");

            migrationBuilder.DropColumn(
                name: "TaskAssignmentsJson",
                table: "AiDrafts");
        }
    }
}
