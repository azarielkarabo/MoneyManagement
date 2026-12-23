using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Money.Management.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentPortionAndRemainingInterest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "InterestAdded",
                table: "Payments",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "PortionId",
                table: "Payments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RemainingInterestRate",
                table: "Payments",
                type: "decimal(5,2)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_PortionId",
                table: "Payments",
                column: "PortionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_PortionId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "InterestAdded",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "PortionId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "RemainingInterestRate",
                table: "Payments");
        }
    }
}
