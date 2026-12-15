# ClaimsDesk: Requirements Specification (Use Case Format)

| Item | Value |
|---|---|
| Product | ClaimsDesk: AI claims document automation for a medical billing office |
| Client in the demo | Summit Billing Partners (fictional) |
| Version | Phase 1 and Phase 2 (shipped 2026-12-11) |
| Document | 01 of 07 in `docs/` |
| Related | [HLD](02-high-level-design.md), [LLD](03-low-level-design.md), [Unit tests](04-unit-test-cases.md), [System tests](05-system-test-cases.md), [User manual](06-user-manual.md), [Flow diagrams](07-system-flow-diagrams.md) |

> All data in ClaimsDesk is fake. The system is built to HIPAA Security Rule safeguards but is not certified.

---

## 1. Purpose and scope

ClaimsDesk turns insurance documents (explanations of benefits, EOBs) into checked claim records, routes uncertain ones to a person, and gives the billing team claims, reports, alerts, patient messages, patient payments and a read-only AI assistant.

**In scope (Phase 1 + 2):** sign-in with roles and two-step sign-in, document upload and AI extraction, review queue, claims list and detail, status changes, dashboard, reports and exports, weekly report e-mail, alert e-mails, problem reports, SMS/WhatsApp patient messages, Razorpay patient payments with receipts and reconciliation, AI assistant, audit log, n8n intake and denial alerts.

**Out of scope (Phase 3):** matching each EOB to an existing claim, per-line adjustment codes, denial work queue, secondary billing, combined remittances, accounting export, moving a claim to Paid automatically when the patient balance reaches zero.

## 2. Actors

| Actor | Type | Description |
|---|---|---|
| Admin | Primary, human | Full access. Manages alert settings, recipients and patient messaging contacts. Two-step sign-in required. |
| Biller | Primary, human | Works claims: uploads documents, reviews, changes status, creates payment links, sees patient details. Two-step sign-in required. |
| Viewer | Primary, human | Read-only: dashboard, claims (without patient details), reports, assistant. No documents. |
| Demo visitor | Primary, human | Public visitor signed in as the shared Viewer account `demo@summitbilling.test`. |
| Patient | Secondary, human | Receives texts, pays through a payment link, sees the thank-you page and receipt. Never signs in. |
| n8n | External system | Email and folder intake, weekly report e-mail, denial alerts to Telegram and Slack. |
| AI provider (Google Gemini) | External system | Reads documents and answers assistant questions through an OpenAI-compatible endpoint. |
| Razorpay | External system | Hosts payment links and sends signed webhooks. |
| Twilio | External system | Sends SMS/WhatsApp, calls back with delivery status and inbound STOP/START. |
| Brevo / SMTP | External system | Delivers alert and support e-mail. |
| Background workers | Internal system | Alert worker (every 30 s) and deferred-message worker in the Notifications service. |

## 3. Use case overview

| ID | Use case | Primary actor(s) |
|---|---|---|
| UC-01 | Sign in with e-mail and password | Admin, Biller, Viewer |
| UC-02 | Set up two-step sign-in (first sign-in) | Admin, Biller |
| UC-03 | Complete two-step sign-in with a code or recovery code | Admin, Biller |
| UC-04 | Try the read-only demo | Demo visitor |
| UC-05 | Stay signed in and sign out | All signed-in users |
| UC-06 | View the dashboard | All signed-in users |
| UC-07 | Search and filter claims | All signed-in users |
| UC-08 | View a claim | All signed-in users |
| UC-09 | Change a claim's status | Admin, Biller |
| UC-10 | Upload a claim document | Admin, Biller |
| UC-11 | Receive a document by e-mail or watched folder | n8n |
| UC-12 | Review and approve a flagged document | Admin, Biller |
| UC-13 | View reports | All signed-in users |
| UC-14 | Export a report as PDF or Excel | All signed-in users |
| UC-15 | Receive the weekly report e-mail | n8n |
| UC-16 | Check the payment ledgers | Admin, Biller |
| UC-17 | Create a patient payment link | Admin, Biller |
| UC-18 | Pay a balance and get a receipt | Patient |
| UC-19 | Record a payment from a Razorpay webhook | Razorpay |
| UC-20 | Ask the claims assistant | All signed-in users |
| UC-21 | Manage assistant chats | Admin, Biller, Viewer (not the demo account) |
| UC-22 | Configure alert e-mails | Admin |
| UC-23 | Manage alert recipients and send a test e-mail | Admin |
| UC-24 | Send error and review-queue alerts | Alert worker |
| UC-25 | Set a patient's message channel and quiet hours | Admin |
| UC-26 | Text the patient when a claim is paid or denied | Claims service, Notifications service |
| UC-27 | Handle STOP/START and delivery callbacks | Twilio |
| UC-28 | Report a problem with a screenshot | All signed-in users |
| UC-29 | Alert the team about a denial in Telegram and Slack | Claims service, n8n |
| UC-30 | Verify the audit log chain | Admin |
| UC-31 | Choose the colour theme | All signed-in users |

