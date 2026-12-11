# ClaimsDesk Case Study: AI Claims Document Automation

Dec 6, 2026, updated Dec 11, 2026 for Phase 2 · Narasimha Murthy SN

## The problem

Medical billing teams still type claim details from explanation-of-benefits (EOB) paperwork by hand. It is slow, a single wrong digit costs money, and nobody can show who changed what. ClaimsDesk turns an uploaded EOB into a checked claim: AI reads the document, automatic checks decide whether it can be trusted, a person reviews the uncertain ones, and a dashboard and alerts keep the team informed.

**Live demo:** https://claimsdesk-iota.vercel.app (click "Try the demo (read-only)"). All data is fake. Built to HIPAA Security Rule safeguards; not certified.

**Phase 1 built in 7 days, Phase 2 in 11 more**, as a full-stack showcase: React front end, ASP.NET Core microservices, Postgres, Docker, CI/CD, and AI integration with clear limits on what the AI may do.

## Approach

**Let AI read, let code decide.** The AI only extracts fields from the document. Plain code then checks the result before anything is saved: the line items must add up to the billed total, procedure and diagnosis codes must be valid, the member id must exist, denied claims need a reason, and the document must not contain text that tries to instruct the AI. Anything that fails, or that the model is unsure about, goes to a review queue instead of being saved.

**A person stays in the loop.** The review screen shows the document beside the extracted fields. A reviewer edits and approves, and the approval is audited.

**Measured, not assumed.** A fixed evaluation set of 15 generated EOBs (clean PDFs, two scanned images, a totals mismatch, an unknown member and a prompt-injection attempt) is scored on every significant change, field by field.

**Stack.** React, Vite and Tailwind on the front end; ASP.NET Core Web APIs with EF Core; Postgres; Docker; GitHub Actions. The AI model is switchable by configuration (Gemini by default, Claude supported).

## Architecture

![ClaimsDesk architecture](../architecture.svg)

Browser, then a gateway, then four services, then one Postgres database (a separate schema per service).

- **Web app (Vercel):** React single-page app; `/api/*` is rewritten to the API.
- **Gateway (ASP.NET Core):** sign-in, MFA, JWT validation, rate limiting, and routing to the services. The only part reachable from the internet.
- **Claims service:** claims, patients, status history, dashboard summary, encrypted patient fields.
- **Documents and AI service:** upload, storage, AI extraction, checks, review queue, evaluation set, and the staff assistant.
- **Notifications service:** error and review-queue alerts, recipient settings, support reports, and patient SMS and WhatsApp through Twilio.
- **Payments service (Phase 2):** Razorpay payment links, the signed webhook, receipts and the reconciliation report.
- **Postgres (Neon):** one database, separate schemas for identity, claims, documents, notifications and payments. The Claims service also runs on SQL Server and MySQL, each tested in CI.
- **Delivery:** GitHub Actions runs the tests, then deploys the API to Render through a deploy hook; Vercel deploys the web app. Locally everything runs with Docker Compose, with an optional n8n for email and folder intake.

On the free hosting plan the gateway and the four services run in one container, so the demo has a single cold start while the code and the local setup stay true microservices.

## Results

Phase 1, measured on 2026-12-06.

| Measure | Result |
| --- | --- |
| Field accuracy (15 documents, 180 fields) | 100.0% (180/180) |
| Routing accuracy (auto vs review) | 100.0% (15/15) |
| Share sent to review | 20% (3 of 15, all intended) |
| Median AI extraction time | 1.8 s (2.0 s on the first run, Dec 3) |
| Median upload to saved claim, live site | 5.9 s (5 uploads, range 5.1 to 15.6 s) |
| Error alert sent after the error is logged | 18.5 s (worker checks every 30 s) |
| Automated tests | 68 passing (all four test projects), run on every push |
| Security scan (OWASP ZAP baseline) | 0 failures; warnings reviewed and accepted |

Phase 2, measured on 2026-12-10.

| Measure | Result |
| --- | --- |
| AI assistant evaluation (10 billing questions with cited claim ids, 5 off-topic refused) | 15/15 |
| Live test payment (Razorpay test mode) | Applied once by the signed webhook; a replay is ignored |
| Automated tests | 248 .NET tests plus 5 Playwright end-to-end tests, run on every push |
| Databases tested in CI for the Claims service | 3 (Postgres, SQL Server 2022, MySQL 8.4) |
| Security scan (OWASP ZAP baseline, second run) | 0 failures; 8 warnings reviewed and accepted |
| Sign-in limit, live | 5 wrong passwords get 401, then 429 |

How to read these: the evaluation set is generated fake documents, so the accuracy shows the pipeline works on clean and deliberately tricky inputs, not that it would hit 100% on messy real scans. Upload to saved is server time from file received to claim saved, including the AI call, the checks, encryption and the database write.

## What went wrong, and how it was fixed

**The AI worked locally and failed live.** After deploying to a Singapore server, every extraction failed. Google's Gemini endpoint answered 400 "User location is not supported" for that server region. Fix: move the API to a new Render service in Oregon, repoint the web rewrite, deploy hook and keep-awake ping, and write the rule "Render must stay in a US region" into the README. Lesson: a third-party API can limit where your server runs, and a green local test says nothing about it.

**The alert that never sent.** The error-alert email worker ran without errors but sent nothing. The cause was a loop with an empty body, so the list of alerts to send was never filled. Fixed and verified live; a related fix, with new tests, means a failed send no longer counts toward the 15-minute throttle, so it is retried instead of silenced.

**Email on a host that blocks SMTP.** Render's free plan blocks SMTP. Alert and support email now goes through Brevo's HTTP API, with SMTP kept for local testing.

