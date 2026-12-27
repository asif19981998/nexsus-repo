using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// Each internship batch sets its own monthly allowance. Existing batches and paid bills keep the amount that was in
    /// force for everyone, from the policy row.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261227210000_BatchMonthlyAllowance")]
    public partial class BatchMonthlyAllowance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyAllowance", table: "InternshipBatches", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 20000m);
            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyAllowance", table: "AllowanceBills", type: "decimal(18,2)", precision: 18, scale: 2, nullable: true);

            migrationBuilder.Sql("""
                UPDATE b SET MonthlyAllowance = p.MonthlyAllowance
                FROM InternshipBatches b CROSS JOIN (SELECT TOP 1 MonthlyAllowance FROM InternshipPolicy ORDER BY Id) p;
                """);
            migrationBuilder.Sql("""
                UPDATE a SET MonthlyAllowance = b.MonthlyAllowance
                FROM AllowanceBills a
                JOIN Internships i ON i.Id = a.InternshipId
                JOIN InternshipApplications app ON app.Id = i.ApplicationId
                JOIN InternshipBatches b ON b.Id = app.BatchId
                WHERE a.PaidAt IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MonthlyAllowance", table: "AllowanceBills");
            migrationBuilder.DropColumn(name: "MonthlyAllowance", table: "InternshipBatches");
        }
    }
}
