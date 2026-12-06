# Safeguard checklist

ClaimsDesk is **built to HIPAA Security Rule safeguards**. It is not certified, and it uses fake data only. HHS issues no official HIPAA certification; a third-party assessment comes before any real patient data.

| Safeguard (45 CFR) | What ClaimsDesk does | Where it lives |
|---|---|---|
| Access control: unique user ID (164.312(a)(1)) | One login per person; roles Admin, Biller and Viewer give the minimum each job needs; the claims list and Viewer role never see patient details | `gateway/.../Data/IdentitySeeder.cs`, `shared/.../Auth/AuthExtensions.cs`, `services/claims/.../Endpoints/ClaimsEndpoints.cs` (`showPatient`) |
| Automatic logoff | Web session signs out after 15 minutes idle; access tokens last 15 minutes and a session ends after 8 hours | `web/src/lib/auth.tsx` (`IDLE_MS`), `gateway/.../appsettings.json` (`Jwt`) |
| Emergency access | A locked break-glass Admin account; every use is logged as a warning and audited as `BreakGlassUsed` | `IdentitySeeder.cs`, `gateway/.../Auth/AuthEndpoints.cs`; procedure in [incident-response.md](incident-response.md) |
| Person authentication (164.312(d)) | 12+ character passwords, lockout after 5 failed tries for 15 minutes, login rate limit (5 per minute), authenticator-app MFA for Admin and Biller | `gateway/.../Program.cs` (Identity options, rate limiter), `AuthEndpoints.cs` |
| Audit controls (164.312(b)) | Append-only audit log of views and changes: who, what, when, IP, correlation id | `shared/.../Audit/AuditLog.cs`, `shared/.../Data/OpsModel.cs` (`audit_log`) |
| Integrity (164.312(c)) | SHA-256 stored for every uploaded document and checked on read; audit rows are hash-chained (`PrevHash`, `Hash`) so edits show | `services/documents-ai/.../Intake/DocumentIntake.cs`, `.../Endpoints/DocumentEndpoints.cs`, `AuditLog.cs` |
| Encryption at rest (164.312(a)(2)(iv)) | App-level encryption of patient name, date of birth and member id; uploaded files, file names and AI results encrypted; Neon encrypts the disk | `shared/.../Security/FieldCipher`, `ClaimsDb.cs`, `DocumentsDb.cs` |
| Transmission security (164.312(e)) | HTTPS only; HSTS on web and API; secure, HttpOnly, SameSite=Strict refresh cookie; Postgres connection with SSL in production | `web/vercel.json`, `gateway/.../Program.cs` (`UseHsts`), `TokenService.cs`, production connection strings |
| Minimum necessary | The AI receives only the document; logs, review reasons, alerts and support screenshots carry ids, never patient details; on-screen patient data is masked before a screenshot | `services/documents-ai/.../Extraction/DocumentProcessor.cs`, `web/src/components/ReportProblem.tsx` (`data-private`) |
| Administrative (164.308) | Risk analysis, vendor register, incident response, retention note | this folder |

## Evidence
- Security scan and manual checks: [../security/zap-2026-12.md](../security/zap-2026-12.md)
- Extraction evaluation: `tests/eval/results.md`

## Not done yet
Formal assessment, BAAs with vendors, encryption of the authenticator keys in `AspNetUserTokens`, authenticated email for alerts. See [risk-analysis.md](risk-analysis.md).