---

## 4. Use case specifications

### UC-01 Sign in with e-mail and password
- **Actors:** Admin, Biller, Viewer
- **Preconditions:** The user has an account. The account is not locked.
- **Trigger:** The user opens `/login` or any protected page while signed out.
- **Main flow:**
  1. The user enters e-mail and password and selects **Sign in**.
  2. The gateway checks the password (Identity, lockout on failure).
  3. If the user is a Viewer, the gateway issues a 15-minute access token and an 8-hour refresh cookie, writes a `Login` audit row, and the web app opens the Dashboard.
  4. If the user is an Admin or Biller, the gateway returns a 5-minute sign-in step token and continues at UC-02 (no authenticator yet) or UC-03.
- **Alternative / exception flows:**
  - A1 Unknown e-mail or wrong password: the same message "Invalid email or password, or the account is locked." is shown; a `LoginFailed` audit row is written.
  - A2 Fifth wrong attempt: the account locks for 15 minutes; `LoginLocked` is audited.
  - A3 More than 5 sign-in calls a minute from one visitor: HTTP 429.
  - A4 Break-glass account passes the password step: a warning is logged and `BreakGlassUsed` audited.
- **Postconditions:** The user has a session, or nothing changes and the failure is audited.
- **Business rules:** BR-01, BR-02, BR-03.

### UC-02 Set up two-step sign-in
- **Actors:** Admin, Biller
- **Preconditions:** UC-01 passed the password step; two-step sign-in is not yet on.
- **Main flow:**
  1. The web app asks for setup; the gateway creates (or reuses) an authenticator key and returns the key and an `otpauth://` link.
  2. The page shows a QR code and the key in text.
  3. The user scans it in an authenticator app and enters the 6-digit code.
  4. The gateway verifies it, turns two-step sign-in on, creates 8 recovery codes, audits `MfaEnabled`, and signs the user in.
  5. The page shows the recovery codes once; the user selects **I've saved them** and goes to the Dashboard.
- **Exceptions:** Expired step token (over 5 minutes): "This sign-in has expired. Start again." Wrong code: counted toward lockout, `MfaFailed` audited.

### UC-03 Complete two-step sign-in
- **Actors:** Admin, Biller
- **Preconditions:** UC-01 passed; two-step sign-in is on.
- **Main flow:** The user enters the 6-digit code; the gateway verifies it, resets the failure count, issues tokens and opens the Dashboard.
- **Alternative:** The user enters a recovery code instead; it works once.
- **Exceptions:** Wrong code → "That code didn't work. Check the time on your phone is set automatically and try again."; counts toward the 5-attempt lockout.

### UC-04 Try the read-only demo
- **Actor:** Demo visitor
- **Preconditions:** The web app was built with `VITE_DEMO_EMAIL` and `VITE_DEMO_PASSWORD`; the gateway seeded the demo user.
- **Main flow:** The visitor selects **Try the demo (read-only)**; the app signs in as the Viewer `demo@summitbilling.test` and opens the Dashboard.
- **Rules:** The demo account can never be locked out. It has Viewer rights only. Its assistant chats are not listed and are deleted after 24 hours; it gets at most 20 assistant questions a day.

### UC-05 Stay signed in and sign out
- **Main flow (refresh):** When an API call returns 401, the web app calls `/api/auth/refresh` once with the refresh cookie, gets a new access token and repeats the call. Each refresh rotates the refresh token; the session never runs past its original 8 hours.
- **Exception:** An already-used refresh token arrives → it is treated as stolen; every session of that user is revoked.
- **Sign out:** **Sign out** revokes all of the user's refresh tokens (every device), clears the cookie and writes a `Logout` audit row.

