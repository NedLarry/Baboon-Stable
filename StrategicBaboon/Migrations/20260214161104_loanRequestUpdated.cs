using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StrategicBaboon.Migrations
{
    /// <inheritdoc />
    public partial class loanRequestUpdated : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DurationInMonths",
                table: "LoanRequests");

            migrationBuilder.DropColumn(
                name: "NumberOnInstallments",
                table: "LoanRequests");

            migrationBuilder.AddColumn<DateTime>(
                name: "PaybackDate",
                table: "LoanRequests",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaybackDate",
                table: "LoanRequests");

            migrationBuilder.AddColumn<long>(
                name: "DurationInMonths",
                table: "LoanRequests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "NumberOnInstallments",
                table: "LoanRequests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }
    }
}
