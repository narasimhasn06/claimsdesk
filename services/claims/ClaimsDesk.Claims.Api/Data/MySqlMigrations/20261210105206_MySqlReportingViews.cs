using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClaimsDesk.Claims.Api.Data.MySqlMigrations
{
    /// <inheritdoc />
    public partial class MySqlReportingViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ReportViewSql.CreateViewsMySql(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            ReportViewSql.DropViewsMySql(migrationBuilder);
        }
    }
}
