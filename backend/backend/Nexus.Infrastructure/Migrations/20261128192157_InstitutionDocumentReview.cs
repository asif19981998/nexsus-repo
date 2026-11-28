using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InstitutionDocumentReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "InstitutionId",
                table: "Users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ReviewerInstitutionId",
                table: "UserDocuments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Universities",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactEmail",
                table: "Universities",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContactPhone",
                table: "Universities",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Website",
                table: "Universities",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReviewedByInstitution",
                table: "DocumentTypes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Users_InstitutionId",
                table: "Users",
                column: "InstitutionId");

            migrationBuilder.CreateIndex(
                name: "IX_UserDocuments_ReviewerInstitutionId_Status_IsCurrent",
                table: "UserDocuments",
                columns: new[] { "ReviewerInstitutionId", "Status", "IsCurrent" });

            migrationBuilder.AddForeignKey(
                name: "FK_UserDocuments_Universities_ReviewerInstitutionId",
                table: "UserDocuments",
                column: "ReviewerInstitutionId",
                principalTable: "Universities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Universities_InstitutionId",
                table: "Users",
                column: "InstitutionId",
                principalTable: "Universities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // University-issued documents: the student's university verifies them (matches the seeder for new databases).
            migrationBuilder.Sql("UPDATE DocumentTypes SET ReviewedByInstitution = 1 WHERE Code IN ('TRANSCRIPT', 'STUDENTSHIP', 'DEGREE', 'STUDENT_ID')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_UserDocuments_Universities_ReviewerInstitutionId",
                table: "UserDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_Users_Universities_InstitutionId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_InstitutionId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_UserDocuments_ReviewerInstitutionId_Status_IsCurrent",
                table: "UserDocuments");

            migrationBuilder.DropColumn(
                name: "InstitutionId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ReviewerInstitutionId",
                table: "UserDocuments");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "Universities");

            migrationBuilder.DropColumn(
                name: "ContactEmail",
                table: "Universities");

            migrationBuilder.DropColumn(
                name: "ContactPhone",
                table: "Universities");

            migrationBuilder.DropColumn(
                name: "Website",
                table: "Universities");

            migrationBuilder.DropColumn(
                name: "ReviewedByInstitution",
                table: "DocumentTypes");
        }
    }
}
