using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsDesk.Notifications.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddChannelPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "QuietEndHour",
                schema: "notifications",
                table: "patient_contacts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuietStartHour",
                schema: "notifications",
                table: "patient_contacts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TimeZone",
                schema: "notifications",
                table: "patient_contacts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Body",
                schema: "notifications",
                table: "outbound_messages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SendAfter",
                schema: "notifications",
                table: "outbound_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbound_messages_Status_SendAfter",
                schema: "notifications",
                table: "outbound_messages",
                columns: new[] { "Status", "SendAfter" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_outbound_messages_Status_SendAfter",
                schema: "notifications",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "QuietEndHour",
                schema: "notifications",
                table: "patient_contacts");

            migrationBuilder.DropColumn(
                name: "QuietStartHour",
                schema: "notifications",
                table: "patient_contacts");

            migrationBuilder.DropColumn(
                name: "TimeZone",
                schema: "notifications",
                table: "patient_contacts");

            migrationBuilder.DropColumn(
                name: "Body",
                schema: "notifications",
                table: "outbound_messages");

            migrationBuilder.DropColumn(
                name: "SendAfter",
                schema: "notifications",
                table: "outbound_messages");
        }
    }
}
