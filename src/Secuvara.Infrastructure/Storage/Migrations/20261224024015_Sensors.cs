using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Secuvara.Infrastructure.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Sensors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Host",
                table: "Incidents",
                newName: "Hosts");

            migrationBuilder.AddColumn<string>(
                name: "ReachedHosts",
                table: "Incidents",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            // Until now there was one machine. The stage "access" and the outcome "likely succeeded"
            // are the first ones that are more than an attempt.
            migrationBuilder.Sql("UPDATE \"Incidents\" SET \"Hosts\" = json_array(\"Hosts\")");
            migrationBuilder.Sql("UPDATE \"Incidents\" SET \"ReachedHosts\" = \"Hosts\" WHERE \"Stage\" >= 3 OR \"Outcome\" >= 2");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Positions",
                table: "Positions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_NetworkDevices",
                table: "NetworkDevices");

            migrationBuilder.DropPrimaryKey(
                name: "PK_GatewayApprovals",
                table: "GatewayApprovals");

            migrationBuilder.DropIndex(
                name: "IX_Events_Source_SourceRef",
                table: "Events");

            migrationBuilder.AddColumn<long>(
                name: "SensorId",
                table: "Positions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SensorId",
                table: "NetworkDevices",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SensorId",
                table: "GatewayApprovals",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SensorId",
                table: "Events",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "SensorId",
                table: "Alerts",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddPrimaryKey(
                name: "PK_Positions",
                table: "Positions",
                columns: new[] { "SensorId", "Source" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_NetworkDevices",
                table: "NetworkDevices",
                columns: new[] { "SensorId", "Interface", "Address" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_GatewayApprovals",
                table: "GatewayApprovals",
                columns: new[] { "SensorId", "Address", "Mac" });

            migrationBuilder.CreateTable(
                name: "Sensors",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Fingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    JoinedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sensors", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Events_SensorId_OccurredAtUtc",
                table: "Events",
                columns: new[] { "SensorId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_SensorId_Source_SourceRef",
                table: "Events",
                columns: new[] { "SensorId", "Source", "SourceRef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sensors_Fingerprint",
                table: "Sensors",
                column: "Fingerprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sensors_Name",
                table: "Sensors",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Sensors");

            migrationBuilder.DropPrimaryKey(
                name: "PK_Positions",
                table: "Positions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_NetworkDevices",
                table: "NetworkDevices");

            migrationBuilder.DropPrimaryKey(
                name: "PK_GatewayApprovals",
                table: "GatewayApprovals");

            migrationBuilder.DropIndex(
                name: "IX_Events_SensorId_OccurredAtUtc",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_Events_SensorId_Source_SourceRef",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "SensorId",
                table: "Positions");

            migrationBuilder.DropColumn(
                name: "SensorId",
                table: "NetworkDevices");

            migrationBuilder.DropColumn(
                name: "ReachedHosts",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "SensorId",
                table: "GatewayApprovals");

            migrationBuilder.DropColumn(
                name: "SensorId",
                table: "Events");

            migrationBuilder.DropColumn(
                name: "SensorId",
                table: "Alerts");

            migrationBuilder.Sql("UPDATE \"Incidents\" SET \"Hosts\" = json_extract(\"Hosts\", '$[0]')");

            migrationBuilder.RenameColumn(
                name: "Hosts",
                table: "Incidents",
                newName: "Host");

            migrationBuilder.AddPrimaryKey(
                name: "PK_Positions",
                table: "Positions",
                column: "Source");

            migrationBuilder.AddPrimaryKey(
                name: "PK_NetworkDevices",
                table: "NetworkDevices",
                columns: new[] { "Interface", "Address" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_GatewayApprovals",
                table: "GatewayApprovals",
                columns: new[] { "Address", "Mac" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_Source_SourceRef",
                table: "Events",
                columns: new[] { "Source", "SourceRef" },
                unique: true);
        }
    }
}