### UC-06 View the dashboard
- **Actors:** All signed-in users
- **Main flow:** The Dashboard shows tiles (Claims, Billed, Paid, Collected in 30 days, and for Admin/Biller Waiting for review) and charts: claims by status, top denial reasons (top 6 by code), billed vs paid by payer, claims received per day (14 days), collections by day (30 days), collected by payer (30 days).
- **Rules:** Viewers do not see the review tile. Denial reasons with the same code (for example "CO-16" and "co 16 Missing information") count as one.

### UC-07 Search and filter claims
- **Main flow:** The user opens **Claims**, optionally types part of a claim number, picks a payer, picks a status chip, and pages through results (20 a page, newest date of service first). Filters live in the address bar so the view can be shared or reloaded.
- **Alternative:** No match → "No claims match" with **Clear filters**.

### UC-08 View a claim
- **Main flow:** The user opens a claim and sees status, billed, allowed, paid, denial reason, patient balance, status history and service lines (CPT, ICD-10, units, charge).
- **Rules:** Admin and Biller see the patient's name, date of birth and member id; Viewers see "Patient details are hidden for your role." Every view is audited with or without patient details (BR-10).

### UC-09 Change a claim's status
- **Actors:** Admin, Biller
- **Preconditions:** The claim exists; the target status is allowed from the current one (BR-04).
- **Main flow:**
  1. On the claim, the user picks a new status. Only allowed next statuses are listed.
  2. For Paid / Partly paid the user enters allowed and paid amounts; for Denied a denial reason; an optional note.
  3. The Claims service validates, saves the change and a history row, and audits `StatusChange`.
  4. If the claim became Denied, the denial webhook (UC-29) fires. If it became Paid, Partly paid or Denied, the patient-message event (UC-26) fires.
- **Exceptions:** Not an allowed move → 409 "A claim can't move from X to Y."; allowed more than billed → 400; paid more than allowed → validation error; someone else saved first → 409 "Someone else changed this claim. Reload it and try again."

### UC-10 Upload a claim document
- **Actors:** Admin, Biller
- **Main flow:**
  1. On **Review**, the user selects **Choose a file** and picks a PDF, PNG or JPEG.
  2. The Documents service checks size (up to 10 MB), real file type (first bytes), duplicates (SHA-256) and the daily limit (100 documents).
  3. The file is encrypted and stored; an `Upload` audit row is written.
  4. The AI reads the document (text of a PDF, or the image) and returns the claim fields with a confidence per field.
  5. The checks run (BR-06). If nothing is wrong, the claim is imported into the Claims service and the user sees "Clean document: saved as a claim" with a link to it.
  6. Otherwise the document goes to the review queue with its reasons and the user sees **Review it now**.
- **Exceptions:** Wrong type → 415; too large → 413; uploaded before → 409 with a link to the earlier document; daily limit → 429; scanned PDF without text, AI down after 3 tries, or invalid AI answer → sent to review with the reason; no patient with that member id or payer mismatch → sent to review with the Claims service's reason.

### UC-11 Receive a document by e-mail or watched folder
- **Actor:** n8n
- **Main flow:** n8n reads an attachment from the intake mailbox (IMAP) or a new file in the `intake/` folder and posts it to the internal `/intake/documents?source=email|folder` endpoint with the `X-Intake-Key` header. Processing is the same as UC-10 from step 2; the uploader is recorded as `intake:email` or `intake:folder`.
- **Exceptions:** Key shorter than 32 bytes configured → 503; wrong key → 401; missing source → 400.

### UC-12 Review and approve a flagged document
- **Actors:** Admin, Biller
- **Main flow:**
  1. The user opens **Review** (default tab: Needs review) and selects a document.
  2. The page shows the original document beside the extracted fields; fields with low AI confidence are marked **Check this**; the reasons are listed under "Why this needs a person".
  3. The user corrects patient, plan, dates, service lines (add/remove), status, denial reason and amounts (with **Use line total** to fill billed).
  4. The user selects **Approve and create claim**.
  5. The checks run again without confidence; the claim is imported; the document becomes Imported with reviewer and time; `Approve` is audited.
- **Exceptions:** Checks still fail → the reasons are shown and nothing is saved; document not in Needs review → 409; file fails its integrity check → "This file failed its integrity check and can't be shown."

### UC-13 View reports
- **Main flow:** On **Reports** the user picks a range (Last 7, 30, 90 days, This month, Custom dates) and a payer. The page shows reconciliation tiles and a table (state chips Check, Patient owes, Settled, Denied, Pending, filterable), money collected by payment date (insurers vs patients), and denials by reason code with their claims.
- **Rules:** Range at most one year; "to" not before "from". The table shows at most 500 claims and says when it is cut.

