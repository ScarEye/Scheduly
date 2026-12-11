using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Scheduly.Appointment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class _202612110130_appointments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "appointment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    customer_phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    visit_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    visit_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    blocked_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    blocked_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    catalog_duration_minutes = table.Column<int>(type: "integer", nullable: true),
                    minimum_minutes = table.Column<int>(type: "integer", nullable: true),
                    maximum_minutes = table.Column<int>(type: "integer", nullable: true),
                    step_minutes = table.Column<int>(type: "integer", nullable: true),
                    buffer_before_minutes = table.Column<int>(type: "integer", nullable: false),
                    buffer_after_minutes = table.Column<int>(type: "integer", nullable: false),
                    price_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    amount_minor = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    cancel_cutoff_hours = table.Column<int>(type: "integer", nullable: false),
                    reschedule_cutoff_hours = table.Column<int>(type: "integer", nullable: false),
                    minimum_notice_minutes = table.Column<int>(type: "integer", nullable: false),
                    maximum_advance_days = table.Column<int>(type: "integer", nullable: false),
                    slot_grid_minutes = table.Column<int>(type: "integer", nullable: false),
                    time_zone_id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    override_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    override_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    token_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    blocked_range = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false, computedColumnSql: "tstzrange(blocked_start, blocked_end, '[)')", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_appointment", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "appointment_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    visit_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    visit_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    previous_visit_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    previous_visit_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_appointment_history", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_key",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    response_json = table.Column<string>(type: "text", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_idempotency_key", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_appointment_business_id_employee_id_visit_start",
                table: "appointment",
                columns: new[] { "business_id", "employee_id", "visit_start" });

            migrationBuilder.CreateIndex(
                name: "IX_appointment_token_hash",
                table: "appointment",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_appointment_history_appointment_id",
                table: "appointment_history",
                column: "appointment_id");

            migrationBuilder.CreateIndex(
                name: "IX_idempotency_key_business_id_idempotency_key",
                table: "idempotency_key",
                columns: new[] { "business_id", "idempotency_key" },
                unique: true);

            migrationBuilder.Sql(
                """
                CREATE EXTENSION IF NOT EXISTS btree_gist;

                ALTER TABLE appointment
                  ADD CONSTRAINT appointment_no_employee_overlap
                  EXCLUDE USING gist (
                    business_id WITH =,
                    employee_id WITH =,
                    blocked_range WITH &&
                  )
                  WHERE (status <> 'cancelled');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "appointment");

            migrationBuilder.DropTable(
                name: "appointment_history");

            migrationBuilder.DropTable(
                name: "idempotency_key");
        }
    }
}
