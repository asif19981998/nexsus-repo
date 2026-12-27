using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>Dates, mode, students, outline and purpose of an exchange course, and whether the lecturer is of the diaspora. Empty on courses sent before.</summary>
    public partial class ExchangeCourseDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Audience",
                table: "ExchangeProposals",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EndDate",
                table: "ExchangeProposals",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDiaspora",
                table: "ExchangeProposals",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Mode",
                table: "ExchangeProposals",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Outline",
                table: "ExchangeProposals",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "ExchangeProposals",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "StartDate",
                table: "ExchangeProposals",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StudentCount",
                table: "ExchangeProposals",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Audience",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "EndDate",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "IsDiaspora",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "Outline",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "StartDate",
                table: "ExchangeProposals");

            migrationBuilder.DropColumn(
                name: "StudentCount",
                table: "ExchangeProposals");
        }
    }
}
