# ClaimsDesk: Low-Level Design (LLD)

| Item | Value |
|---|---|
| Document | 03 of 07 in `docs/` |
| Related | [HLD](02-high-level-design.md), [Requirements](01-requirements-use-cases.md), [Unit tests](04-unit-test-cases.md) |

---

## 1. Solution layout

```
ClaimsDesk.slnx
├── gateway/ClaimsDesk.Gateway                 sign-in, tokens, YARP routes
├── services/claims/ClaimsDesk.Claims.Api      claims, reports, internal payment endpoints
├── services/documents-ai/ClaimsDesk.Documents.Api   documents, AI extraction, assistant
├── services/notifications/ClaimsDesk.Notifications.Api   alerts, support, SMS/WhatsApp
├── services/payments/ClaimsDesk.Payments.Api  Razorpay links, webhook, receipts
├── shared/ClaimsDesk.Shared                   auth, audit, errors, logging, cipher, validation
├── web/                                       React app, Playwright e2e
├── n8n/                                       4 exported workflows
├── tests/                                     5 xUnit projects + eval set
└── deploy/render/                             single-container Dockerfile + start.sh
```

## 2. Shared library (`shared/ClaimsDesk.Shared`)

| Class | Purpose | Key details |
|---|---|---|
| `Auth/Roles` | Role names | `Admin`, `Biller`, `Viewer` |
| `Auth/AuthExtensions`, `Policies` | JWT bearer + policies | Signing key ≥ 32 bytes or startup fails; `MapInboundClaims=false`; name claim `sub`, role claim `role`; fallback policy = authenticated; `Read` = any role, `Edit` = Admin/Biller, `AdminOnly` |
| `Auth/JwtOptions` | Settings | `Issuer`, `Audience`, `SigningKey`, `AccessTokenMinutes` (15), `RefreshTokenHours` (8) |
| `Audit/AuditLog<TDb>` | `IAuditLog.WriteAsync(action, entity, entityId, details, userId, userEmail)` | Takes a DB lock (Postgres `pg_advisory_xact_lock`, SQL Server `sp_getapplock`, MySQL `GET_LOCK`), reads last hash (or `GENESIS`), computes `Hash`, saves in one transaction. Must be called after the caller's own `SaveChanges`. |
| `Audit/AuditChain` | `ComputeHash`, `VerifyAsync` | Recomputes every row; returns `(ok, checkedRows, brokenAtId)` |
| `Data/OpsModel` | Adds `audit_log` and `error_log` tables to any DbContext | `AuditEntry` (At, UserId, UserEmail, Action, Entity, EntityId, Details, Ip, CorrelationId, PrevHash, Hash); `ErrorLogEntry` (At, Service, Level, Message, Exception, CorrelationId, SourceContext) |
| `Errors/ErrorHandling` | ProblemDetails for all errors | Bad JSON → 400 (not 500) |
| `Logging/Correlation` | `UseCorrelationId()` | Sets `X-Correlation-Id` |
| `Logging/LoggingSetup`, `DbErrorSink` | Serilog | Console + warnings/errors to the service's `error_log` |
| `Security/FieldCipher` | Field and file encryption | AES-GCM, 16-byte tag, random nonce per value; `Hash()` = HMAC with a separate key, case/space-insensitive; tampered value throws |
| `Text/StatusText` | Status labels | `InReview`→"In review", `PartiallyPaid`→"Partly paid", `NeedsReview`→"Needs review" |
| `Validation/ValidationFilter<T>` | Endpoint filter | Runs `IValidator<T>`; returns `ValidationProblem` |

## 3. Service designs

### 3.1 Gateway

**Pipeline order:** ForwardedHeaders (when `Proxy:Hops` > 0) → CorrelationId → errors → HSTS (non-dev) → security headers → request logging → CORS → rate limiter → authentication → authorization → endpoints → YARP.

**Endpoints (`Auth/AuthEndpoints.cs`)**