**A disk that disappears.** Render's free disk is wiped on restart, so uploaded files and the data-protection keys moved into the database, still encrypted.

**The rate limit that never fired.** Behind Vercel and Render, the sign-in limit never triggered on the live site: each request arrived from a different Cloudflare address, so every attempt counted as a new visitor. A temporary header log showed which headers carry the real visitor. The gateway now keys on `X-Vercel-Forwarded-For`, which Vercel overwrites so it can't be forged, and on `CF-Connecting-IP` for direct calls. Live result: five 401s, then 429.

**A database that falls asleep.** Neon's free tier suspends when idle, and two deploys timed out connecting at startup. The hosted connection strings now wait up to 60 seconds (`Timeout=60`).

**Text messages on a trial account.** The Twilio trial accepts only template messages, so custom SMS and WhatsApp texts are rejected. The sending code, channel choice and quiet hours are tested, and STOP is proved with a correctly signed simulated webhook; live delivery needs a paid account.

**Failures made visible.** The documents that failed during the Singapore outage sat in the review queue with a clear "The AI service didn't answer. A person needs to key it in." message instead of vanishing, which is the behaviour a billing team needs.

## Security and HIPAA safeguards

ClaimsDesk is **built to HIPAA Security Rule safeguards**. It is not certified (there is no official HIPAA certification) and it holds fake data only.

- **Access:** roles (Admin, Biller, Viewer) with minimum access; viewers never see patient details; automatic sign-out after 15 minutes idle; a locked, audited break-glass admin.
- **Authentication:** 12+ character passwords, lockout after 5 failures, per-visitor login rate limiting, authenticator-app MFA for Admin and Biller.
- **Audit:** an append-only log of views and changes, hash-chained so edits show.
- **Integrity and encryption:** SHA-256 checked every time a document is read; patient identifiers, files, file names and AI results encrypted at rest.
- **Minimum necessary:** the AI receives only the document; logs, alerts and support screenshots carry ids, never patient details, and on-screen personal data is masked before a screenshot.
- **Evidence:** two passive OWASP ZAP baseline scans of the live web app and API (0 failures, warnings reviewed), end-to-end tests, dependency and secret scanning on every push, four manual checks (role enforcement, fake-PDF rejection, lockout, no stack traces), and a HIPAA pack in the repo: safeguard checklist, risk analysis, vendor register, incident response and retention (see [docs/hipaa](../hipaa)).

## Known limits

Stated plainly, because a demo that hides its limits is not a demo you can trust.

- The free Render plan sleeps when idle. A keep-awake ping every 10 minutes avoids it; if the ping stops, a cold start takes about a minute.
- Denial alerts to Telegram and Slack run through n8n locally only. On the live site, error and review-queue alerts go by email.
- Alert emails can land in Junk until the sender domain is authenticated.
- AI extraction uses Google's Gemini through an OpenAI-compatible endpoint, which limits the server regions that can call it.
- Patient texts are tested on a Twilio trial, which rejects custom message bodies, so live SMS and WhatsApp delivery needs a paid account.
- Payments run in Razorpay test mode only.
- The demo uses Gemini's free tier, which Google drops first when busy; the AI then reports itself unavailable for a while.
- The Monday report e-mail runs in n8n on a local PC only; the hosted demo has the PDF and Excel downloads.
- Fake data only. No vendor agreements (BAAs) are signed, and real patient data would need them, paid hosting and a formal assessment first.

## Phase 2: what was added

**Patient messages.** When a claim is paid or denied, the patient gets an SMS or WhatsApp message through Twilio, on the channel they chose. Messages that fall in their quiet hours wait and go out later, each event is sent once, and STOP turns messages off.

**Patient payments.** Staff send a Razorpay payment link for the patient's balance. A signed webhook records the payment on the claim exactly once, the patient gets a signed receipt, and a reconciliation report compares billed against collected.

**AI assistant for staff.** Billing questions are answered from six read-only claim lookups, run as the signed-in user. Every claim number in an answer must come from a lookup, and off-topic questions get a fixed refusal. Evaluation: 15/15.

**Reports v2.** Date-range and payer filters, PDF and Excel export, and a Monday report e-mail through n8n.

**Three databases.** The Claims service runs on Postgres, SQL Server or MySQL by configuration, with its own migrations and reporting views for each, and CI tests all three.

**Hardening.** Playwright end-to-end tests on a fresh stack, NuGet and npm vulnerability checks, gitleaks secret scanning, Dependabot, a second ZAP scan, and per-visitor sign-in limits.

## Phase 3 (after that)

Billing depth: matching each EOB to its claim, per-line adjustment codes, a denial work queue, secondary billing, combined remittances, a multi-payer test set, accounting export (CSV first, then QuickBooks), moving a claim to Paid automatically when the patient balance reaches zero, and accepting API traffic only from Vercel.

**Links:** live demo https://claimsdesk-iota.vercel.app, source https://github.com/narasimhasn06/claimsdesk.

**Watch it:** [Phase 2 walkthrough](https://youtu.be/Zo57JuzoX4Q) (4 min), [Phase 1 walkthrough](https://youtu.be/K-hq3Y8hV0U) (4 min), or three short screen recordings: [1/3 Upload, AI extraction and review](https://www.loom.com/share/2d36dfd02e91444d8430498a262521f0), [2/3 Dashboard, denial alerts and audit trail](https://www.loom.com/share/204dba1d133e4189ad4167ea0ed00948), [3/3 Architecture, results and what's next](https://www.loom.com/share/7fc140f7249b4d2287b93c5c0f0a4ab6).
