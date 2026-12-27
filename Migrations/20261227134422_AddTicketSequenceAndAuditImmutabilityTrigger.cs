using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wacloud.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketSequenceAndAuditImmutabilityTrigger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateSequence<int>(
                name: "TicketNumberSequence",
                schema: "dbo",
                startValue: 100L);

            // Enforce AuditLogs immutability at the SQL Server engine level (blocks direct SQL UPDATE/DELETE).
            migrationBuilder.Sql(@"
CREATE OR ALTER TRIGGER dbo.TR_AuditLogs_PreventModification
ON dbo.AuditLogs
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    THROW 50001, 'AuditLogs is immutable. UPDATE and DELETE operations are prohibited.', 1;
END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS dbo.TR_AuditLogs_PreventModification;");

            migrationBuilder.DropSequence(
                name: "TicketNumberSequence",
                schema: "dbo");
        }
    }
}