### UC-14 Export a report
- **Main flow:** The user selects **PDF** or **Excel**; the file for the same filters downloads (`claimsdesk-report-<from>-to-<to>.pdf|xlsx`). The export is audited.
- **Rules:** The PDF holds charts and the first 500 claims; the Excel file has four sheets (Summary, Claims, Collections, Denials) and up to 5,000 claims.

### UC-15 Receive the weekly report e-mail
- **Actor:** n8n (schedule)
- **Main flow:** Every Monday n8n calls `/internal/reports/weekly` with `X-Report-Key`, gets the PDF of the previous 7 days and e-mails it.
- **Exceptions:** Wrong key → 401; unknown format → 400. Runs on the local stack only.

### UC-16 Check the payment ledgers
- **Actors:** Admin, Biller
- **Main flow:** On Reports, the ledger card compares every payment the Payments service collected with every payment the Claims service applied and shows **Matched** or each difference (missing in Claims, missing in Payments, different amount or claim).

### UC-17 Create a patient payment link
- **Actors:** Admin, Biller
- **Preconditions:** The claim has a patient balance (BR-07) of at least 1.00.
- **Main flow:**
  1. On the claim, the user selects the create-link button in **Patient payment**.
  2. The Payments service asks the Claims service for the balance (the amount never comes from the browser).
  3. If an open link for the same balance exists, it is reused; otherwise a link is saved, created at Razorpay, and its short URL stored.
  4. A payment-link text is sent to the patient (UC-26) when configured. `PaymentLink` is audited.
  5. The card lists links (Open, Copy) and receipts (Open receipt).
- **Exceptions:** No balance or below 1.00 → 409; unknown claim → 404; payments not configured or provider error → 502 with the reason.

### UC-18 Pay a balance and get a receipt
- **Actor:** Patient
- **Main flow:** The patient opens the link, pays on Razorpay, and returns to `/pay/thanks?reference=…`. The page polls the status; when paid it shows "Thank you, your payment was received" and **View your receipt**. The receipt page shows receipt number, date, "Patient balance" and amount, with **Print or save as PDF**.
- **Alternatives:** Not confirmed yet → "Confirming your payment with the bank…" then "We have not had the confirmation yet… please do not pay a second time."; expired or cancelled → "This payment link is no longer active."; bad receipt signature → "This receipt link is not valid."

### UC-19 Record a payment from a Razorpay webhook
- **Actor:** Razorpay
- **Main flow:** Razorpay posts `payment_link.paid`. The Payments service checks the size (256 KB), the HMAC signature, the event id (once only), the link, the currency and the amount; records the payment; marks the link paid; and applies it to the claim through the Claims service (once per payment id). All in one transaction.
- **Alternatives:** `payment_link.expired` / `cancelled` → link status changes only if still open. Duplicate event or payment → no change. Unknown link, currency or amount mismatch → not applied, logged for review. Claims service refuses → 500 so Razorpay retries.

### UC-20 Ask the claims assistant
- **Actors:** All signed-in users
- **Main flow:**
  1. The user types a question (or picks a suggestion) on **Assistant**.
  2. Limits are checked (BR-09).
  3. The model is given six read-only lookups (search claims, get claim, claims summary, denial reasons, reconciliation, collections) that run as the signed-in user.
  4. The answer is shown only if at least one lookup ran and every claim number in it came from a lookup this turn. Cited claims become links.
  5. The question and answer are saved; an `Ask` audit row records outcome, tools and claim ids, never the question text.
- **Alternatives:** Off-topic → fixed refusal (chip "Off topic"); invented claim number or empty answer → "I couldn't verify that answer…" (chip "Not verified"); AI down → 503 "The assistant isn't available right now." and nothing is stored.

### UC-21 Manage assistant chats
- **Main flow:** The user sees Recent chats (up to 30), opens one, deletes one, or starts **New chat**. Users only ever see their own chats; another user's id looks like a missing one.
- **Rule:** The demo account has no chat list.

### UC-22 Configure alert e-mails
- **Actor:** Admin
- **Main flow:** On **Settings**, the Admin turns alert e-mails on/off, system-error alerts on/off with a throttle (1–1440 minutes), and review-queue alerts on/off with "more than N documents (0–1000) waiting longer than H hours (1–720)", then **Save changes**. Changes apply at the next check (within a minute). `SettingsChange` is audited.
- **Rule:** Non-admins see "Settings are for admins".

