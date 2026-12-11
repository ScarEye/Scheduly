using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduly.Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class _202612111432_delivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "delivery",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    destination_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    destination_redacted = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    due_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    lead_minutes = table.Column<int>(type: "integer", nullable: true),
                    sensitive_body = table.Column<string>(type: "text", nullable: true, comment: "Rendered message for SMTP retry. May contain a guest management token. Do not log this column. Cleared after the delivery is sent or dead-lettered."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_message",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbox_message", x => x.event_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_delivery_appointment_id_lead_minutes",
                table: "delivery",
                columns: new[] { "appointment_id", "lead_minutes" },
                unique: true,
                filter: "template_key = 'guest-reminder' AND status = 'pending'");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_event_id_template_key",
                table: "delivery",
                columns: new[] { "event_id", "template_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_delivery_status_due_at",
                table: "delivery",
                columns: new[] { "status", "due_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "delivery");

            migrationBuilder.DropTable(
                name: "inbox_message");
        }
    }
}