| Method & path | Auth | Request | Response / behaviour |
|---|---|---|---|
| POST `/api/auth/login` | Anonymous, `login` rate limit | `{ email, password }` | Viewer: `{ accessToken, expiresIn, user }` + cookie. Admin/Biller: `{ mfaRequired, mfaSetupRequired, mfaToken }`. Failure: 401 ProblemDetails. |
| POST `/api/auth/mfa/setup` | Anonymous, `login` | `{ mfaToken }` | `{ sharedKey, authenticatorUri }` |
| POST `/api/auth/mfa/verify` | Anonymous, `login` | `{ mfaToken, code }` | Tokens + `recoveryCodes` (first time only) |
| POST `/api/auth/refresh` | Cookie `cd_refresh` | — | New tokens; old token revoked; reuse revokes all |
| POST `/api/auth/logout` | Cookie | — | 204; revokes all user tokens |
| GET `/api/auth/me` | Bearer | — | `{ id, email, name, roles }` |
| GET `/health` | Anonymous | — | `{ status: "ok" }` |

**Classes**

| Class | Responsibility |
|---|---|
| `TokenService` | `IssueAsync(user, sessionEndsAt?)` builds JWT (`sub`, `email`, `name`, `jti`, `role`*) and a 32-byte random refresh token saved as SHA-256 hex. `SetCookie` → HttpOnly, Secure, SameSite=Strict, Path `/api/auth`. `RevokeAllAsync(userId)`. |
| `MfaTokens` | Time-limited Data Protection token (5 min) carrying the user id between password and code steps |
| `ClientAddress.For(ctx, behindProxy)` | Visitor key for rate limits: `X-Vercel-Forwarded-For` → `CF-Connecting-IP` → connection address; header value ≤ 64 chars |
| `IdentitySeeder` | Migrates; creates roles; break-glass Admin with an unknown password locked 100 years; demo Viewer (lockout disabled) if `Seed:DemoViewerPassword`; Ava Admin / Ben Biller / Vera Viewer if `Seed:DefaultPassword` |
| `IdentityDb` | `AppUser : IdentityUser` + `DisplayName`; `RefreshToken` (Id v7, UserId, TokenHash unique, CreatedAt, ExpiresAt, RevokedAt); `data_protection_keys`; schema `identity` |

**Identity options:** unique e-mail, length 12, non-alphanumeric required, lockout 5 / 15 min. **Rate limits:** `RateLimits:LoginPerMinute` (5), `RateLimits:RequestsPerMinute` (120), fixed window, 429.

**Refresh algorithm**
```
read cookie → find by hash
  missing or expired            → 401
  RevokedAt set (reuse)         → revoke all of user's tokens, 401
  user missing or locked        → 401
  else mark revoked, issue new token with the SAME ExpiresAt, set cookie, 200
```

### 3.2 Claims API

**Domain model (`Domain/Entities.cs`)**

| Entity | Fields |
|---|---|
| `Payer` | Id, Name, PayerCode |
| `Patient` | Id, FirstName*, LastName*, DateOfBirth*, MemberId*, MemberIdHash (HMAC, unique), PayerId (* encrypted) |
| `InsuranceClaim` | Id, ClaimNumber, PatientId, PayerId, DateOfService, Status, BilledAmount, AllowedAmount?, PaidAmount?, DenialReason?, CreatedAt, UpdatedAt, Version (row version), SourceDocumentId?, PatientPaidAmount, Lines, History |
| `ClaimLine` | Id, ClaimId, LineNumber, CptCode, IcdCodes (comma list), Units, ChargeAmount (per unit) |
| `ClaimStatusChange` | Id, ClaimId, FromStatus?, ToStatus, ChangedBy, ChangedAt, Note? |
| `PatientPayment` | Id (v7), ClaimId, PaymentId (unique), Amount, Currency, PaidAt |
| `ClaimStatus` | `Submitted, InReview, Paid, PartiallyPaid, Denied` |

**Rules**

