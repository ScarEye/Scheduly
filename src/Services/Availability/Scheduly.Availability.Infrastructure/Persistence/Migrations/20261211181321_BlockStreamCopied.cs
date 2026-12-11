using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduly.Availability.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BlockStreamCopied : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "copied",
                table: "block_stream",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "copied",
                table: "block_stream");
        }
    }
}
