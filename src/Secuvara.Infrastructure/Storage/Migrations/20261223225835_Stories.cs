using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Secuvara.Infrastructure.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Stories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Incidents_GroupKey_LastSeenAtUtc",
                table: "Incidents");

            migrationBuilder.RenameColumn(
                name: "GroupKey",
                table: "Incidents",
                newName: "Links");

            migrationBuilder.AddColumn<string>(
                name: "File",
                table: "Events",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Links",
                table: "Alerts",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            // Until now a single key connected the alerts of an incident.
            migrationBuilder.Sql("""UPDATE "Incidents" SET "Links" = json_array("Links")""");
            migrationBuilder.Sql("""UPDATE "Alerts" SET "Links" = json_array("GroupKey")""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "File",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "Links",
                table: "Alerts");

            migrationBuilder.Sql("""UPDATE "Incidents" SET "Links" = json_extract("Links", '$[0]')""");

            migrationBuilder.RenameColumn(
                name: "Links",
                table: "Incidents",
                newName: "GroupKey");

            migrationBuilder.CreateIndex(
                name: "IX_Incidents_GroupKey_LastSeenAtUtc",
                table: "Incidents",
                columns: new[] { "GroupKey", "LastSeenAtUtc" });
        }
    }
}
