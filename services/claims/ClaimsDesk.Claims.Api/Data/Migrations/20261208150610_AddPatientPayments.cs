using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsDesk.Claims.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPatientPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PatientPaidAmount",
                schema: "claims",
                table: "claims",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "patient_payments",
                schema: "claims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimId = table.Column<int>(type: "integer", nullable: false),
                    PaymentId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PaidAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_patient_payments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_patient_payments_ClaimId",
                schema: "claims",
                table: "patient_payments",
                column: "ClaimId");

            migrationBuilder.CreateIndex(
                name: "IX_patient_payments_PaymentId",
                schema: "claims",
                table: "patient_payments",
                column: "PaymentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "patient_payments",
                schema: "claims");

            migrationBuilder.DropColumn(
                name: "PatientPaidAmount",
                schema: "claims",
                table: "claims");
        }
    }
}
