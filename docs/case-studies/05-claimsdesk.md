# ClaimsDesk Case Study: AI Claims Document Automation

Dec 6, 2026 · Narasimha Murthy SN

## The problem

Medical billing teams still type claim details from explanation-of-benefits (EOB) paperwork by hand. It is slow, a single wrong digit costs money, and nobody can show who changed what. ClaimsDesk turns an uploaded EOB into a checked claim: AI reads the document, automatic checks decide whether it can be trusted, a person reviews the uncertain ones, and a dashboard and alerts keep the team informed.

**Live demo:** https://claimsdesk-iota.vercel.app (click "Try the demo (read-only)"). All data is fake. Built to HIPAA Security Rule safeguards; not certified.

**Built in 7 days** as a full-stack showcase: React front end, ASP.NET Core microservices, Postgres, Docker, CI/CD, and AI integration with clear limits on what the AI may do.

## Approach

**Let AI read, let code decide.** The AI only extracts fields from the document. Plain code then checks the result before anything is saved: the line items must add up to the billed total, procedure and diagnosis codes must be valid, the member id must exist, denied claims need a reason, and the document must not contain text that tries to instruct the AI. Anything that fails, or that the model is unsure about, goes to a review queue instead of being saved.

**A person stays in the loop.** The review screen shows the document beside the extracted fields. A reviewer edits and approves, and the approval is audited.

**Measured, not assumed.** A fixed evaluation set of 15 generated EOBs (clean PDFs, two scanned images, a totals mismatch, an unknown member and a prompt-injection attempt) is scored on every significant change, field by field.

**Stack.** React, Vite and Tailwind on the front end; ASP.NET Core Web APIs with EF Core; Postgres; Docker; GitHub Actions. The AI model is switchable by configuration (Gemini by default, Claude supported).

## Architecture

![ClaimsDesk architecture](../architecture.svg)

Browser, then a gateway, then three services, then one Postgres database (a separate schema per service).

- **Web app (Vercel):** React single-page app; `/api/*` is rewritten to the API.
- **Gateway (ASP.NET Core):** sign-in, MFA, JWT validation, rate limiting, and routing to the services. The only part reachable from the internet.
- **Claims service:** claims, patients, status history, dashboard summary, encrypted patient fields.
- **Documents and AI service:** upload, storage, AI extraction, checks, review queue, evaluation set.
- **Notifications service:** error and review-queue alerts, recipient settings, support reports.
- **Postgres (Neon):** one database, separate schemas for identity, claims, documents and notifications.
- **Delivery:** GitHub Actions runs the tests, then deploys the API to Render through a deploy hook; Vercel deploys the web app. Locally everything runs with Docker Compose, with an optional n8n for email and folder intake.

On the free hosting plan the gateway and the three services run in one container, so the demo has a single cold start while the code and the local setup stay true microservices.

## Results

Measured on 2026-12-06 on the final build.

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

How to read these: the evaluation set is generated fake documents, so the accuracy shows the pipeline works on clean and deliberately tricky inputs, not that it would hit 100% on messy real scans. Upload to saved is server time from file received to claim saved, including the AI call, the checks, encryption and the database write.

## What went wrong, and how it was fixed

**The AI worked locally and failed live.** After deploying to a Singapore server, every extraction failed. Google's Gemini endpoint answered 400 "User location is not supported" for that server region. Fix: move the API to a new Render service in Oregon, repoint the web rewrite, deploy hook and keep-awake ping, and write the rule "Render must stay in a US region" into the README. Lesson: a third-party API can limit where your server runs, and a green local test says nothing about it.

**The alert that never sent.** The error-alert email worker ran without errors but sent nothing. The cause was a loop with an empty body, so the list of alerts to send was never filled. Fixed and verified live; a related fix, with new tests, means a failed send no longer counts toward the 15-minute throttle, so it is retried instead of silenced.

**Email on a host that blocks SMTP.** Render's free plan blocks SMTP. Alert and support email now goes through Brevo's HTTP API, with SMTP kept for local testing.

**A disk that disappears.** Render's free disk is wiped on restart, so uploaded files and the data-protection keys moved into the database, still encrypted.

**Failures made visible.** The documents that failed during the Singapore outage sat in the review queue with a clear "The AI service didn't answer. A person needs to key it in." message instead of vanishing, which is the behaviour a billing team needs.

## Security and HIPAA safeguards

ClaimsDesk is **built to HIPAA Security Rule safeguards**. It is not certified (there is no official HIPAA certification) and it holds fake data only.

- **Access:** roles (Admin, Biller, Viewer) with minimum access; viewers never see patient details; automatic sign-out after 15 minutes idle; a locked, audited break-glass admin.
- **Authentication:** 12+ character passwords, lockout after 5 failures, login rate limiting, authenticator-app MFA for Admin and Biller.
- **Audit:** an append-only log of views and changes, hash-chained so edits show.
- **Integrity and encryption:** SHA-256 checked every time a document is read; patient identifiers, files, file names and AI results encrypted at rest.
- **Minimum necessary:** the AI receives only the document; logs, alerts and support screenshots carry ids, never patient details, and on-screen personal data is masked before a screenshot.
- **Evidence:** a passive OWASP ZAP baseline scan of the live web app and API (0 failures, warnings reviewed), four manual checks (role enforcement, fake-PDF rejection, lockout, no stack traces), and a HIPAA pack in the repo: safeguard checklist, risk analysis, vendor register, incident response and retention (see [docs/hipaa](../hipaa)).

## Known limits

Stated plainly, because a demo that hides its limits is not a demo you can trust.

- The free Render plan sleeps when idle. A keep-awake ping every 10 minutes avoids it; if the ping stops, a cold start takes about a minute.
- Denial alerts to Telegram and Slack run through n8n locally only. On the live site, error and review-queue alerts go by email.
- Alert emails can land in Junk until the sender domain is authenticated.
- AI extraction uses Google's Gemini through an OpenAI-compatible endpoint, which limits the server regions that can call it.
- Fake data only. No vendor agreements (BAAs) are signed, and real patient data would need them, paid hosting and a formal assessment first.

## Phase 2 (coming next)

SMS and WhatsApp intake, a payment gateway, an AI assistant for billing questions, PDF and Excel export, and scheduled report emails.

## Phase 3 (after that)

Billing depth: matching each EOB to its claim, per-line adjustment codes, a denial work queue, secondary billing, combined remittances, a multi-payer test set, and accounting export (CSV first, then QuickBooks).

**Links:** live demo https://claimsdesk-iota.vercel.app, source https://github.com/narasimhasn06/claimsdesk.

**Watch it:** [4-minute narrated walkthrough](https://youtu.be/K-hq3Y8hV0U), or three short screen recordings: [1/3 Upload, AI extraction and review](https://www.loom.com/share/2d36dfd02e91444d8430498a262521f0), [2/3 Dashboard, denial alerts and audit trail](https://www.loom.com/share/204dba1d133e4189ad4167ea0ed00948), [3/3 Architecture, results and what's next](https://www.loom.com/share/7fc140f7249b4d2287b93c5c0f0a4ab6).
