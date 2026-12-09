# Risk analysis (December 2026)

Scope: the live demo (Vercel web, Render API in Oregon, Neon Postgres) and the local Docker setup. All data is fake. Likelihood and impact are rated Low, Medium or High for a future deployment with real data.

| # | Asset | Threat | Likelihood | Impact | What ClaimsDesk does now | What is left |
|---|---|---|---|---|---|---|
| 1 | Patient identifiers | Database read by someone without access | Low | High | App-level encryption of name, date of birth, member id; roles; Neon access limited to the owner | Key management and rotation plan; keys in a managed vault |
| 2 | Sign-in | Password guessing or stolen password | Medium | High | 12+ characters, lockout after 5, rate limit, MFA for Admin and Biller | Alert on repeated lockouts; MFA for Viewer if it ever sees patient data |
| 3 | Authenticator keys | Stored unencrypted in Identity's `AspNetUserTokens` table | Low | High | Table is only reachable with database access | Encrypt the table's values (known gap) |
| 4 | Uploaded documents | Tampering or leakage | Low | High | Encrypted at rest, SHA-256 checked on every read, audit row for each view | Malware scanning of uploads |
| 5 | AI extraction | Prompt injection in a document; document sent to a third party | Medium | Medium | Injection detection routes the document to review; AI sees only the document | Paid AI plan with a BAA before real data; keep the Render region in the US (Gemini rejects some regions) |
| 6 | Audit log | Edited or deleted to hide activity | Low | High | Append-only, hash-chained rows | Ship audit rows to separate write-once storage |
| 7 | Hosting | Free tiers: sleep, no guaranteed backups, no SLA | High | Medium | Keep-awake ping, health check, data is fake | Paid plans with backups and a signed BAA before real data |
| 8 | Alert emails | Sent from an unauthenticated sender; land in Junk; could leak data if they carried it | Medium | Low | Alerts carry ids and counts only, never patient details | Authenticate the sender domain (SPF, DKIM, DMARC) |
| 9 | Secrets | Key or password committed or leaked | Low | High | Secrets only in host settings and the password manager; repo scanned clean | Secret scanning in CI; rotation schedule |
| 10 | Emergency account | Break-glass account abused | Low | High | Locked for 100 years; every use logged and audited | Alert immediately on `BreakGlassUsed`; test the reset procedure each quarter |
| 11 | Patient text messages | A text reaches the wrong person, or reaches someone who opted out | Low | Medium | Phone number encrypted at rest; masked in the admin screen; text carries only the last 4 of the claim number and an amount; STOP honoured and logged as skipped; every message and delivery status logged; each claim event sends at most once | BAA with the SMS vendor; re-confirm numbers before real use; alert on repeated send failures |
| 12 | Patient WhatsApp messages | A WhatsApp message reaches the wrong person, or someone who opted out | Low | Medium | Opt-in by joining the sandbox; minimum-necessary text, same as SMS; quiet hours; one STOP applies to every channel; every message and delivery status logged | Before real use: a registered sender, approved templates, and a BAA/acceptability review |
| 13 | Patient payments and the public pages | A guessed or shared link shows another patient's payment; a payment recorded by one service but not applied by the other leaves the books wrong; a second open link lets a patient pay twice | Low | Medium | Receipt links are signed (HMAC with the webhook secret) and carry only amount, date and receipt number, no patient details; the thank-you page asks our server, which trusts only the signed webhook, never the redirect; public routes are GET-only, rate-limited and not cached; a ledger check compares Payments with Claims, and the Reports page flags any difference or overpaid claim | Cancel other open links on a claim once one is paid; an expiry rule for receipt links; a BAA with the payment provider before real data |

Review: repeat this analysis before any real data, and after any major change.
