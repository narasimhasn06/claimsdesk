# ClaimsDesk

AI claims document automation for a medical billing team. Upload an explanation-of-benefits (EOB) PDF or image, AI turns it into checked claim fields, a person reviews the uncertain ones, a dashboard shows the numbers, and the team is alerted to errors and denials.

> **Fake data only.** Every patient, claim and document here is generated. Built to HIPAA Security Rule safeguards; not certified.

## Live demo
- Web: https://claimsdesk.narasimhasn.com
- Phase 2 walkthrough (4 min): https://youtu.be/Zo57JuzoX4Q
- Phase 1 walkthrough (4 min): https://youtu.be/K-hq3Y8hV0U
- Click **Try the demo (read-only)** on the sign-in page. It signs in as `demo@summitbilling.test`, a Viewer: it can browse the dashboard and claims but cannot see patient details or upload documents.
- The first click after a quiet period can take up to a minute while the free host wakes up.

## What it does
- Secure document upload (PDF, PNG, JPEG), encrypted at rest, integrity-checked on every read.
- AI extraction with guardrails: arithmetic and code checks, unknown-member detection, prompt-injection detection. Anything unsure goes to a review queue.
- Review screen: document beside the extracted fields; edit and approve.
- Claims list and detail, change status with history, dashboard charts (status, denial reasons, billed vs paid, daily volume).
- Roles (Admin, Biller, Viewer), MFA for Admin and Biller, audit log of every view and change.
- Error logging, configurable alert emails, and a "Report a problem" button that sends a masked screenshot to support.
- Reports with date-range and payer filters, PDF (with charts) and Excel export, and a weekly report e-mailed every Monday through n8n. Every export is audited.
- Patient messages by SMS or WhatsApp (Twilio) when a claim is paid or denied, on the channel each patient chose, outside their quiet hours, with STOP handling.
- Patient payments through Razorpay payment links: a signed, replay-safe webhook marks the payment on the claim, with signed receipts and a reconciliation report of billed against collected.
- An AI assistant for staff that answers billing questions from read-only claim lookups, cites the claim ids it used, and refuses anything off-topic.

## Measured results
Phase 1 (2026-12-06): extraction on the 15-document evaluation set: 100.0% field accuracy (180/180), 100.0% routing accuracy (15/15), median 1.8 s per document. On the live site, median 5.9 s from upload to saved claim; an error alert is sent about 18.5 s after the error is logged. Phase 2 (2026-12-10): assistant evaluation 15/15, 248 .NET tests and 5 end-to-end tests in CI on every push, and the Claims service tested on three databases. Details: [docs/measured-results.md](docs/measured-results.md) and the per-document table in [tests/eval/results.md](tests/eval/results.md).

## Architecture
![ClaimsDesk architecture](docs/architecture.svg)

React + Vite + Tailwind web app; ASP.NET Core gateway (sign-in, routing) in front of four services: Claims, Documents and AI, Notifications, Payments; EF Core on Postgres (the Claims service also runs on SQL Server and MySQL, each tested in CI; see [database portability](docs/database-portability.md)); Docker Compose locally; GitHub Actions for tests and deploys. Optional n8n flows for email and folder intake and denial alerts.

## Deployment
- Web: Vercel (`web/`). `web/vercel.json` rewrites `/api/*` to the API; if the API address changes, change it there first or sign-in returns 404.
- API: one Render web service, `claimsdesk-api-us` (Docker, free plan, health check `/health`), running the gateway and four services in one container (`deploy/render/`). **Render must stay in a US region:** Google's Gemini endpoint rejected calls from a Singapore server ("User location is not supported"); Oregon works.
- Database: Neon Postgres with SSL.
- CI: tests on every push; a push to `main` deploys the API through the `RENDER_DEPLOY_HOOK` secret only after tests pass. A cron-job.org ping to `/health` every 10 minutes keeps the free service awake.
- Alert and support email goes through the Brevo HTTP API (the free Render plan blocks SMTP).

## Tests and security checks
- Unit and integration tests (xUnit) run on Postgres; the Claims service's tests also run on SQL Server 2022 and MySQL 8.4.
- End-to-end tests (Playwright, `web/e2e`) start the whole app in Docker on a fresh database and sign in as Admin, Biller and Viewer, two-step sign-in included. They cover a status change, upload checks, report export, alert recipients and read-only access.
- Every push also fails on a known-vulnerable NuGet package (`Directory.Build.props`), a high-severity npm advisory (`npm audit`) or a secret anywhere in the git history (gitleaks). Dependabot opens weekly update pull requests, and GitHub push protection blocks known key formats.
- OWASP ZAP baseline scans of the live site: `docs/security/`.

