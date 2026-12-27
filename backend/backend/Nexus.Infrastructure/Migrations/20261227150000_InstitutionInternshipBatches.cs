using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>An institution can open internship batches of its own. Existing batches stay the Commission's (null).</summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261227150000_InstitutionInternshipBatches")]
    public partial class InstitutionInternshipBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(name: "InstitutionId", table: "InternshipBatches", type: "bigint", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_InternshipBatches_InstitutionId", table: "InternshipBatches", column: "InstitutionId");
            migrationBuilder.AddForeignKey(
                name: "FK_InternshipBatches_Universities_InstitutionId",
                table: "InternshipBatches",
                column: "InstitutionId",
                principalTable: "Universities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_InternshipBatches_Universities_InstitutionId", table: "InternshipBatches");
            migrationBuilder.DropIndex(name: "IX_InternshipBatches_InstitutionId", table: "InternshipBatches");
            migrationBuilder.DropColumn(name: "InstitutionId", table: "InternshipBatches");
        }
    }
}