### UC-23 Manage alert recipients and send a test e-mail
- **Actor:** Admin
- **Main flow:** Add an e-mail (validated, unique, at most 20), pause/resume, remove, or **Send a test email** to all active recipients. Recent alerts (last 30) show kind, subject, recipients and result.
- **Exceptions:** Duplicate → 409; no active recipient for the test → 400; mail server refuses → 502 with the reason.

### UC-24 Send error and review-queue alerts
- **Actor:** Alert worker
- **Main flow:** Every 30 seconds the worker reads new rows from the error logs of the claims, documents and identity schemas, groups them per request, keys them by service and message (numbers and ids removed), and e-mails each key at most once per throttle window. It also e-mails when more than the set number of documents have waited longer than the set hours, repeating at most every 4 hours.
- **Rules:** A first look at a log starts from now (no flood of old errors). Rows are read even while alerts are off, so turning them on does not replay the past.

### UC-25 Set a patient's message channel and quiet hours
- **Actor:** Admin
- **Main flow:** In **Patient messages** (Settings), the Admin enters a patient id, phone in international format, channel (SMS, WhatsApp, No messages), optional quiet hours (0–23) and a time zone, then **Save**. The phone is stored encrypted and shown masked (last 2 digits). A new number clears a previous STOP; the same number keeps it. The card also lists the last 100 messages and their status.

### UC-26 Text the patient when a claim is paid or denied
- **Actors:** Claims service → Notifications service → Twilio
- **Main flow:** On a real change to Paid, Partly paid or Denied (and on a new payment link) the Claims/Payments service posts an event (ids, status, balance; no names). The Notifications service stores one row per event key and channel, skips patients without a contact, with "No messages" or opted out, renders a minimal text (last 4 of the claim number, amount), defers it during quiet hours, otherwise sends it.
- **Rules:** BR-11. A retried event never sends twice. A deferred text is sent when the window ends, re-checking opt-out and quiet hours.

### UC-27 Handle STOP/START and delivery callbacks
- **Actor:** Twilio
- **Main flow:** Twilio's signature is checked on every callback. Delivery status moves forward only (queued → sending → sent → delivered → read; failed/undelivered recorded). An inbound STOP word opts the number out; START opts it back in; both are audited.

### UC-28 Report a problem
- **Actors:** All signed-in users
- **Main flow:** The user selects the report button in the header. The browser takes a picture of the page with patient areas covered by grey boxes, shows it, and the user adds an optional note and selects **Send report**. Support gets an e-mail with the screenshot, page, browser and last correlation id; Slack gets a short notice when configured. The user sees the report id.
- **Exceptions:** Screenshot missing, over 5 MB, or not PNG → validation error.

### UC-29 Alert the team about a denial
- **Main flow:** When a claim becomes Denied (status change or import), the Claims service posts claim id, number, payer, reason and a link to the n8n webhook with `X-Webhook-Secret`; n8n sends a Telegram message and a Slack message. No patient data is sent. A delivery failure never blocks saving the claim.

### UC-30 Verify the audit log chain
- **Actor:** Admin (API)
- **Main flow:** `GET /api/audit/verify` recomputes the hash chain of the Claims audit log and returns `ok`, rows checked and the first broken id.

### UC-31 Choose the colour theme
- **Main flow:** The header theme selector offers System, Light and Dark; the choice is kept in the browser.

---

## 5. Business rules

