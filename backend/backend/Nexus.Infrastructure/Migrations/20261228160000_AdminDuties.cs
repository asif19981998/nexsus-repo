using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// Administrators get a duty, as institution accounts have one, in the same column under a name that fits both. The
    /// administrators there are become heads of office, so nobody loses access.
    /// </summary>
    public partial class AdminDuties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(name: "InstitutionDuty", table: "Users", newName: "Duty");
            // 1 = Head. In EXEC, because the column does not have this name yet when a whole script is compiled.
            migrationBuilder.Sql("""
                EXEC('UPDATE u SET Duty = 1 FROM Users u
                      JOIN UserRoles ur ON ur.UserId = u.Id JOIN Roles r ON r.Id = ur.RoleId
                      WHERE r.Name = ''Admin'' AND u.Duty IS NULL')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Without this version every administrator can do everything again; only institution accounts keep their duty.
            migrationBuilder.Sql("UPDATE Users SET Duty = NULL WHERE InstitutionId IS NULL");
            migrationBuilder.RenameColumn(name: "Duty", table: "Users", newName: "InstitutionDuty");
        }
    }
}