| Class / method | Logic |
|---|---|
| `ClaimRules.CanMove(from,to)` | Table: Submitted→{InReview, Denied}; InReview→{Paid, PartiallyPaid, Denied}; PartiallyPaid→{Paid, InReview}; Denied→{InReview}; Paid→{} |
| `ClaimRules.DenialCode(reason)` | Regex `^\s*([A-Za-z]{1,3})\s*-?\s*(\d{1,3})` → `CO-16`; otherwise first word upper-cased |
| `ClaimRules.PatientBalance(c)` | Paid/PartiallyPaid with Allowed → `max(0, Allowed − (Paid ?? 0) − PatientPaid)`; else `null` |
| `ReconciliationRules.Row(c, payer)` | counted = paid status and Allowed known; adjustment = Billed − Allowed; difference = Allowed − InsurerPaid − PatientPaid − Open; state: Denied / Pending / Check (not counted or difference ≠ 0) / Patient owes (open > 0) / Settled |
| `ReconciliationRules.Totals(rows)` | Sums; Collected = InsurerPaid + PatientPaid; DeniedBilled; PendingBilled; count of Check |
| `CollectionsRules.Build(items, since, days)` | Window `[since, since+days)`; one row per day (insurer vs patient); per payer totals |
| `DenialRules.Build(denied, from, to)` | Blank reasons ignored; both ends included; group by code; label = most common wording; top 10 groups, 10 claims each (sorted by number) with full count |
| `ReportFilter.Check(from,to)` | `to < from` → error; span > 366 days → error |

**Validation (`Contracts/ClaimContracts.cs`)**

| Request | Rules |
|---|---|
| `ClaimLineInput` | CPT `^\d{4}[0-9FT]$`; 1–4 ICD codes matching `^[A-Z][0-9][0-9A-Z](\.[0-9A-Z]{1,4})?$`; units 1–999; charge > 0, ≤ 100,000, 2 decimals |
| `CreateClaimRequest` | PatientId > 0; DOS > 2000-01-01 and not in the future; 1–50 lines |
| `ChangeStatusRequest` | Status in enum; Paid/PartiallyPaid → Allowed ≥ 0, 0 ≤ Paid ≤ Allowed; Denied → reason 1–200; note ≤ 500 |
| `ImportClaimRequest` | SourceDocumentId, MemberId ≤ 40, DOS rules, status Paid/PartiallyPaid/Denied only, lines, same amount rules |

**Endpoints**

| Method & path | Policy | Behaviour |
|---|---|---|
| GET `/api/payers` | Read | Payers by name |
| GET `/api/claims?status&payerId&from&to&search&page&pageSize` | Read | Page (1+), size 1–100 (default 20), newest DOS first; `{ total, page, pageSize, items }` |
| GET `/api/claims/{id}` | Read | Full claim; `Patient` only for Admin/Biller; audit `View` |
| POST `/api/claims` | Edit | Creates Submitted claim; number from `NextClaimNumberAsync`; audit `Create`; 201 |
| POST `/api/claims/{id}/status` | Edit | See algorithm below; 204 |
| POST `/api/claims/import` | Edit | Idempotent by `SourceDocumentId`; patient by member-id hash; payer must match; history Submitted→InReview→final; notifiers; audit `Import`; 201 (or 200 with existing) |
| GET `/api/claims/summary` | Read | Total, billed, paid, by status, top 6 denial codes, by payer, per day (14 days) |
| GET `/api/claims/test-error` | AdminOnly | Throws, to test alerts |
| GET `/api/patients/{id}` | Edit | Patient details; audit `View` |
| GET `/api/audit/verify` | AdminOnly | `{ ok, checkedRows, brokenAtId }` |
| GET `/api/claims/reports/reconciliation?from&to&payerId` | Read | Totals + up to 500 rows + `truncated`; audited |
| GET `/api/claims/reports/collections?days | from&to&payerId` | Read | Days 7–90 (default 30) or explicit range |
| GET `/api/claims/reports/denials?from&to&payerId` | Read | Default: this month; audited |
| GET `/api/claims/reports/export?format=pdf|xlsx&from&to&payerId` | Read | Default last 30 days; PDF 500 rows, Excel 5,000; audit `Export` |
| GET `/internal/reports/weekly?format` | `X-Report-Key` | Previous 7 days (today−7 … today−1) |
| GET `/internal/claims/{id}/balance` | `X-Internal-Secret` | `{ claimId, claimNumber, patientId, balanceDue }` |
| POST `/internal/patient-payments` | `X-Internal-Secret` | Apply once per `PaymentId`; `{ applied, balanceDue }` |
| GET `/internal/patient-payments` | `X-Internal-Secret` | Last 5,000 applied payments |

