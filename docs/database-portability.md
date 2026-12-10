# Database portability

The Claims service runs on **PostgreSQL** (default, and production on Neon) or **Microsoft SQL Server**. The model, the seed, the endpoints and the tests are the same; each database has its own migrations. MySQL is planned next, with the same pattern.

## Choosing the database

One setting, read at start-up:

| Setting | Values | Default |
| --- | --- | --- |
| `Database__Provider` | `Postgres` or `SqlServer` | `Postgres` |
| `ConnectionStrings__Claims` | a Postgres or SQL Server connection string | |

On SQL Server the app registers `AddDbContext<ClaimsDb, SqlServerClaimsDb>`: every part of the service still asks for `ClaimsDb`, and receives the SQL Server subclass. `MigrateAsync()` at start-up applies that database's migrations (and creates the database if it is missing), then seeds fake data.

## How the two databases differ, and what the code does about it

| Topic | Postgres | SQL Server |
| --- | --- | --- |
| Migrations | `Data/Migrations` (`ClaimsDb`) | `Data/SqlServerMigrations` (`SqlServerClaimsDb`) |
| Stopping two people overwriting each other | built-in `xmin` column (`uint Version`) | a `rowversion` column (`RowVersion`) |
| Audit hash-chain lock | `pg_advisory_xact_lock` | `sp_getapplock` (transaction-owned) |
| Dates | `timestamptz` comes back as UTC | `datetime2` has no zone; a converter marks every `DateTime` as UTC, so the audit hash chain matches |
| Cascade deletes | two cascade paths allowed | claims to payers and to patients are `Restrict` (nothing deletes payers or patients) |
| Indexed codes | `text` | `nvarchar(64)` claim number, `nvarchar(32)` payer code (SQL Server cannot index `nvarchar(max)`) |

Design-time factories (`ClaimsDbFactory`, `SqlServerClaimsDbFactory`) let `dotnet ef` build each migration set without a database. Add migrations with:

```
dotnet ef migrations add <Name> --project services/claims/ClaimsDesk.Claims.Api --context ClaimsDb
dotnet ef migrations add <Name> --project services/claims/ClaimsDesk.Claims.Api --context SqlServerClaimsDb --output-dir Data/SqlServerMigrations
```

Migration names must be unique across both sets. Two tests fail if either set falls behind the model.

## Reporting views

Three read-only views, created by a migration on each database from the same SQL (`Data/ReportViewSql.cs`), for a data warehouse or a BI tool:

| View | One row per | Columns |
| --- | --- | --- |
| `claims.rpt_claims` | claim | claim id and number, payer code and name, status, date of service, received and updated times, billed, allowed, insurer paid, patient paid, denial reason |
| `claims.rpt_status_changes` | status change | claim id, from status, to status, changed at |
| `claims.rpt_patient_payments` | patient payment | claim id, payment id, amount, currency, paid at |

They carry no patient names, member ids or birth dates (those stay encrypted behind the API). They still hold claim-level dates and amounts, so a warehouse fed from them stays inside HIPAA scope: give it its own read-only login with access to these views only.

## Running Claims on SQL Server locally

`compose.sqlserver.yaml` adds SQL Server 2022 (Developer edition) and points only the Claims API at it; everything else stays on Postgres. Set `SQLSERVER_SA_PASSWORD` in `.env` first.

```
docker compose -f compose.yaml -f compose.sqlserver.yaml up -d --build claims-api
# back to Postgres
docker compose up -d --force-recreate claims-api
docker compose -f compose.yaml -f compose.sqlserver.yaml stop sqlserver
```

While Claims is on SQL Server, the Payments ledger check shows differences, because Payments keeps its own records on Postgres.

## Tests

- Postgres (default): `dotnet test` with `TEST_DB` set to a Postgres connection string.
- SQL Server: `TEST_DB_PROVIDER=SqlServer` and `TEST_DB=Server=127.0.0.1,1433;Database=claimsdesk_test;User ID=sa;Password=...;TrustServerCertificate=True`, then `dotnet test tests/ClaimsDesk.Claims.Tests`. Use `127.0.0.1`, not `localhost`, on Windows.
- CI runs both: the `api` job on Postgres 17, the `api-sqlserver` job on SQL Server 2022.

## Limits

- Production runs on Postgres only. SQL Server is tested locally and in CI.
- SQL Server Developer edition is free for development and testing, not for production. A real deployment needs a licensed edition or Azure SQL, its own login (not `sa`), and a trusted certificate instead of `TrustServerCertificate=True`.
- Only the Claims service is portable so far. The gateway (sign-in), Documents, Notifications and Payments services stay on Postgres.
