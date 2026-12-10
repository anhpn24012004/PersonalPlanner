using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class LinkProjectRoadmap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                EXEC(N'
                    IF EXISTS (SELECT 1 FROM [ProjectMilestones] WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL)
                        OR EXISTS (SELECT 1 FROM [ProjectTasks] WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL)
                    BEGIN
                        ALTER TABLE [ProjectTasks] DROP CONSTRAINT [FK_ProjectTasks_ProjectMilestones_ProjectId_MilestoneId],
                            [FK_ProjectTasks_ProjectTasks_ProjectId_PrerequisiteId];
                        UPDATE [ProjectMilestones] SET [ProjectId] = [PersonalProjectId]
                            WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL;
                        UPDATE [ProjectTasks] SET [ProjectId] = [PersonalProjectId]
                            WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL;
                        ALTER TABLE [ProjectTasks] WITH CHECK ADD CONSTRAINT [FK_ProjectTasks_ProjectMilestones_ProjectId_MilestoneId]
                            FOREIGN KEY ([ProjectId], [MilestoneId]) REFERENCES [ProjectMilestones] ([ProjectId], [Id]);
                        ALTER TABLE [ProjectTasks] WITH CHECK ADD CONSTRAINT [FK_ProjectTasks_ProjectTasks_ProjectId_PrerequisiteId]
                            FOREIGN KEY ([ProjectId], [PrerequisiteId]) REFERENCES [ProjectTasks] ([ProjectId], [Id]);
                    END;
                ');
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectMilestones_Projects_PersonalProjectId",
                table: "ProjectMilestones");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectTasks_Projects_PersonalProjectId",
                table: "ProjectTasks");

            migrationBuilder.DropIndex(
                name: "IX_ProjectTasks_PersonalProjectId",
                table: "ProjectTasks");

            migrationBuilder.DropIndex(
                name: "IX_ProjectMilestones_PersonalProjectId",
                table: "ProjectMilestones");

            migrationBuilder.DropColumn(
                name: "PersonalProjectId",
                table: "ProjectTasks");

            migrationBuilder.DropColumn(
                name: "PersonalProjectId",
                table: "ProjectMilestones");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectMilestones_Projects_ProjectId",
                table: "ProjectMilestones",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectTasks_Projects_ProjectId",
                table: "ProjectTasks",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProjectMilestones_Projects_ProjectId",
                table: "ProjectMilestones");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectTasks_Projects_ProjectId",
                table: "ProjectTasks");

            migrationBuilder.AddColumn<int>(
                name: "PersonalProjectId",
                table: "ProjectTasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PersonalProjectId",
                table: "ProjectMilestones",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                EXEC(N'UPDATE [ProjectMilestones] SET [PersonalProjectId] = [ProjectId];
                    UPDATE [ProjectTasks] SET [PersonalProjectId] = [ProjectId];');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTasks_PersonalProjectId",
                table: "ProjectTasks",
                column: "PersonalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMilestones_PersonalProjectId",
                table: "ProjectMilestones",
                column: "PersonalProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectMilestones_Projects_PersonalProjectId",
                table: "ProjectMilestones",
                column: "PersonalProjectId",
                principalTable: "Projects",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectTasks_Projects_PersonalProjectId",
                table: "ProjectTasks",
                column: "PersonalProjectId",
                principalTable: "Projects",
                principalColumn: "Id");
        }
    }
}