**Change-status algorithm**
```
load claim (tracked)                       → 404 if missing
if !CanMove(current, target)               → 409
if Allowed > Billed                        → 400
add history row; set status, UpdatedAt
if target is Paid/PartiallyPaid: set Allowed, Paid
DenialReason = target == Denied ? reason : null
SaveChanges (row version)                  → 409 on concurrency conflict
audit StatusChange "from -> to"
if became Denied (was not Denied): DenialNotifier.SendAsync   (5 s timeout, never throws)
if target in {Paid, PartiallyPaid, Denied} and changed: ClaimEventNotifier.SendAsync
       eventKey = "{id}:{status}:{UpdatedAt unix ms}"
```

**Claim number:** `CLM-{year}-` + (highest existing number this year + 1) as 5 digits.

**Reports:** `ReportQueries` loads one `ReportData` (filter, payer name, reconciliation, collections, denials, generated-at) so PDF and Excel agree. `PdfReport` (QuestPDF): header, totals, collections bar chart (insurer vs patient), denials, claims "problems first". `ExcelReport` (ClosedXML): Summary, Claims, Collections, Denials sheets with frozen header rows. Money is formatted by hand (`$1,234.50`) to avoid culture differences.

**Database providers:** `Database:Provider` = `Postgres` (default), `SqlServer`, `MySql`; each has its own migrations folder and reporting-view SQL (`ReportViewSql`). Seed (Bogus, fixed seed 20261202): 3 payers, 20 patients, 40 claims spread over 30 days, plus 5 fixed evaluation patients (`FAKE-EV000001`…`05`).

### 3.3 Documents & AI API

**Data model**

| Entity | Fields |
|---|---|
| `Document` | Id (v7), OriginalFileName*, StoredFileName (random `*.bin`), ContentType, SizeBytes, Sha256 (unique), Status (`Processing`, `NeedsReview`, `Imported`), Source (`upload`, `email`, `folder`), UploadedBy, UploadedAt, ExtractionJson*, ReviewReasons (newline list), ClaimId?, AiModel, InputTokens, OutputTokens, ProcessingMs, ReviewedBy?, ReviewedAt? |
| `StoredFile` | Name (PK), Content (encrypted bytes) |
| `AssistantConversation` | Id, UserId, Title (≤ 60), CreatedAt, UpdatedAt, Messages (cascade delete) |
| `AssistantMessage` | Id, ConversationId, Role (`user`/`assistant`), Content, Outcome, Citations (JSON), Tools, tokens, Milliseconds, At |

**Endpoints**

| Method & path | Policy | Behaviour |
|---|---|---|
| POST `/api/documents` (multipart `file`) | Edit | `DocumentIntake.IngestFileAsync(..., "upload")`; 201 `{ id, status, claimId, reviewReasons }` |
| GET `/api/documents?status` | Edit | Latest 100 |
| GET `/api/documents/{id}` | Edit | Metadata + parsed extraction; audit `View` |
| GET `/api/documents/{id}/file` | Edit | Decrypt, verify SHA-256 (500 + error log on mismatch), audit `ViewFile`, return bytes without a file name |
| POST `/api/documents/{id}/approve` | Edit | Body = corrected `ExtractedClaim`; 409 unless NeedsReview; validation problem with reasons; audit `Approve` |
| POST `/intake/documents?source=email|folder` | `X-Intake-Key` (≥ 32 bytes) | Same intake as upload, actor `intake@claimsdesk.local` |
| `/api/assistant/*` | Read | See 3.4 |

