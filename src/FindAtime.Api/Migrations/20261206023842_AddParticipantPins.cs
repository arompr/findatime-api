using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace findatime_api.Migrations;

/// <inheritdoc />
public partial class _20261206023842_AddParticipantPins : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "pin_failed_attempts",
            table: "participants",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<byte[]>(
            name: "pin_hash",
            table: "participants",
            type: "bytea",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "pin_locked_until",
            table: "participants",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "pin_lockout_count",
            table: "participants",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<byte[]>(
            name: "pin_salt",
            table: "participants",
            type: "bytea",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "participant_guests",
            columns: table => new
            {
                participant_id = table.Column<Guid>(type: "uuid", nullable: false),
                guest_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_participant_guests", x => new { x.participant_id, x.guest_id });
                table.ForeignKey(
                    name: "FK_participant_guests_events_event_id",
                    column: x => x.event_id,
                    principalTable: "events",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_participant_guests_participants_participant_id",
                    column: x => x.participant_id,
                    principalTable: "participants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_participant_guests_event_id_guest_id",
            table: "participant_guests",
            columns: new[] { "event_id", "guest_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_participant_guests_guest_id",
            table: "participant_guests",
            column: "guest_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "participant_guests");

        migrationBuilder.DropColumn(
            name: "pin_failed_attempts",
            table: "participants");

        migrationBuilder.DropColumn(
            name: "pin_hash",
            table: "participants");

        migrationBuilder.DropColumn(
            name: "pin_locked_until",
            table: "participants");

        migrationBuilder.DropColumn(
            name: "pin_lockout_count",
            table: "participants");

        migrationBuilder.DropColumn(
            name: "pin_salt",
            table: "participants");
    }
}
