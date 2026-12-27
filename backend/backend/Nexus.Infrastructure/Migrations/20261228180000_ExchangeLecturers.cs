using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>Lecturers of exchange courses: a practical expert need not belong to an institution.</summary>
    public partial class ExchangeLecturers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "TeacherName",
                table: "ExchangeProposals",
                newName: "LecturerName");

            migrationBuilder.RenameColumn(
                name: "TeacherInstitution",
                table: "ExchangeProposals",
                newName: "LecturerExpertise");

            migrationBuilder.RenameColumn(
                name: "TeacherCountry",
                table: "ExchangeProposals",
                newName: "LecturerCountry");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "LecturerName",
                table: "ExchangeProposals",
                newName: "TeacherName");

            migrationBuilder.RenameColumn(
                name: "LecturerExpertise",
                table: "ExchangeProposals",
                newName: "TeacherInstitution");

            migrationBuilder.RenameColumn(
                name: "LecturerCountry",
                table: "ExchangeProposals",
                newName: "TeacherCountry");
        }
    }
}