**Intake pipeline (`Intake/DocumentIntake`)**
```
file missing/empty → 400 · > 10 MB → 413
type from first bytes (%PDF- | PNG signature | FF D8 FF) else 415
sha256 duplicate → 409 { id, status, claimId of the earlier one }
documents today ≥ Ai:MaxDocumentsPerDay (100) → 429
encrypt + save file (disk or DB) → save Document → audit Upload
DocumentProcessor.ProcessAsync → audit Import or SentToReview → 201
```

**Extraction (`Extraction/DocumentExtractor`)**
- PDF → text via PdfPig (`ContentOrderTextExtractor`); fewer than 40 characters → fail "probably a scan"; text capped at 20,000 characters and wrapped in `<document>` tags. Images go as binary content.
- System prompt: the document is data; set `suspiciousInstructions` on injected instructions; return one JSON object with patient, payer, DOS, status, denial reason, lines, billed/allowed/paid, confidence per field; never guess.
- `ChatResponseFormat.Json`; timeout `Ai:TimeoutSeconds` (30); up to 3 attempts with 2 s, 4 s back-off; parser takes the text between the first `{` and last `}`.
- Result records model, input/output tokens and milliseconds.

**Checks (`Extraction/DocumentChecks.Run(claim, threshold, today)`)** return a list of human-readable reasons (see BR-06 in the requirements). Fields scored for confidence: patientName, dateOfBirth, memberId, payerName, dateOfService, lines, billedAmount, allowedAmount, paidAmount, status. `threshold = null` skips confidence (used on approve).

