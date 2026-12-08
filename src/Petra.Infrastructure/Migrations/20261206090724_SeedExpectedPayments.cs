using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Petra.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeedExpectedPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "ExpectedPayments",
                columns: new[] { "ClientId", "EndToEndId", "Amount", "Currency", "Id" },
                values: new object[,]
                {
                    { "ACME", "INV-1001", 1250.00m, "EUR", new Guid("00000000-0000-0000-0000-000000000000") },
                    { "ACME", "INV-1002", 980.50m, "EUR", new Guid("00000000-0000-0000-0000-000000000000") }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ExpectedPayments",
                keyColumns: new[] { "ClientId", "EndToEndId" },
                keyValues: new object[] { "ACME", "INV-1001" });

            migrationBuilder.DeleteData(
                table: "ExpectedPayments",
                keyColumns: new[] { "ClientId", "EndToEndId" },
                keyValues: new object[] { "ACME", "INV-1002" });
        }
    }
}
