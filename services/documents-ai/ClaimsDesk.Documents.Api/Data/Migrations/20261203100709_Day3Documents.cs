using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsDesk.Documents.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Day3Documents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_documents_UploadedAt",
                schema: "documents",
                table: "documents");

            migrationBuilder.AddColumn<string>(
                name: "AiModel",
                schema: "documents",
                table: "documents",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClaimId",
                schema: "documents",
                table: "documents",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtractionJson",
                schema: "documents",
                table: "documents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "InputTokens",
                schema: "documents",
                table: "documents",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "OutputTokens",
                schema: "documents",
                table: "documents",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "ProcessingMs",
                schema: "documents",
                table: "documents",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ReviewReasons",
                schema: "documents",
                table: "documents",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                schema: "documents",
                table: "documents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedBy",
                schema: "documents",
                table: "documents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                schema: "documents",
                table: "documents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_documents_Sha256",
                schema: "documents",
                table: "documents",
                column: "Sha256",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_documents_Status_UploadedAt",
                schema: "documents",
                table: "documents",
                columns: new[] { "Status", "UploadedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_documents_Sha256",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropIndex(
                name: "IX_documents_Status_UploadedAt",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "AiModel",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ClaimId",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ExtractionJson",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "InputTokens",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "OutputTokens",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ProcessingMs",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ReviewReasons",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                schema: "documents",
                table: "documents");

            migrationBuilder.DropColumn(
                name: "Source",
                schema: "documents",
                table: "documents");

            migrationBuilder.CreateIndex(
                name: "IX_documents_UploadedAt",
                schema: "documents",
                table: "documents",
                column: "UploadedAt");
        }
    }
}
