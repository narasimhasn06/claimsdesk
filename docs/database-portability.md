# Database portability

The Claims service runs on **PostgreSQL** (default, and production on Neon), **Microsoft SQL Server** or **MySQL**. The model, the seed, the endpoints and the tests are the same; each database has its own migrations. The same Claims tests pass on all three, locally and in CI.

## Choosing the database

One setting, read at start-up:

| Setting | Values | Default |
| --- | --- | --- |
| `Database__Provider` | `Postgres`, `SqlServer` or `MySql` | `Postgres` |
| `ConnectionStrings__Claims` | a connection string for that database | |

On SQL Server the app registers `AddDbContext<ClaimsDb, SqlServerClaimsDb>`, and on MySQL `AddDbContext<ClaimsDb, MySqlClaimsDb>`: every part of the service still asks for `ClaimsDb` and receives the subclass for its database. `MigrateAsync()` at start-up applies that database's migrations (and creates the database if it is missing), then seeds fake data.

MySQL uses Oracle's `MySql.EntityFrameworkCore` provider (10.0.12, EF Core 10). Pomelo, the other common MySQL provider, has no EF Core 10 release; the community fork `Microting.EntityFrameworkCore.MySql` is the fallback.

## How the three databases differ, and what the code does about it

| Topic | Postgres | SQL Server | MySQL |
| --- | --- | --- | --- |
| Migrations | `Data/Migrations` (`ClaimsDb`) | `Data/SqlServerMigrations` (`SqlServerClaimsDb`) | `Data/MySqlMigrations` (`MySqlClaimsDb`) |
| Where the tables live | schema `claims` | schema `claims` | no schema: in MySQL a schema is a whole database, so the tables sit in the database named in the connection string |
| Stopping two people overwriting each other | built-in `xmin` column (`uint Version`) | a `rowversion` column (`RowVersion`) | no built-in column: a `ConcurrencyStamp` GUID the app replaces on every save of a claim |
| Audit hash-chain lock | `pg_advisory_xact_lock` | `sp_getapplock` (transaction-owned) | `GET_LOCK` / `RELEASE_LOCK`; the lock belongs to the connection, so the code holds one connection open until it releases it |
| Dates and times | `timestamptz` comes back as UTC | `datetime2` has no zone; a converter marks every `DateTime` as UTC, so the audit hash chain matches | `datetime(6)` (keeps microseconds) with the same UTC converter |
| Date of service (`DateOnly`) | `date` | `date` | `date`, read as `DateTime` and converted: Oracle's reader cannot return a `date` column as `DateOnly` |
| Cascade deletes | two cascade paths allowed | claims to payers and to patients are `Restrict` (nothing deletes payers or patients) | as Postgres |
| Indexed codes | `text` | `nvarchar(64)` claim number, `nvarchar(32)` payer code (SQL Server cannot index `nvarchar(max)`) | `varchar(64)` and `varchar(32)` (MySQL cannot index `longtext`) |
| Quoting in raw SQL | `"Name"` | `"Name"` | `` `Name` `` |
| Text comparison | case-sensitive | case-insensitive (default collation) | case-insensitive (`utf8mb4_0900_ai_ci`) |
| A failed migration | rolled back | rolled back | not rolled back: MySQL commits each schema change on its own. Drop the database and run again |

Design-time factories (`ClaimsDbFactory`, `SqlServerClaimsDbFactory`, `MySqlClaimsDbFactory`) let `dotnet ef` build each migration set without a database. Add migrations with:

```
dotnet ef migrations add <Name> --project services/claims/ClaimsDesk.Claims.Api --context ClaimsDb
dotnet ef migrations add <Name> --project services/claims/ClaimsDesk.Claims.Api --context SqlServerClaimsDb --output-dir Data/SqlServerMigrations
dotnet ef migrations add <Name> --project services/claims/ClaimsDesk.Claims.Api --context MySqlClaimsDb --output-dir Data/MySqlMigrations
```

Migration names must be unique across all three sets. Three tests fail if any set falls behind the model.

