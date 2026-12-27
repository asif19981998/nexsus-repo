using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// An institution has one account, which does everything. Of several active ones the oldest head stays (without a head,
    /// the oldest account) and the others are deactivated, not deleted: their names stay on what they did.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261228210000_OneInstitutionAccount")]
    public partial class OneInstitutionAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Duty 1 = Head.
            migrationBuilder.Sql("""
                WITH Ranked AS (
                    SELECT IsActive, Duty,
                           ROW_NUMBER() OVER (PARTITION BY InstitutionId ORDER BY CASE WHEN Duty = 1 THEN 0 ELSE 1 END, CreatedAt, Id) AS Place
                    FROM Users
                    WHERE InstitutionId IS NOT NULL AND IsActive = 1)
                UPDATE Ranked SET IsActive = CASE WHEN Place = 1 THEN 1 ELSE 0 END, Duty = CASE WHEN Place = 1 THEN 1 ELSE Duty END;
                """);
            // An account that waits for approval becomes the institution's only one, if it is approved.
            migrationBuilder.Sql("UPDATE Users SET Duty = 1 WHERE InstitutionId IS NOT NULL AND AwaitingApproval = 1");
            migrationBuilder.Sql("""
                DELETE rp FROM RolePermissions rp JOIN Permissions p ON p.Id = rp.PermissionId WHERE p.Code = 'institution.accounts.manage';
                DELETE FROM Permissions WHERE Code = 'institution.accounts.manage';
                """);
            migrationBuilder.Sql("""
                UPDATE Roles SET Description = 'University or institution. Its one account does all its work: students, documents, batches and payments.'
                WHERE Name = 'Institution'
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Which accounts were active is not kept: activate them again on the Users page. The seeder of the older version
            // puts the permission back.
        }
    }
}