## Known limits
- The free Render plan sleeps after inactivity. The keep-awake ping avoids it; if it stops, a cold start can take about a minute.
- The free Neon database also suspends after a few minutes without queries (the keep-awake ping doesn't query it). Waking takes a few seconds, so the first request after a quiet spell is slower. The hosted connection strings set `Timeout=60`, so a deploy that starts while the database is asleep waits for it instead of failing.
- Denial alerts to Telegram and Slack through n8n run locally only; `Alerts__DenialWebhookUrl` is unset in production. Error and review-queue alerts go by email.
- Alert emails may land in Junk until the sender domain is authenticated.
- AI extraction uses Google's Gemini through its OpenAI-compatible endpoint, which limits server regions.
- The demo uses Gemini's free tier, which Google drops first when it is busy (HTTP 503). Extraction and the assistant then say the AI is unavailable for a while; a paid key avoids this.
- A single request can occasionally trigger two alert emails.
- Sign-in and request limits count per visitor. Behind Render and Vercel the connection address changes on every request and `X-Forwarded-For` can be forged, so the gateway uses `X-Vercel-Forwarded-For` (set by Vercel) for traffic through the web app and `CF-Connecting-IP` (set by Cloudflare) for calls straight to the Render URL. A caller going straight to Render could still add its own `X-Vercel-Forwarded-For` to dodge the per-address limit; account lockout (5 wrong passwords) still applies, and accepting traffic only from Vercel would close that gap.
- Fake data only; not certified. No BAAs are signed with any vendor.
- Patient text messages (Twilio SMS) are built and tested, but the free Twilio trial rejects custom message bodies (error 572006), so no live text has been delivered. A paid Twilio account is needed. India has no two-way SMS, so STOP is tested with a signed simulated webhook (`scripts/simulate-stop.ps1`).
- WhatsApp is sandbox only: the join expires after 3 days, and free-form text works only within 24 hours of the patient's last message.
- The Twilio trial only accepts template sends (ContentSid), so custom message text is rejected on SMS (572006) and WhatsApp (21654); live delivery is untested.
- Payments run in Razorpay test mode only. Localhost can't receive webhooks, so the local run uses scripts/simulate-payment.ps1, a signed simulator.
- The thank-you page and the receipt link are public by design. They show only an amount, a date and a receipt number, and the receipt link is signed so it can't be guessed. Anyone who has a receipt link can open it, as with a bank receipt.
- The staff assistant (`/api/assistant`) answers read-only questions about claims through six fixed lookups, acting as the signed-in user. It can still misread a figure the lookup returned correctly, so staff should open the cited claim before acting. Every claim number in an answer must come from a lookup made for that question; anything else is withheld, and off-topic questions get a fixed refusal. Limits: 6 questions a minute and 40 a day per person, 150 a day in total. The public demo account has its own cap of 20 questions a day; because every visitor shares it, its chats are not listed and are deleted after a day.
- Gemini 3 attaches a signature to each tool call that the OpenAI-compatible .NET client drops, so the assistant runs its own tool loop and hands lookup results back to the model as text.
- The reconciliation report counts Razorpay test payments at face value whatever the test currency (USD or INR). A payment link that stays open after another link on the same claim is paid can still be paid, which overpays the claim; the report flags that as Check.
- A claim's status follows the insurer's payment, and its patient balance follows the patient's payments. So a claim can show "Partly paid" (the insurer paid part) while its patient payment box shows "Paid in full". Moving the claim to Paid automatically when the patient balance reaches zero is planned for Phase 3.
- PDFs are made with QuestPDF under its Community licence (free below US$1M yearly revenue); a larger client needs a paid licence.
- The Monday report e-mail runs in n8n on a local PC only; the hosted demo has the Download PDF and Download Excel buttons but no schedule.
- Production runs on Postgres. The Claims service also runs on SQL Server (2022 Developer edition, free for development and testing only) and MySQL 8.4, both tested locally and in CI. The other services are Postgres only. On MySQL, text comparisons are case-insensitive and a failed migration is not rolled back (MySQL schema changes are not transactional).

## Documentation
- [Project documentation](docs/README.md#project-documentation): requirements (use cases), HLD, LLD, unit and system test cases, user manual, and page-by-page flow diagrams
- [Walkthrough videos](videos/README.md): one narrated video per document (about 52 minutes in total)
- [HIPAA pack](docs/hipaa/): [safeguard checklist](docs/hipaa/safeguard-checklist.md), [risk analysis](docs/hipaa/risk-analysis.md), [vendor and BAA register](docs/hipaa/vendor-baa-register.md), [incident response](docs/hipaa/incident-response.md), [retention](docs/hipaa/retention.md)
- Security scans: [Phase 1](docs/security/zap-2026-12.md) and [Phase 2](docs/security/zap-day17.md)
- [Database portability](docs/database-portability.md): Claims on Postgres, SQL Server or MySQL, and the reporting views
- [Evaluation results](tests/eval/results.md) and the [assistant evaluation](tests/eval/assistant-results.md)
- [Case study](docs/case-studies/05-claimsdesk.md), narrated walkthroughs of [Phase 2](https://youtu.be/Zo57JuzoX4Q) and [Phase 1](https://youtu.be/K-hq3Y8hV0U), and three short screen recordings: [1/3 upload and review](https://www.loom.com/share/2d36dfd02e91444d8430498a262521f0), [2/3 dashboard, alerts, audit](https://www.loom.com/share/204dba1d133e4189ad4167ea0ed00948), [3/3 architecture and results](https://www.loom.com/share/7fc140f7249b4d2287b93c5c0f0a4ab6)

## Run it locally
```
copy .env.example .env      # then fill in the values
docker compose up -d --build
```
Web dev server: `cd web`, `npm install`, `npm run dev`. Tests: `dotnet test`.

## Phase 2 (shipped 2026-12-11)
SMS and WhatsApp messages with channel preferences and quiet hours, Razorpay patient payments with receipts and reconciliation, an AI assistant for staff, Reports v2 (filters, PDF and Excel export, Monday report e-mail), the Claims service on SQL Server and MySQL as well as Postgres, and hardening (end-to-end tests, dependency and secret scanning, a second ZAP scan, per-visitor sign-in limits).

## Coming next (Phase 3)
Billing depth: matching each EOB to its claim, per-line adjustment codes, a denial work queue, secondary billing (coordination of benefits), combined remittances split per claim, more payer EOB layouts for testing, and accounting export (CSV first, then QuickBooks). Also: moving a claim to Paid automatically when the patient balance reaches zero, and accepting API traffic only from Vercel.
