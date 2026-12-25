using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Secuvara.Infrastructure.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Assignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Assignee",
                table: "Incidents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Assignee",
                table: "IncidentActivities",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Assignee",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "Assignee",
                table: "IncidentActivities");
        }
    }
}
