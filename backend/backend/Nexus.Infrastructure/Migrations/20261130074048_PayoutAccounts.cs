using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PayoutAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaidTo",
                table: "SoftSkillStipends",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidToMasked",
                table: "SoftSkillStipends",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidVia",
                table: "SoftSkillStipends",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofContentType",
                table: "SoftSkillStipends",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofFileName",
                table: "SoftSkillStipends",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofStoredName",
                table: "SoftSkillStipends",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransactionRef",
                table: "SoftSkillStipends",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidTo",
                table: "SoftSkillHonoraria",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidToMasked",
                table: "SoftSkillHonoraria",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidVia",
                table: "SoftSkillHonoraria",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofContentType",
                table: "SoftSkillHonoraria",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofFileName",
                table: "SoftSkillHonoraria",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofStoredName",
                table: "SoftSkillHonoraria",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransactionRef",
                table: "SoftSkillHonoraria",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidTo",
                table: "AllowanceBills",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidToMasked",
                table: "AllowanceBills",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidVia",
                table: "AllowanceBills",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofContentType",
                table: "AllowanceBills",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofFileName",
                table: "AllowanceBills",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofStoredName",
                table: "AllowanceBills",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransactionRef",
                table: "AllowanceBills",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PayoutAccounts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    AccountName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    AccountNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    BankName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    BranchName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RoutingNumber = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<long>(type: "bigint", nullable: true),
                    LastModifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifiedById = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayoutAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayoutAccounts_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayoutAccounts_UserId",
                table: "PayoutAccounts",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PayoutAccounts");

            migrationBuilder.DropColumn(
                name: "PaidTo",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "PaidToMasked",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "PaidVia",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "ProofContentType",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "ProofFileName",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "ProofStoredName",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "TransactionRef",
                table: "SoftSkillStipends");

            migrationBuilder.DropColumn(
                name: "PaidTo",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "PaidToMasked",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "PaidVia",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "ProofContentType",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "ProofFileName",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "ProofStoredName",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "TransactionRef",
                table: "SoftSkillHonoraria");

            migrationBuilder.DropColumn(
                name: "PaidTo",
                table: "AllowanceBills");

            migrationBuilder.DropColumn(
                name: "PaidToMasked",
                table: "AllowanceBills");

            migrationBuilder.DropColumn(
                name: "PaidVia",
                table: "AllowanceBills");

            migrationBuilder.DropColumn(
                name: "ProofContentType",
                table: "AllowanceBills");

            migrationBuilder.DropColumn(
                name: "ProofFileName",
                table: "AllowanceBills");

            migrationBuilder.DropColumn(
                name: "ProofStoredName",
                table: "AllowanceBills");

            migrationBuilder.DropColumn(
                name: "TransactionRef",
                table: "AllowanceBills");
        }
    }
}