## Reporting views

Three read-only views, created by a migration on each database from the same SQL (`Data/ReportViewSql.cs`), for a data warehouse or a BI tool. On MySQL the same SQL runs through `ReportViewSql.ForMySql`, which drops the `claims.` prefix and switches to backtick quotes.

| View | One row per | Columns |
| --- | --- | --- |
| `rpt_claims` | claim | claim id and number, payer code and name, status, date of service, received and updated times, billed, allowed, insurer paid, patient paid, denial reason |
| `rpt_status_changes` | status change | claim id, from status, to status, changed at |
| `rpt_patient_payments` | patient payment | claim id, payment id, amount, currency, paid at |

On Postgres and SQL Server they are `claims.rpt_claims` and so on; on MySQL they sit beside the tables. They carry no patient names, member ids or birth dates (those stay encrypted behind the API). They still hold claim-level dates and amounts, so a warehouse fed from them stays inside HIPAA scope: give it its own read-only login with access to these views only.

## Running Claims on another database locally

`compose.sqlserver.yaml` adds SQL Server 2022 (Developer edition) and `compose.mysql.yaml` adds MySQL 8.4 (on port 3307 of your PC). Each points only the Claims API at its database; everything else stays on Postgres. Set `SQLSERVER_SA_PASSWORD` or `MYSQL_ROOT_PASSWORD` in `.env` first.

```
docker compose -f compose.yaml -f compose.sqlserver.yaml up -d --build claims-api
docker compose -f compose.yaml -f compose.mysql.yaml up -d --build claims-api
# back to Postgres
docker compose up -d --force-recreate claims-api
docker compose -f compose.yaml -f compose.sqlserver.yaml stop sqlserver
docker compose -f compose.yaml -f compose.mysql.yaml stop mysql
```

While Claims is on SQL Server or MySQL, the Payments ledger check shows differences, because Payments keeps its own records on Postgres.

## Tests

- Postgres (default): `dotnet test` with `TEST_DB` set to a Postgres connection string.
- SQL Server: `TEST_DB_PROVIDER=SqlServer` and `TEST_DB=Server=127.0.0.1,1433;Database=claimsdesk_test;User ID=sa;Password=...;TrustServerCertificate=True`, then `dotnet test tests/ClaimsDesk.Claims.Tests`. Use `127.0.0.1`, not `localhost`, on Windows.
- MySQL: `TEST_DB_PROVIDER=MySql` and `TEST_DB=Server=127.0.0.1;Port=3307;Database=claimsdesk_test;User ID=root;Password=...;SslMode=Required`, then `dotnet test tests/ClaimsDesk.Claims.Tests`.
- Run only the Claims tests while `TEST_DB` points at SQL Server or MySQL: the other test projects are Postgres only.
- `Two_saves_of_the_same_claim_the_second_gets_a_conflict` proves the overwrite protection (`xmin`, `rowversion`, `ConcurrencyStamp`) on each database.
- CI runs all three: the `api` job on Postgres 17, `api-sqlserver` on SQL Server 2022, `api-mysql` on MySQL 8.4. Render deploys only when all of them pass.

## Limits

- Production runs on Postgres only. SQL Server and MySQL are tested locally and in CI.
- SQL Server Developer edition is free for development and testing, not for production. A real deployment needs a licensed edition or Azure SQL, its own login (not `sa`), and a trusted certificate instead of `TrustServerCertificate=True`.
- MySQL: a real deployment needs its own login (not `root`) and `SslMode=VerifyCA` or `VerifyFull` with the server's certificate. Oracle's Connector/NET is GPL-licensed with a FOSS exception: fine for this public repository; for a closed-source product, check the licence or use the MIT-licensed Microting provider.
- MySQL logs `An error occurred using a transaction.` while the first migrations run, because it commits each schema change on its own. The tables, views and migration history are created correctly.
- Only the Claims service is portable so far. The gateway (sign-in), Documents, Notifications and Payments services stay on Postgres.
