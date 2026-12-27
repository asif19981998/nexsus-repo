using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// Payments take two accounts: one approves, another pays. Rows already paid stay paid without an approval; the rest
    /// wait for one. Every institution account gets a duty; existing ones become head of office, so nobody loses access.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261228090000_TwoStepPaymentsAndInstitutionDuties")]
    public partial class TwoStepPaymentsAndInstitutionDuties : Migration
    {
        private static readonly string[] PaymentTables = ["AllowanceBills", "SoftSkillStipends", "SoftSkillHonoraria"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in PaymentTables)
            {
                migrationBuilder.AddColumn<DateTime>(name: "ApprovedAt", table: table, type: "datetime2", nullable: true);
                migrationBuilder.AddColumn<long>(name: "ApprovedById", table: table, type: "bigint", nullable: true);
                migrationBuilder.AddColumn<string>(name: "ApprovedByName", table: table, type: "nvarchar(150)", maxLength: 150, nullable: true);
                migrationBuilder.AddColumn<int>(name: "ApprovedAmount", table: table, type: "int", nullable: true);
            }
            migrationBuilder.AlterColumn<DateTime>(
                name: "PaidAt", table: "SoftSkillHonoraria", type: "datetime2", nullable: true, oldClrType: typeof(DateTime), oldType: "datetime2");

            migrationBuilder.AddColumn<int>(name: "InstitutionDuty", table: "Users", type: "int", nullable: true);
            // 1 = Head. In EXEC, because the column does not exist yet when a whole script is compiled.
            migrationBuilder.Sql("EXEC('UPDATE Users SET InstitutionDuty = 1 WHERE InstitutionId IS NOT NULL')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Approved but unpaid honoraria have no place in the old table, where every row is a payment.
            migrationBuilder.Sql("DELETE FROM SoftSkillHonoraria WHERE PaidAt IS NULL");
            migrationBuilder.AlterColumn<DateTime>(
                name: "PaidAt", table: "SoftSkillHonoraria", type: "datetime2", nullable: false, oldClrType: typeof(DateTime), oldType: "datetime2", oldNullable: true);
            foreach (var table in PaymentTables)
                foreach (var column in new[] { "ApprovedAt", "ApprovedById", "ApprovedByName", "ApprovedAmount" })
                    migrationBuilder.DropColumn(name: column, table: table);
            migrationBuilder.DropColumn(name: "InstitutionDuty", table: "Users");
        }
    }
}
