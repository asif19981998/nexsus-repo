using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// A student's institution verifies all their documents, not only the university-issued ones. Files still waiting for
    /// the Commission move to the institution when it can review. No schema change.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261227090000_InstitutionReviewsAllStudentDocuments")]
    public partial class InstitutionReviewsAllStudentDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE DocumentTypes SET ReviewedByInstitution = 1 WHERE Code NOT IN ('STAFF_ID', 'TOT')");
            migrationBuilder.Sql("""
                UPDATE d SET d.ReviewerInstitutionId = e.UniversityId
                FROM UserDocuments d
                JOIN DocumentTypes t ON t.Id = d.DocumentTypeId AND t.ReviewedByInstitution = 1
                JOIN StudentProfiles s ON s.UserId = d.UserId
                JOIN Educations e ON e.UserId = d.UserId AND e.IsMain = 1
                JOIN Universities u ON u.Id = e.UniversityId AND u.IsActive = 1
                WHERE d.IsCurrent = 1 AND d.Status = 1 AND d.ReviewerInstitutionId IS NULL
                  AND EXISTS (
                    SELECT 1 FROM Users a
                    JOIN UserRoles ur ON ur.UserId = a.Id
                    JOIN RolePermissions rp ON rp.RoleId = ur.RoleId
                    JOIN Permissions p ON p.Id = rp.PermissionId
                    WHERE a.InstitutionId = u.Id AND a.IsActive = 1 AND p.Code = 'institution.documents.review')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE DocumentTypes SET ReviewedByInstitution = 0 WHERE Code NOT IN ('TRANSCRIPT', 'STUDENTSHIP', 'DEGREE', 'STUDENT_ID')");
            migrationBuilder.Sql("""
                UPDATE d SET d.ReviewerInstitutionId = NULL
                FROM UserDocuments d JOIN DocumentTypes t ON t.Id = d.DocumentTypeId
                WHERE d.IsCurrent = 1 AND d.Status = 1 AND t.ReviewedByInstitution = 0
                """);
        }
    }
}
