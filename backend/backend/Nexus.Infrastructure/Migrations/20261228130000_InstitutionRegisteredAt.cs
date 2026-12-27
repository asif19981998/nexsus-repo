using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nexus.Infrastructure.Migrations
{
    /// <summary>
    /// A new institution's only account can now be refused. This date keeps the institution on the Commission's list, so
    /// another account can be asked for.
    /// </summary>
    [DbContext(typeof(NexusDbContext))]
    [Migration("20261228130000_InstitutionRegisteredAt")]
    public partial class InstitutionRegisteredAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(name: "RegisteredAt", table: "Universities", type: "datetime2", nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "RegisteredAt", table: "Universities");
        }
    }
}
