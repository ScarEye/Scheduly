using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduly.Availability.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Projection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "block_stream",
                columns: table => new
                {
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_block_stream", x => new { x.business_id, x.employee_id });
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

            migrationBuilder.CreateTable(
                name: "projected_block",
                columns: table => new
                {
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blocked_start = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    blocked_end = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projected_block", x => x.appointment_id);
                });

            migrationBuilder.CreateTable(
                name: "projected_business",
                columns: table => new
                {
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    time_zone_id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    accepts_bookings = table.Column<bool>(type: "boolean", nullable: false),
                    minimum_notice_minutes = table.Column<int>(type: "integer", nullable: false),
                    maximum_advance_days = table.Column<int>(type: "integer", nullable: false),
                    slot_grid_minutes = table.Column<int>(type: "integer", nullable: false),
                    hours_json = table.Column<string>(type: "jsonb", nullable: false),
                    hours_known = table.Column<bool>(type: "boolean", nullable: false),
                    policy_known = table.Column<bool>(type: "boolean", nullable: false),
                    hours_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    policy_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    status_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projected_business", x => x.business_id);
                });

            migrationBuilder.CreateTable(
                name: "projected_employee",
                columns: table => new
                {
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    weekly_hours_json = table.Column<string>(type: "jsonb", nullable: false),
                    breaks_json = table.Column<string>(type: "jsonb", nullable: false),
                    holidays_json = table.Column<string>(type: "jsonb", nullable: false),
                    time_off_json = table.Column<string>(type: "jsonb", nullable: false),
                    schedule_known = table.Column<bool>(type: "boolean", nullable: false),
                    schedule_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    active_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projected_employee", x => x.employee_id);
                });

            migrationBuilder.CreateTable(
                name: "projected_service",
                columns: table => new
                {
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    flexible = table.Column<bool>(type: "boolean", nullable: false),
                    fixed_minutes = table.Column<int>(type: "integer", nullable: true),
                    minimum_minutes = table.Column<int>(type: "integer", nullable: true),
                    maximum_minutes = table.Column<int>(type: "integer", nullable: true),
                    step_minutes = table.Column<int>(type: "integer", nullable: true),
                    buffer_before_minutes = table.Column<int>(type: "integer", nullable: false),
                    buffer_after_minutes = table.Column<int>(type: "integer", nullable: false),
                    employee_ids_json = table.Column<string>(type: "jsonb", nullable: false),
                    timing_known = table.Column<bool>(type: "boolean", nullable: false),
                    timing_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    assignments_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projected_service", x => x.service_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_projected_block_business_id_employee_id",
                table: "projected_block",
                columns: new[] { "business_id", "employee_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "block_stream");

            migrationBuilder.DropTable(
                name: "inbox_message");

            migrationBuilder.DropTable(
                name: "projected_block");

            migrationBuilder.DropTable(
                name: "projected_business");

            migrationBuilder.DropTable(
                name: "projected_employee");

            migrationBuilder.DropTable(
                name: "projected_service");
        }
    }
}
