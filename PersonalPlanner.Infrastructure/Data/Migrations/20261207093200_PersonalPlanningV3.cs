using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PersonalPlanningV3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CarryOverFromId",
                table: "ScheduleItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FocusMinutes",
                table: "ScheduleItems",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ManualActualMinutes",
                table: "ScheduleItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProjectId",
                table: "ScheduleItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProjectTaskId",
                table: "ScheduleItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RoadmapProjectId",
                table: "AiDrafts",
                type: "int",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Goals_UserId_Id",
                table: "Goals",
                columns: new[] { "UserId", "Id" });

            migrationBuilder.CreateTable(
                name: "NotificationPreferences",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    LeadMinutes = table.Column<int>(type: "int", nullable: false),
                    QuietFrom = table.Column<TimeOnly>(type: "time", nullable: true),
                    QuietUntil = table.Column<TimeOnly>(type: "time", nullable: true),
                    Morning = table.Column<TimeOnly>(type: "time", nullable: false),
                    Evening = table.Column<TimeOnly>(type: "time", nullable: false),
                    Digest = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationPreferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_NotificationPreferences_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(140)", maxLength: 140, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Link = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PushCompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NextPushAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PushAttempts = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notifications_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OnboardingStates",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Step = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    AnswersJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Deferred = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingStates", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_OnboardingStates_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PersonalPreferences",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Wake = table.Column<TimeOnly>(type: "time", nullable: true),
                    Sleep = table.Column<TimeOnly>(type: "time", nullable: true),
                    DailyMinutes = table.Column<int>(type: "int", nullable: false),
                    WeeklyMinutes = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonalPreferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_PersonalPreferences_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Projects",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(140)", maxLength: 140, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: false),
                    Level = table.Column<string>(type: "nvarchar(140)", maxLength: 140, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    Start = table.Column<DateOnly>(type: "date", nullable: false),
                    Due = table.Column<DateOnly>(type: "date", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Projects", x => x.Id);
                    table.UniqueConstraint("AK_Projects_UserId_Id", x => new { x.UserId, x.Id });
                    table.CheckConstraint("CK_Project_Dates", "[Due] >= [Start]");
                    table.ForeignKey(
                        name: "FK_Projects_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Projects_Categories_UserId_CategoryId",
                        columns: x => new { x.UserId, x.CategoryId },
                        principalTable: "Categories",
                        principalColumns: new[] { "UserId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "PushSubscriptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Endpoint = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    EndpointHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    PublicKey = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    AuthSecret = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushSubscriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PushSubscriptions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GoalProjects",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    GoalId = table.Column<int>(type: "int", nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoalProjects", x => new { x.UserId, x.GoalId, x.ProjectId });
                    table.ForeignKey(
                        name: "FK_GoalProjects_Goals_UserId_GoalId",
                        columns: x => new { x.UserId, x.GoalId },
                        principalTable: "Goals",
                        principalColumns: new[] { "UserId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GoalProjects_Projects_UserId_ProjectId",
                        columns: x => new { x.UserId, x.ProjectId },
                        principalTable: "Projects",
                        principalColumns: new[] { "UserId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "ProjectMilestones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    Due = table.Column<DateOnly>(type: "date", nullable: false),
                    Completed = table.Column<bool>(type: "bit", nullable: false),
                    PersonalProjectId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMilestones", x => x.Id);
                    table.UniqueConstraint("AK_ProjectMilestones_ProjectId_Id", x => new { x.ProjectId, x.Id });
                    table.ForeignKey(
                        name: "FK_ProjectMilestones_Projects_PersonalProjectId",
                        column: x => x.PersonalProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TimeBudget",
                columns: table => new
                {
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    Minimum = table.Column<int>(type: "int", nullable: false),
                    Desired = table.Column<int>(type: "int", nullable: false),
                    Maximum = table.Column<int>(type: "int", nullable: false),
                    Weekly = table.Column<int>(type: "int", nullable: false),
                    Days = table.Column<int>(type: "int", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    CarryOver = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeBudget", x => x.ProjectId);
                    table.CheckConstraint("CK_TimeBudget_Minutes", "[Minimum] >= 0 AND [Minimum] <= [Desired] AND [Desired] <= [Maximum] AND [Maximum] <= 1440 AND [Weekly] BETWEEN 0 AND 10080 AND [Days] BETWEEN 1 AND 127");
                    table.ForeignKey(
                        name: "FK_TimeBudget_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WeeklyRoutines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    ProjectId = table.Column<int>(type: "int", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    Days = table.Column<int>(type: "int", nullable: false),
                    Begins = table.Column<TimeOnly>(type: "time", nullable: false),
                    Ends = table.Column<TimeOnly>(type: "time", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveThrough = table.Column<DateOnly>(type: "date", nullable: true),
                    Locked = table.Column<bool>(type: "bit", nullable: false),
                    ReminderMinutes = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyRoutines", x => x.Id);
                    table.CheckConstraint("CK_WeeklyRoutine_Window", "[Days] BETWEEN 1 AND 127 AND [Begins] <> [Ends] AND ([EffectiveThrough] IS NULL OR [EffectiveThrough] >= [EffectiveFrom])");
                    table.ForeignKey(
                        name: "FK_WeeklyRoutines_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WeeklyRoutines_Categories_UserId_CategoryId",
                        columns: x => new { x.UserId, x.CategoryId },
                        principalTable: "Categories",
                        principalColumns: new[] { "UserId", "Id" });
                    table.ForeignKey(
                        name: "FK_WeeklyRoutines_Projects_UserId_ProjectId",
                        columns: x => new { x.UserId, x.ProjectId },
                        principalTable: "Projects",
                        principalColumns: new[] { "UserId", "Id" });
                });

            migrationBuilder.CreateTable(
                name: "ProjectTasks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    MilestoneId = table.Column<int>(type: "int", nullable: true),
                    PrerequisiteId = table.Column<int>(type: "int", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    Minutes = table.Column<int>(type: "int", nullable: false),
                    Due = table.Column<DateOnly>(type: "date", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Completed = table.Column<bool>(type: "bit", nullable: false),
                    PersonalProjectId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectTasks", x => x.Id);
                    table.UniqueConstraint("AK_ProjectTasks_ProjectId_Id", x => new { x.ProjectId, x.Id });
                    table.CheckConstraint("CK_ProjectTask_Minutes", "[Minutes] BETWEEN 1 AND 1440");
                    table.ForeignKey(
                        name: "FK_ProjectTasks_ProjectMilestones_ProjectId_MilestoneId",
                        columns: x => new { x.ProjectId, x.MilestoneId },
                        principalTable: "ProjectMilestones",
                        principalColumns: new[] { "ProjectId", "Id" });
                    table.ForeignKey(
                        name: "FK_ProjectTasks_ProjectTasks_ProjectId_PrerequisiteId",
                        columns: x => new { x.ProjectId, x.PrerequisiteId },
                        principalTable: "ProjectTasks",
                        principalColumns: new[] { "ProjectId", "Id" });
                    table.ForeignKey(
                        name: "FK_ProjectTasks_Projects_PersonalProjectId",
                        column: x => x.PersonalProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TimeBudgetOverrides",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectId = table.Column<int>(type: "int", nullable: false),
                    CalendarDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Weekday = table.Column<int>(type: "int", nullable: true),
                    Minimum = table.Column<int>(type: "int", nullable: false),
                    Desired = table.Column<int>(type: "int", nullable: false),
                    Maximum = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimeBudgetOverrides", x => x.Id);
                    table.CheckConstraint("CK_TimeBudgetOverride_Scope", "(([CalendarDate] IS NOT NULL AND [Weekday] IS NULL) OR ([CalendarDate] IS NULL AND [Weekday] IS NOT NULL AND [Weekday] BETWEEN 0 AND 6)) AND [Minimum] >= 0 AND [Minimum] <= [Desired] AND [Desired] <= [Maximum] AND [Maximum] <= 1440");
                    table.ForeignKey(
                        name: "FK_TimeBudgetOverrides_TimeBudget_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "TimeBudget",
                        principalColumn: "ProjectId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoutineExceptions",
                columns: table => new
                {
                    WeeklyRoutineId = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Cancelled = table.Column<bool>(type: "bit", nullable: false),
                    StartsLocal = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndsLocal = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutineExceptions", x => new { x.WeeklyRoutineId, x.Date });
                    table.ForeignKey(
                        name: "FK_RoutineExceptions_WeeklyRoutines_WeeklyRoutineId",
                        column: x => x.WeeklyRoutineId,
                        principalTable: "WeeklyRoutines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProjectChecks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProjectTaskId = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(280)", maxLength: 280, nullable: false),
                    Done = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectChecks_ProjectTasks_ProjectTaskId",
                        column: x => x.ProjectTaskId,
                        principalTable: "ProjectTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleItems_ProjectId_ProjectTaskId",
                table: "ScheduleItems",
                columns: new[] { "ProjectId", "ProjectTaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleItems_UserId_CarryOverFromId",
                table: "ScheduleItems",
                columns: new[] { "UserId", "CarryOverFromId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleItems_UserId_ProjectId_StartsAt",
                table: "ScheduleItems",
                columns: new[] { "UserId", "ProjectId", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AiDrafts_UserId_RoadmapProjectId",
                table: "AiDrafts",
                columns: new[] { "UserId", "RoadmapProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_GoalProjects_UserId_ProjectId",
                table: "GoalProjects",
                columns: new[] { "UserId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PushCompletedAt_NextPushAt",
                table: "Notifications",
                columns: new[] { "PushCompletedAt", "NextPushAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_CreatedAt",
                table: "Notifications",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_EventKey",
                table: "Notifications",
                columns: new[] { "UserId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectChecks_ProjectTaskId",
                table: "ProjectChecks",
                column: "ProjectTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMilestones_PersonalProjectId",
                table: "ProjectMilestones",
                column: "PersonalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_UserId_CategoryId",
                table: "Projects",
                columns: new[] { "UserId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_Projects_UserId_Status_Due",
                table: "Projects",
                columns: new[] { "UserId", "Status", "Due" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTasks_PersonalProjectId",
                table: "ProjectTasks",
                column: "PersonalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTasks_ProjectId_MilestoneId",
                table: "ProjectTasks",
                columns: new[] { "ProjectId", "MilestoneId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTasks_ProjectId_PrerequisiteId",
                table: "ProjectTasks",
                columns: new[] { "ProjectId", "PrerequisiteId" });

            migrationBuilder.CreateIndex(
                name: "IX_PushSubscriptions_EndpointHash",
                table: "PushSubscriptions",
                column: "EndpointHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PushSubscriptions_UserId",
                table: "PushSubscriptions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_TimeBudgetOverrides_ProjectId_CalendarDate",
                table: "TimeBudgetOverrides",
                columns: new[] { "ProjectId", "CalendarDate" },
                unique: true,
                filter: "[CalendarDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TimeBudgetOverrides_ProjectId_Weekday",
                table: "TimeBudgetOverrides",
                columns: new[] { "ProjectId", "Weekday" },
                unique: true,
                filter: "[Weekday] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyRoutines_UserId_CategoryId",
                table: "WeeklyRoutines",
                columns: new[] { "UserId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyRoutines_UserId_EffectiveFrom",
                table: "WeeklyRoutines",
                columns: new[] { "UserId", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyRoutines_UserId_ProjectId",
                table: "WeeklyRoutines",
                columns: new[] { "UserId", "ProjectId" });

            migrationBuilder.AddForeignKey(
                name: "FK_AiDrafts_Projects_UserId_RoadmapProjectId",
                table: "AiDrafts",
                columns: new[] { "UserId", "RoadmapProjectId" },
                principalTable: "Projects",
                principalColumns: new[] { "UserId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_ScheduleItems_ProjectTasks_ProjectId_ProjectTaskId",
                table: "ScheduleItems",
                columns: new[] { "ProjectId", "ProjectTaskId" },
                principalTable: "ProjectTasks",
                principalColumns: new[] { "ProjectId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_ScheduleItems_Projects_UserId_ProjectId",
                table: "ScheduleItems",
                columns: new[] { "UserId", "ProjectId" },
                principalTable: "Projects",
                principalColumns: new[] { "UserId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_ScheduleItems_ScheduleItems_UserId_CarryOverFromId",
                table: "ScheduleItems",
                columns: new[] { "UserId", "CarryOverFromId" },
                principalTable: "ScheduleItems",
                principalColumns: new[] { "UserId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AiDrafts_Projects_UserId_RoadmapProjectId",
                table: "AiDrafts");

            migrationBuilder.DropForeignKey(
                name: "FK_ScheduleItems_ProjectTasks_ProjectId_ProjectTaskId",
                table: "ScheduleItems");

            migrationBuilder.DropForeignKey(
                name: "FK_ScheduleItems_Projects_UserId_ProjectId",
                table: "ScheduleItems");

            migrationBuilder.DropForeignKey(
                name: "FK_ScheduleItems_ScheduleItems_UserId_CarryOverFromId",
                table: "ScheduleItems");

            migrationBuilder.DropTable(
                name: "GoalProjects");

            migrationBuilder.DropTable(
                name: "NotificationPreferences");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropTable(
                name: "OnboardingStates");

            migrationBuilder.DropTable(
                name: "PersonalPreferences");

            migrationBuilder.DropTable(
                name: "ProjectChecks");

            migrationBuilder.DropTable(
                name: "PushSubscriptions");

            migrationBuilder.DropTable(
                name: "RoutineExceptions");

            migrationBuilder.DropTable(
                name: "TimeBudgetOverrides");

            migrationBuilder.DropTable(
                name: "ProjectTasks");

            migrationBuilder.DropTable(
                name: "WeeklyRoutines");

            migrationBuilder.DropTable(
                name: "TimeBudget");

            migrationBuilder.DropTable(
                name: "ProjectMilestones");

            migrationBuilder.DropTable(
                name: "Projects");

            migrationBuilder.DropIndex(
                name: "IX_ScheduleItems_ProjectId_ProjectTaskId",
                table: "ScheduleItems");

            migrationBuilder.DropIndex(
                name: "IX_ScheduleItems_UserId_CarryOverFromId",
                table: "ScheduleItems");

            migrationBuilder.DropIndex(
                name: "IX_ScheduleItems_UserId_ProjectId_StartsAt",
                table: "ScheduleItems");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Goals_UserId_Id",
                table: "Goals");

            migrationBuilder.DropIndex(
                name: "IX_AiDrafts_UserId_RoadmapProjectId",
                table: "AiDrafts");

            migrationBuilder.DropColumn(
                name: "CarryOverFromId",
                table: "ScheduleItems");

            migrationBuilder.DropColumn(
                name: "FocusMinutes",
                table: "ScheduleItems");

            migrationBuilder.DropColumn(
                name: "ManualActualMinutes",
                table: "ScheduleItems");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "ScheduleItems");

            migrationBuilder.DropColumn(
                name: "ProjectTaskId",
                table: "ScheduleItems");

            migrationBuilder.DropColumn(
                name: "RoadmapProjectId",
                table: "AiDrafts");
        }
    }
}
