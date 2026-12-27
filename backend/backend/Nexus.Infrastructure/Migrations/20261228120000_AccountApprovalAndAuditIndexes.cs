using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// New Admin and Institution accounts wait for a second person; existing ones count as approved. The two indexes let an
    /// institution's head read its part of the audit log without scanning all of it.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261228120000_AccountApprovalAndAuditIndexes")]
    public partial class AccountApprovalAndAuditIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "AwaitingApproval", table: "Users", type: "bit", nullable: false, defaultValue: false);
            migrationBuilder.CreateIndex(name: "IX_AuditLogs_ActorId", table: "AuditLogs", column: "ActorId");
            migrationBuilder.CreateIndex(name: "IX_AuditLogs_EntityType_EntityId", table: "AuditLogs", columns: ["EntityType", "EntityId"]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_AuditLogs_EntityType_EntityId", table: "AuditLogs");
            migrationBuilder.DropIndex(name: "IX_AuditLogs_ActorId", table: "AuditLogs");
            // An account waiting for approval stays inactive and without a password, so it does not start working.
            migrationBuilder.DropColumn(name: "AwaitingApproval", table: "Users");
        }
    }
}
