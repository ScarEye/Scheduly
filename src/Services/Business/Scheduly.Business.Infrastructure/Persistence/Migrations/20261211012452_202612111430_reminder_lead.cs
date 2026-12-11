using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduly.Business.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class _202612111430_reminder_lead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "reminder_lead_minutes",
                table: "businesses",
                type: "integer",
                nullable: false,
                defaultValue: 1440);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "reminder_lead_minutes",
                table: "businesses");
        }
    }
}
