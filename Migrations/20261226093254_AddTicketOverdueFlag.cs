using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wacloud.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketOverdueFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsOverdue",
                table: "Tickets",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_IsOverdue",
                table: "Tickets",
                column: "IsOverdue");

            migrationBuilder.Sql(
                "UPDATE Tickets SET IsOverdue = 1 WHERE IsResponseOverdue = 1 OR IsResolutionOverdue = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tickets_IsOverdue",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "IsOverdue",
                table: "Tickets");
        }
    }
}
