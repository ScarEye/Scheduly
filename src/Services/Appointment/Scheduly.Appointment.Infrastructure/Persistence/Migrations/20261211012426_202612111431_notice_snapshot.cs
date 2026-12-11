using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduly.Appointment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class _202612111431_notice_snapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "business_contact_email",
                table: "appointment",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "business_name",
                table: "appointment",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "reminder_lead_minutes",
                table: "appointment",
                type: "integer",
                nullable: false,
                defaultValue: 1440);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "business_contact_email",
                table: "appointment");

            migrationBuilder.DropColumn(
                name: "business_name",
                table: "appointment");

            migrationBuilder.DropColumn(
                name: "reminder_lead_minutes",
                table: "appointment");
        }
    }
}
