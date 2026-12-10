using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalPlanner.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiRoutingPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AiRoutingJson",
                table: "SystemOptions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaidAiAttempts",
                table: "SystemOptions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PaidAiUsageDay",
                table: "SystemOptions",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiRoutingJson",
                table: "SystemOptions");

            migrationBuilder.DropColumn(
                name: "PaidAiAttempts",
                table: "SystemOptions");

            migrationBuilder.DropColumn(
                name: "PaidAiUsageDay",
                table: "SystemOptions");
        }
    }
}
