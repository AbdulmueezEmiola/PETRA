using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Petra.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BlobArchiveStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                table: "PaymentFiles",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "PaymentFiles");
        }
    }
}
