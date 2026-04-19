using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StrategicBaboon.Migrations
{
    /// <inheritdoc />
    public partial class emailAdded : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedBy",
                table: "LoanRequests",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "LoanRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                table: "LoanRequests");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "LoanRequests");
        }
    }
}
