using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>Each Soft Skill batch sets its own monthly stipend. Existing batches keep the policy's amount, in force for everyone until now.</summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261227220000_SoftSkillBatchStipend")]
    public partial class SoftSkillBatchStipend : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyStipend", table: "SoftSkillBatches", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 5000m);

            migrationBuilder.Sql("""
                UPDATE b SET MonthlyStipend = p.MonthlyStipend
                FROM SoftSkillBatches b CROSS JOIN (SELECT TOP 1 MonthlyStipend FROM SoftSkillPolicy ORDER BY Id) p;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MonthlyStipend", table: "SoftSkillBatches");
        }
    }
}
