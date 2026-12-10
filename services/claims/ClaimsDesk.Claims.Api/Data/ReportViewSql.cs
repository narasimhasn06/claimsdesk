using Microsoft.EntityFrameworkCore.Migrations;

namespace ClaimsDesk.Claims.Api.Data;

/// <summary>
/// Read-only views for a data warehouse or a BI tool (Power BI, Fabric, Snowflake loaders...). The same SQL runs on
/// Postgres and SQL Server: both accept "double-quoted" names, and EF Core gives the columns the same names on both.
/// MySQL runs it after ForMySql (no schema inside a database, backtick quotes).
/// They hold no patient names, member ids or birth dates; that stays behind the API's encryption.
/// </summary>
public static class ReportViewSql
{
    private static readonly string[] Create =
    [
        """
        CREATE VIEW claims.rpt_claims AS
        SELECT c."Id"                AS claim_id,
               c."ClaimNumber"       AS claim_number,
               p."PayerCode"         AS payer_code,
               p."Name"              AS payer_name,
               c."Status"            AS status,
               c."DateOfService"     AS date_of_service,
               c."CreatedAt"         AS received_at,
               c."UpdatedAt"         AS updated_at,
               c."BilledAmount"      AS billed_amount,
               c."AllowedAmount"     AS allowed_amount,
               c."PaidAmount"        AS insurer_paid_amount,
               c."PatientPaidAmount" AS patient_paid_amount,
               c."DenialReason"      AS denial_reason
        FROM claims.claims AS c
        JOIN claims.payers AS p ON p."Id" = c."PayerId"
        """,
        """
        CREATE VIEW claims.rpt_status_changes AS
        SELECT h."ClaimId"    AS claim_id,
               h."FromStatus" AS from_status,
               h."ToStatus"   AS to_status,
               h."ChangedAt"  AS changed_at
        FROM claims.claim_status_history AS h
        """,
        """
        CREATE VIEW claims.rpt_patient_payments AS
        SELECT pp."ClaimId"   AS claim_id,
               pp."PaymentId" AS payment_id,
               pp."Amount"    AS amount,
               pp."Currency"  AS currency,
               pp."PaidAt"    AS paid_at
        FROM claims.patient_payments AS pp
        """
    ];

    public static readonly string[] ViewNames = ["rpt_claims", "rpt_status_changes", "rpt_patient_payments"];

    public static void CreateViews(MigrationBuilder m)
    {
        foreach (var sql in Create) m.Sql(sql);
    }

    public static void DropViews(MigrationBuilder m)
    {
        foreach (var name in Enumerable.Reverse(ViewNames)) m.Sql($"DROP VIEW claims.{name}");
    }

    /// <summary>MySQL: no schema inside a database, and names are quoted with backticks.</summary>
    public static void CreateViewsMySql(MigrationBuilder m)
    {
        foreach (var sql in Create) m.Sql(ForMySql(sql));
    }

    public static void DropViewsMySql(MigrationBuilder m)
    {
        foreach (var name in Enumerable.Reverse(ViewNames)) m.Sql($"DROP VIEW {name}");
    }

    // "claims.rpt_claims" -> rpt_claims, "claims.claims AS c" -> claims AS c, c."Id" -> c.`Id`
    public static string ForMySql(string sql) => sql.Replace("claims.", "").Replace('"', '`');
}
