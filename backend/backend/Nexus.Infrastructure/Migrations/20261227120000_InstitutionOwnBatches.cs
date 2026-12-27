using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>An institution can open Soft Skill batches of its own. Existing batches stay the Commission's (null).</summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261227120000_InstitutionOwnBatches")]
    public partial class InstitutionOwnBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(name: "InstitutionId", table: "SoftSkillBatches", type: "bigint", nullable: true);
            migrationBuilder.CreateIndex(name: "IX_SoftSkillBatches_InstitutionId", table: "SoftSkillBatches", column: "InstitutionId");
            migrationBuilder.AddForeignKey(
                name: "FK_SoftSkillBatches_Universities_InstitutionId",
                table: "SoftSkillBatches",
                column: "InstitutionId",
                principalTable: "Universities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_SoftSkillBatches_Universities_InstitutionId", table: "SoftSkillBatches");
            migrationBuilder.DropIndex(name: "IX_SoftSkillBatches_InstitutionId", table: "SoftSkillBatches");
            migrationBuilder.DropColumn(name: "InstitutionId", table: "SoftSkillBatches");
        }
    }
}