| ID | Rule |
|---|---|
| BR-01 | Passwords are at least 12 characters with a non-alphanumeric character. E-mails are unique. |
| BR-02 | 5 failed password or code attempts lock an account for 15 minutes. The demo account cannot be locked. |
| BR-03 | Admin and Biller must use two-step sign-in (authenticator app); Viewers sign in with a password. |
| BR-04 | Allowed status moves: Submitted → In review, Denied; In review → Paid, Partly paid, Denied; Partly paid → Paid, In review; Denied → In review; Paid → none. |
| BR-05 | Claim numbers are `CLM-<year>-<5 digits>`, one sequence per year. Billed = sum of units × charge per line. |
| BR-06 | A document goes to review if any of these hold: hidden instructions found; member id, patient name or date of service missing; date of service in the future; birth date not before service date; no lines; bad CPT (`^\d{4}[0-9FT]$`) or ICD-10 code; missing units or charge; lines don't add up to billed (±0.01); allowed > billed; status amounts inconsistent (Paid needs paid = allowed; Partly paid needs 0 < paid < allowed; Denied needs paid = 0 and a reason); status not Paid/Partly paid/Denied; any field confidence below 0.85. |
| BR-07 | Patient balance = max(0, allowed − insurer paid − patient paid) for Paid or Partly paid claims with an allowed amount; otherwise there is no balance. |
| BR-08 | Reconciliation state: Denied; Pending (Submitted, In review); Check (paid without allowed, or the parts don't add up); Patient owes (open balance > 0); otherwise Settled. |
| BR-09 | Assistant limits: question up to 500 characters; 6 questions a minute and 40 a day per person; 150 a day in total; 20 a day for the demo account. |
| BR-10 | Minimum necessary: Viewers never see patient identity or documents; patient texts carry only the last 4 characters of the claim number and an amount; webhooks and events carry ids only. |
| BR-11 | Patient texts go only on the patient's chosen channel, never to an opted-out number, and wait out the patient's quiet hours in their time zone. |
| BR-12 | Payment amounts come from the Claims service, never the caller. A payment is applied once per provider payment id. Minimum 1.00; currencies USD or INR. |
| BR-13 | Every view of a claim, patient, document, file or report and every change is written to a hash-chained audit log. |

## 6. Non-functional requirements

| ID | Category | Requirement |
|---|---|---|
| NFR-01 | Security | All API routes need a valid JWT except health, sign-in, Twilio and Razorpay callbacks and the two public payment pages. Internal endpoints (`/internal/*`, `/intake/*`) are not routed by the gateway and need a shared secret compared in constant time. |
| NFR-02 | Security | Patient names, birth dates, member ids, phone numbers, original file names and AI extractions are encrypted at rest (AES-GCM field cipher); lookups use HMAC hashes. Stored files are encrypted and SHA-256 checked on every read. |
| NFR-03 | Security | Access token kept in memory only (never localStorage); refresh token in an HttpOnly, Secure, SameSite=Strict cookie scoped to `/api/auth`. |
| NFR-04 | Security | Security headers on every API response (nosniff, frame DENY, no-referrer, CSP `default-src 'none'`, `Cache-Control: no-store`, HSTS outside development) and a strict CSP on the web app. |
| NFR-05 | Abuse control | 5 sign-in calls and 120 requests a minute per visitor; per-visitor address from `X-Vercel-Forwarded-For` or `CF-Connecting-IP`. |
| NFR-06 | Performance | Extraction median under 2 s per document on the evaluation set (measured 1.8 s); upload to saved claim median about 6 s on the hosted demo. |
| NFR-07 | Accuracy | Extraction field accuracy and routing accuracy measured on a 15-document set (measured 180/180 and 15/15); assistant evaluation 15/15. |
| NFR-08 | Reliability | Optimistic concurrency on claims; idempotent payment application, webhooks and patient messages; AI calls retried up to 3 times with a 30 s timeout. |
| NFR-09 | Observability | Every request carries an `X-Correlation-Id`; errors are logged to each schema's `error_log`; alert e-mails on errors. |
| NFR-10 | Portability | The Claims service runs on Postgres (production), SQL Server 2022 and MySQL 8.4, each with its own migrations and tested in CI. |
| NFR-11 | Usability | Responsive layout (side menu on desktop, bottom bar on mobile), light/dark theme, accessible labels on fields and charts. |
| NFR-12 | Quality gates | Every push builds, runs .NET tests, end-to-end tests, `npm audit` (high), vulnerable-NuGet check and gitleaks; deploy only after tests pass. |

## 7. Traceability

| Use case | Design (LLD section) | Unit tests | System tests |
|---|---|---|---|
| UC-01–05 | 3.1 Gateway | UT-GW-* | ST-AUTH-* |
| UC-06–09, UC-30 | 3.2 Claims | UT-CLM-* | ST-DASH-*, ST-CLM-* |
| UC-10–12 | 3.3 Documents | UT-DOC-* | ST-DOC-* |
| UC-13–16 | 3.2 Claims (reports), 3.5 Payments | UT-RPT-*, UT-PAY-* | ST-RPT-* |
| UC-17–19 | 3.5 Payments | UT-PAY-* | ST-PAY-* |
| UC-20–21 | 3.4 Assistant | UT-AST-* | ST-AST-* |
| UC-22–28 | 3.6 Notifications | UT-NTF-* | ST-SET-*, ST-MSG-*, ST-SUP-* |
| UC-29 | 3.2 Claims notifiers | — | ST-N8N-* |
| UC-31 | 3.7 Web app | — | ST-UI-* |
