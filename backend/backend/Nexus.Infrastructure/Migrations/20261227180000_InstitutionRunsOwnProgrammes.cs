using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// The Institution role gets the Commission's internship and Soft Skill permissions, which the services limit to the
    /// institution's own batches. The seeder gives an existing role only codes that are new to the catalogue, and these are
    /// not; a new database has no roles yet and gets the same list from the seeder.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261227180000_InstitutionRunsOwnProgrammes")]
    public partial class InstitutionRunsOwnProgrammes : Migration
    {
        private const string Codes = """
            'internship.overview.view',
            'internship.batch.view',
            'internship.batch.manage',
            'internship.application.view',
            'internship.application.screen',
            'internship.application.exam',
            'internship.application.select',
            'internship.intern.place',
            'internship.intern.view_all',
            'internship.intern.transfer',
            'internship.attendance.manage',
            'internship.report.review',
            'internship.evaluation.submit',
            'internship.intern.complete',
            'internship.certificate.issue',
            'internship.intern.terminate',
            'internship.bill.view',
            'internship.bill.pay',
            'softskill.overview.view',
            'softskill.batch.view',
            'softskill.batch.manage',
            'softskill.application.view',
            'softskill.application.screen',
            'softskill.application.select',
            'softskill.trainer.review',
            'softskill.university_group.view_all',
            'softskill.university_group.manage_all',
            'softskill.trainee.cancel',
            'softskill.certificate.issue',
            'softskill.stipend.view',
            'softskill.stipend.pay',
            'softskill.monitoring.manage',
            'softskill.honorarium.view',
            'softskill.honorarium.pay'
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"""
                INSERT INTO RolePermissions (RoleId, PermissionId)
                SELECT r.Id, p.Id FROM Roles r CROSS JOIN Permissions p
                WHERE r.Name = 'Institution' AND p.Code IN ({Codes})
                  AND NOT EXISTS (SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id);
                """);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"""
                DELETE rp FROM RolePermissions rp
                JOIN Roles r ON r.Id = rp.RoleId JOIN Permissions p ON p.Id = rp.PermissionId
                WHERE r.Name = 'Institution' AND p.Code IN ({Codes});
                """);
    }
}
