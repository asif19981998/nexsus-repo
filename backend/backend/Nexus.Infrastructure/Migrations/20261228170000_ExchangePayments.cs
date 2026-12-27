using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>The bank account of each institution, and the payment of accepted exchange courses into it.</summary>
    public partial class ExchangePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApprovedAmount",
                table: "ExchangeProposals",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "ExchangeProposals",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ApprovedById",
                table: "ExchangeProposals",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedByName",
                table: "ExchangeProposals",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "ExchangeProposals",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidByName",
                table: "ExchangeProposals",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidTo",
                table: "ExchangeProposals",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidToMasked",
                table: "ExchangeProposals",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaidVia",
                table: "ExchangeProposals",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofContentType",
                table: "ExchangeProposals",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofFileName",
                table: "ExchangeProposals",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofStoredName",
                table: "ExchangeProposals",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransactionRef",
                table: "ExchangeProposals",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InstitutionBankAccounts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstitutionId = table.Column<long>(type: "bigint", nullable: false),
                    AccountName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    AccountNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BankName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    BranchName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    RoutingNumber = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<long>(type: "bigint", nullable: true),
                    LastModifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifiedById = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstitutionBankAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InstitutionBankAccounts_Universities_InstitutionId",
                        column: x => x.InstitutionId,
                        principalTable: "Universities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InstitutionBankAccounts_InstitutionId",
                table: "InstitutionBankAccounts",
                column: "InstitutionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InstitutionBankAccounts");

            migrationBuilder.DropColumn(
                name: "ApprovedAmount",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "ApprovedById",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "ApprovedByName",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "PaidByName",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "PaidTo",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "PaidToMasked",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "PaidVia",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "ProofContentType",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "ProofFileName",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "ProofStoredName",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "TransactionRef",
                table: "ExchangeProposals");
        }
    }
}
