using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class StudyAttachmentsAndCategoryPresets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Attachments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ScheduleItemId = table.Column<int>(type: "int", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attachments", x => x.Id);
                    table.CheckConstraint("CK_Attachments_Size", "DATALENGTH([Content]) BETWEEN 1 AND 2097152");
                    table.ForeignKey(
                        name: "FK_Attachments_ScheduleItems_ScheduleItemId",
                        column: x => x.ScheduleItemId,
                        principalTable: "ScheduleItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CategoryPresets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Color = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Icon = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoryPresets", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "CategoryPresets",
                columns: new[] { "Id", "Color", "Icon", "Kind", "Name" },
                values: new object[,]
                {
                    { 1, "#4385E0", "A", 0, "IELTS" },
                    { 2, "#24A68A", "S", 0, "SQL" },
                    { 3, "#9870CE", "N", 0, ".NET" },
                    { 4, "#E6A34B", "O", 0, "OOP" },
                    { 5, "#A0A0A0", "•", 4, "Sinh hoạt" },
                    { 6, "#0EA5E9", "W", 1, "Làm việc" },
                    { 7, "#64779F", "○", 2, "Nghỉ ngơi" },
                    { 8, "#695EB8", "☾", 3, "Ngủ" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attachments_ScheduleItemId",
                table: "Attachments",
                column: "ScheduleItemId");

            migrationBuilder.CreateIndex(
                name: "IX_CategoryPresets_Name",
                table: "CategoryPresets",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attachments");

            migrationBuilder.DropTable(
                name: "CategoryPresets");
        }
    }
}
