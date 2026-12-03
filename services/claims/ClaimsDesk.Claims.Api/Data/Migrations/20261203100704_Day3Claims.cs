using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsDesk.Claims.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Day3Claims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceDocumentId",
                schema: "claims",
                table: "claims",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_claims_SourceDocumentId",
                schema: "claims",
                table: "claims",
                column: "SourceDocumentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_claims_SourceDocumentId",
                schema: "claims",
                table: "claims");

            migrationBuilder.DropColumn(
                name: "SourceDocumentId",
                schema: "claims",
                table: "claims");
        }
    }
}