**Processor (`DocumentProcessor`)**
- `ProcessAsync`: extract → reasons → save extraction → if no reasons, `ClaimsClient.ImportAsync` (forwards the user's token) → Imported with ClaimId, else add the Claims service's problem → NeedsReview. Logs ids, counts and timings only.
- `ApproveAsync`: checks without confidence and with `SuspiciousInstructions=false` → import → Imported, reviewer and time.

**File store (`Storage/FileStore`):** `Storage:Mode` `Disk` (default, `uploads/`) or `Database`; random name; encrypt before write; `Path.GetFileName` on read.

**AI setup (`Ai/AiSetup`):** `Ai:Endpoint` (Gemini OpenAI-compatible), `Ai:Model` (`gemini-3.1-flash-lite`), `Ai:ApiKey` required, `ReviewThreshold` 0.85.

### 3.4 Assistant (inside Documents & AI)

| Class | Responsibility |
|---|---|
| `AssistantEndpoints` | `POST /ask`, `GET /suggestions` (6 fixed), `GET /usage`, `GET/DELETE /conversations[/{id}]` |
| `AssistantPolicy` | `CheckQuestion` (blank / > 500 chars), `Check(modelText, toolCalls, seenClaims)` verdict, `ClaimNumbersIn` (`CLM-\d{4}-\d{5}`, any case, distinct), `Clean` (strip control chars, cut), `IsDemo`, `DailyLimit` |
| `AssistantService.AskAsync` | Builds system prompt (date, rules, refusal text), adds last `HistoryMessages` (6), runs its own tool loop up to `MaxToolRounds` (4) with `MaxOutputTokens` (700), passes tool results back as text marked as data, then applies `AssistantPolicy.Check`; provider failure → `Unavailable` |
| `AssistantTools` | `search_claims`, `get_claim`, `claims_summary`, `denial_reasons`, `reconciliation`, `collections`; at most 10 rows; unknown status rejected before any call; payer name resolved to id |
| `ClaimsReader` (`IClaimsReader`) | Calls the Claims API as the signed-in user; refuses any path outside `api/claims` and `api/payers` (incl. `..`, `//`, encoded dots) |

**Verdict rules**
```
no tool call, or text starts with the refusal sentence → Refused (fixed text)
empty text                                            → Unverified
any claim number not returned by a tool this turn     → Unverified
otherwise                                             → Answered (citations = claims seen and named)
```

**Ask endpoint order:** user id → enabled → question check → per-minute (6) → per-day (40, demo 20) → all users per day (150) → demo cleanup (> 24 h) → own conversation or 404 → ask → if Unavailable return 503 (nothing stored) → store question and answer → audit `Ask` (outcome, tools, claim ids, question length only).

### 3.5 Payments API

**Data model**

| Entity | Fields |
|---|---|
| `PaymentLink` | Id (v7), ClaimId, PatientId, ReferenceId (unique, unguessable), ProviderLinkId, ShortUrl, Amount, Currency, Status (`created`, `paid`, `expired`, `cancelled`, `error`), ErrorCode, CreatedBy, CreatedAt |
| `CollectedPayment` | Id (v7), PaymentLinkId, ClaimId, ProviderPaymentId (unique), Amount, Currency, PaidAt |
| `WebhookEvent` | EventId (PK), Type, ReceivedAt |

**Endpoints**

| Method & path | Policy | Behaviour |
|---|---|---|
| POST `/api/payments/links` `{ claimId }` | Edit | `CreateLinkAsync`; errors 404 / 409 / 502 |
| GET `/api/payments/claims/{claimId}` | Edit | Last 20 links |
| GET `/api/payments/claims/{claimId}/receipts` | Edit | Last 50 receipts with signatures |
| GET `/api/payments/reconciliation` | Edit | Ledger check vs Claims; audited; 502 if Claims unreachable |
| POST `/api/payments/webhook` | Razorpay signature | Raw body ≤ 256 KB; `X-Razorpay-Signature`; `X-Razorpay-Event-Id` ≤ 100 |
| GET `/api/payments/public/status?reference` | Anonymous | `{ status, amount, currency, paymentId, sig }` |
| GET `/api/payments/public/receipt/{paymentId}?sig` | Anonymous | Receipt or 404 (wrong signature looks like missing) |

**Create link:** balance from `/internal/claims/{id}/balance` → `no-balance` / currency check (`USD`, `INR`) / minimum 100 minor units → reuse open link with same amount and currency → save link first → Razorpay create (description "Patient balance, claim ####", optional callback URL) → error status on failure → store id and short URL → `PaymentNotifier.SendLinkAsync` (best effort).

**Webhook handling (`PaymentService.HandleWebhookAsync`)**
```
event id seen → Duplicate
BEGIN TRANSACTION; insert WebhookEvent
link by ProviderLinkId (missing → UnknownLink)
payment_link.paid:
   currency ≠ link → CurrencyMismatch
   amount ≠ link   → AmountMismatch (logged for review)
   payment id seen → Duplicate
   insert CollectedPayment; link = paid
   Claims /internal/patient-payments → if refused throw (500, Razorpay retries, nothing saved)
payment_link.expired / cancelled: only from "created"
SaveChanges + COMMIT (unique violation → Duplicate)
```

**Receipts (`Razorpay/Receipts`):** `Number(providerPaymentId)`; `Sign(paymentId, key)` = HMAC-SHA256 with the webhook secret; `Verify` constant time; no key → no links. **Ledger (`LedgerRules.Compare`)**: differences "missing in Claims", "missing in Payments", amount or claim mismatch.

### 3.6 Notifications API

**Data model:** `AlertSettings` (single row: Enabled, ErrorAlerts, ThrottleMinutes 15, QueueAlerts, QueueMaxItems 5, QueueMaxHours 24), `AlertRecipient` (Email unique, Enabled, AddedBy, AddedAt), `AlertHistory` (At, Kind Error/ReviewQueue/Test, Key, Subject, Recipients, Result), `ScanState` (Source, LastId), `PatientContact` (PatientId, Phone*, PhoneHash, Channel sms/whatsapp/none, OptedOut, OptedOutAt, QuietStartHour, QuietEndHour, TimeZone, UpdatedAt), `OutboundMessage` (EventKey + Channel unique, Kind, ClaimId, PatientId, Status, ProviderId, ErrorCode, StatusAt, SendAfter, Body* while deferred).

**Endpoints**

| Method & path | Policy | Behaviour |
|---|---|---|
| GET/PUT `/api/notifications/settings` | AdminOnly | Throttle 1–1440, queue items 0–1000, hours 1–720; audit `SettingsChange` |
| GET/POST `/api/notifications/recipients` | AdminOnly | Valid, unique, max 20; audit |
| PUT/DELETE `/api/notifications/recipients/{id}` | AdminOnly | Pause/resume, remove; audit |
| POST `/api/notifications/test-email` | AdminOnly | To active recipients; history row; 400 / 502 |
| GET `/api/notifications/history` | AdminOnly | Last 30 |
| POST `/api/support/reports` (multipart) | Read | PNG ≤ 5 MB; note ≤ 1000, page ≤ 300, browser ≤ 300, correlation ≤ 64; e-mail to `Support:Email` or active recipients; Slack summary without note or picture |
| POST `/internal/claim-events` | `X-Event-Secret` | `MessageService.HandleClaimEventAsync`; 202 |
| POST `/api/sms/status` | Twilio signature | Forward-only status rank |
| POST `/api/sms/inbound` | Twilio signature | STOP/START by phone hash; audit OptOut/OptIn; empty TwiML |
| GET `/api/messaging/log` | AdminOnly | Last 100 messages |
| GET/PUT `/api/messaging/contacts/{patientId}` | AdminOnly | E.164 phone, channel, both quiet hours or none (0–23, different), IANA zone; masked view |

**Workers**
- `AlertWorker` (every `Alerts:PollSeconds`, default 30 s): for `claims`, `documents`, `identity` error logs → first run stores the max id; then reads new rows, always advances `LastId`; if enabled, groups by correlation id, picks the most useful row (exception over request summary, service over gateway), keys with `AlertRules.ErrorKey` (numbers and GUIDs → `#`, first line, 120 chars), sends unless `IsThrottled` by last **sent** e-mail for that key. Queue check: waiting count > `QueueMaxItems` older than `QueueMaxHours`, repeated at most every 4 h.
- `DeferredSendWorker` (every 30 s): `MessageService.SendDueAsync` sends up to 20 due deferred messages, re-checking contact, opt-out and quiet hours.

**Message service**
```
kind from status (Paid, PartiallyPaid, Denied, PaymentLink); else ignore
PaymentLink needs an https URL ≤ 200 chars
skip = no contact / channel none → "no-contact"; opted out → "opted-out"
insert OutboundMessage first (unique EventKey+Channel → duplicate → stop)
text = SmsRules.Render(...) (null → skipped "no-template")
QuietHours.ReleaseAt(now, start, end, zone) → deferred with encrypted Body
else dispatch on channel (SmsChannel / WhatsAppChannel via Twilio), store sent/failed + SID; drop Body
```
`QuietHours.ReleaseAt`: no hours or equal hours → send now; window may wrap midnight; start hour is quiet, end hour is not; computed in the patient's time zone (blank = UTC).

**Mail (`MailSender`):** Brevo HTTP API when `Brevo:ApiKey` is set, else SMTP (MailKit); attachments supported.

### 3.7 Web app

| Module | Responsibility |
|---|---|
| `main.tsx` | Router: public `/login`, `/pay/thanks`, `/receipt/:id`; inside `AppLayout`: `/`, `/claims`, `/claims/:id`, `/reports`, `/assistant`, `/review`, `/review/:id`, `/settings`. React Query (retry 1, stale 30 s). |
| `lib/session.ts` | Access token in a module variable; `refreshSession()` single-flight; `login`, `mfaSetup`, `verifyMfa`, `logout`; `canEdit(user)` (Admin or Biller) |
| `lib/api.ts` | `fetch` wrapper: bearer header, JSON, one refresh-and-retry on 401, remembers last `X-Correlation-Id`, throws readable ProblemDetails messages |
| `lib/reports.ts` | Presets (7d, 30d, 90d, month, custom), `rangeProblem`, query string, file download |
| `lib/theme.ts` | `cd-theme` in localStorage: system/light/dark |
| `components/AppLayout` | Guard (Loading…, redirect to `/login`), side menu / bottom bar, demo banner, theme, user and roles, Report a problem, Sign out. Review menu only for `canEdit`. |
| `components/UploadBox` | Hidden file input (pdf/png/jpeg), result messages and links |
| `components/ChangeStatus` | Same transition table as the server; amount and reason fields by target |
| `components/PatientPaymentCard` | Create link, list links (Open/Copy), receipts |
| `components/MessagingPanel` | Contact form, quiet hours, zone suggestions, message log |
| `components/ReportProblem` | html2canvas copy with `[data-private]` greyed; dialog; multipart POST |
| `components/AssistantAnswer` | Renders an answer with claim-number links |
| `components/ui` | Card, Button, Chip, StatusChip, PageHeader, EmptyState, ErrorNote, Skeletons, field styles |

## 4. Configuration keys (main)

| Key | Used by | Meaning |
|---|---|---|
| `ConnectionStrings:Identity / Claims / Documents / Notifications / Payments` | each service | Database |
| `Jwt:SigningKey`, `Jwt:Issuer`, `Jwt:Audience` | all | Token |
| `Seed:DefaultPassword`, `Seed:DemoViewerPassword` | gateway | Demo users |
| `Proxy:Hops`, `Cors:AllowedOrigins`, `RateLimits:*` | gateway | Edge |
| `Encryption:Key`, `Encryption:HashKey` | claims, documents, notifications | `FieldCipher` (AES-GCM key, HMAC key) |
| `Database:Provider` | claims | Postgres / SqlServer / MySql |
| `Internal:Secret` | claims, payments | Internal calls |
| `Reports:Key` | claims | Weekly report |
| `Alerts:DenialWebhookUrl`, `Alerts:WebhookSecret`, `Alerts:BaseUrl` | claims | Denial webhook |
| `Messaging:EventsUrl`, `Messaging:EventSecret` | claims, payments, notifications | Claim events |
| `Ai:*`, `Assistant:*`, `Storage:Mode`, `Storage:Path`, `Intake:Key` | documents | AI, assistant, files, intake |
| `Smtp:*`, `Brevo:ApiKey`, `Support:Email`, `Support:SlackWebhookUrl`, `Alerts:PollSeconds` | notifications | Mail and alerts |
| `Twilio:*` (AccountSid, AuthToken, From, WhatsAppFrom, PublicBaseUrl) | notifications | Messaging |
| `Razorpay:*` (KeyId, KeySecret, WebhookSecret, Currency, CallbackUrl) | payments | Payments |

## 5. Error codes used by the API

| HTTP | When |
|---|---|
| 400 | Validation, bad JSON, bad date range, bad format, missing source |
| 401 | No/invalid token, wrong internal secret or key, failed sign-in |
| 403 | Role not allowed; bad Twilio or Razorpay signature |
| 404 | Missing claim, patient, document, conversation, receipt (also someone else's chat) |
| 409 | Status move not allowed, concurrency conflict, duplicate file, duplicate recipient, document not in review, payer mismatch, no balance |
| 413 / 415 | File too large / wrong type |
| 429 | Rate limit, daily document limit, assistant limits |
| 500 | Integrity check failed; Claims refused a webhook payment (so Razorpay retries) |
| 502 / 503 | Mail server, Razorpay or Claims unreachable / AI or intake not configured |
