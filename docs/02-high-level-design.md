# ClaimsDesk: High-Level Design (HLD)

| Item | Value |
|---|---|
| Document | 02 of 07 in `docs/` |
| Scope | Phase 1 and Phase 2 as in the repository |
| Related | [Requirements](01-requirements-use-cases.md), [LLD](03-low-level-design.md), [Flow diagrams](07-system-flow-diagrams.md), [architecture.svg](architecture.svg) |

---

## 1. Architecture overview

ClaimsDesk is a single-page web app in front of an API gateway and four small ASP.NET Core services. Each service owns its own schema in one Postgres database. External services (AI, payments, messaging, e-mail, n8n) are reached only by the service that needs them.

```mermaid
flowchart LR
    subgraph Users
        STAFF["Staff browser<br/>Admin · Biller · Viewer"]
        PAT["Patient browser / phone"]
    end

    subgraph Vercel
        WEB["Web app<br/>React 19 + Vite + Tailwind<br/>/api/* rewritten to the gateway"]
    end

    subgraph "Render container (claimsdesk-api-us)"
        GW["Gateway :PORT<br/>ASP.NET Core + YARP<br/>sign-in, MFA, JWT, rate limits"]
        CL["Claims API :8081<br/>claims, patients, reports, audit"]
        DOC["Documents & AI API :8082<br/>upload, extraction, review, assistant"]
        NTF["Notifications API :8083<br/>alerts, support, SMS/WhatsApp"]
        PAY["Payments API :8084<br/>Razorpay links, webhook, receipts"]
    end

    DB[("Neon Postgres<br/>schemas: identity, claims,<br/>documents, notifications, payments")]

    subgraph External
        AI["Google Gemini<br/>OpenAI-compatible API"]
        RZP["Razorpay"]
        TW["Twilio SMS / WhatsApp"]
        MAIL["Brevo API / SMTP"]
        N8N["n8n (local)<br/>intake, weekly report, denial alerts"]
        TG["Telegram / Slack"]
    end

    STAFF --> WEB --> GW
    PAT --> WEB
    PAT --> RZP
    GW --> CL & DOC & NTF & PAY
    CL & DOC & NTF & PAY & GW --> DB
    DOC --> CL
    PAY --> CL
    CL --> NTF
    PAY --> NTF
    DOC --> AI
    PAY --> RZP
    RZP -- signed webhook --> GW
    NTF --> TW
    TW -- signed callbacks --> GW
    NTF --> MAIL
    N8N -- intake key --> DOC
    N8N -- report key --> CL
    CL -- denial webhook --> N8N --> TG
```

## 2. Components

| Component | Technology | Responsibility | Owns data |
|---|---|---|---|
| Web app (`web/`) | React 19, React Router 8, TanStack Query 5, Tailwind 4, Recharts, html2canvas-pro, qrcode.react | All screens; token in memory; one silent refresh on 401; screenshots for problem reports | Theme choice (localStorage) |
| Gateway (`gateway/`) | ASP.NET Core 10, ASP.NET Identity, YARP reverse proxy, Data Protection | Sign-in, two-step sign-in, JWT issue/refresh/logout, rate limits, security headers, CORS, routing `/api/*` to services | `identity` schema: users, roles, refresh tokens, data-protection keys |
| Claims API (`services/claims`) | ASP.NET Core minimal APIs, EF Core (Npgsql / SqlServer / MySQL), FluentValidation, QuestPDF, ClosedXML, Bogus seed | Payers, patients, claims, status machine, dashboard summary, reports and exports, internal balance/payment endpoints, audit verify | `claims` schema: payers, patients, claims, claim lines, status history, patient payments, reporting views |
| Documents & AI API (`services/documents-ai`) | EF Core, Microsoft.Extensions.AI, OpenAI .NET client, PdfPig | Upload and intake, encrypted file store, AI extraction, checks, import to Claims, review/approve, assistant | `documents` schema: documents, stored files, assistant conversations and messages |
| Notifications API (`services/notifications`) | EF Core, MailKit, Brevo HTTP, Twilio SDK, background services | Alert settings/recipients/history, error and queue alerts, problem reports, patient contacts, SMS/WhatsApp, quiet hours, Twilio callbacks | `notifications` schema: settings, recipients, history, scan state, contacts, messages |
| Payments API (`services/payments`) | EF Core, Razorpay REST | Payment links, webhook, receipts, thank-you status, ledger check | `payments` schema: links, payments, webhook events |
| Shared library (`shared/`) | .NET class library | JWT setup and policies, roles, audit log with hash chain, error handling (ProblemDetails), correlation id, Serilog + DB error sink, field cipher, status labels, validation filter | `audit_log`, `error_log` tables in every schema |
| n8n (`n8n/`) | n8n workflows (JSON) | Intake from e-mail and folder, weekly report e-mail, denial alerts | — |

## 3. Deployment view

```mermaid
flowchart TB
    subgraph "Local (Docker Compose)"
        L1["postgres:17 :5433"]
        L2["gateway :8080"]
        L3["claims / documents / notifications / payments APIs"]
        L4["mailpit :8025 (catches e-mail)"]
        L5["greenmail :3025 (test IMAP inbox)"]
        L6["n8n :5679"]
        L7["Vite dev server (web)"]
    end
    subgraph "Hosted"
        H1["Vercel: claimsdesk.narasimhasn.com"]
        H2["Render (Oregon, Docker, free plan):<br/>one container runs gateway + 4 services<br/>via deploy/render/start.sh"]
        H3["Neon Postgres (SSL)"]
        H4["cron-job.org pings /health every 10 min"]
    end
    H1 -- "/api/*" --> H2 --> H3
    H4 --> H2
```

- **Hosting choices:** Render must stay in a US region (Gemini rejects some regions). The free plan blocks SMTP, so e-mail goes through the Brevo HTTP API. Files are kept in the database (`Storage:Mode=Database`) because the free disk is wiped on restart.
- **CI/CD (GitHub Actions):** build and test .NET (Postgres; Claims also on SQL Server and MySQL), lint/build/audit the web app, end-to-end tests with Playwright on a fresh Docker stack, gitleaks secret scan, then deploy through the Render deploy hook only after tests pass.

## 4. Request routing

| Path | Routed to | Gateway policy |
|---|---|---|
| `/api/auth/*` | Gateway itself | Anonymous for login/MFA/refresh/logout; `me` needs a token |
| `/api/claims/*`, `/api/payers/*`, `/api/patients/*`, `/api/audit/*` | Claims | Token required |
| `/api/documents/*`, `/api/assistant/*` | Documents & AI | Token required |
| `/api/notifications/*`, `/api/support/*`, `/api/messaging/*` | Notifications | Token required |
| `/api/sms/*` | Notifications | Anonymous (Twilio signature checked in the service) |
| `/api/payments/webhook` (POST) | Payments | Anonymous (Razorpay signature checked) |
| `/api/payments/public/*` (GET) | Payments | Anonymous (reference id or receipt signature) |
| `/api/payments/*` | Payments | Token required |
| `/internal/*`, `/intake/*` | Not routed | Reachable only inside the container/network with a shared secret |
| `/health` | Gateway | Anonymous |

Each service validates the same JWT again and applies its own role policy: **Read** (Admin, Biller, Viewer), **Edit** (Admin, Biller), **AdminOnly**.

## 5. Key flows (summary)

1. **Sign-in:** password → (Admin/Biller) authenticator code → JWT (15 min) in memory + refresh cookie (8 h, rotated).
2. **Document to claim:** upload/intake → type, size, duplicate, quota checks → encrypt and store → AI extraction → rule checks → import to Claims (or review queue) → audit.
3. **Review:** person corrects fields beside the original → checks again → import → document Imported.
4. **Claim outcome:** status change → history + audit → denial webhook to n8n → claim event to Notifications → SMS/WhatsApp (respecting contact, opt-out, quiet hours).
5. **Patient payment:** staff creates link (balance from Claims) → Razorpay → patient pays → signed webhook → Payments records → Claims applies (idempotent) → thank-you page → signed receipt.
6. **Assistant:** question → limits → model with six read-only lookups (as the user) → grounding check → answer with citations → stored and audited.
7. **Alerts:** worker reads error logs and review queue every 30 s → throttled e-mails.

Detailed diagrams for every page and background flow are in [07-system-flow-diagrams.md](07-system-flow-diagrams.md).

## 6. Data architecture

```mermaid
erDiagram
    PAYER ||--o{ PATIENT : covers
    PAYER ||--o{ CLAIM : pays
    PATIENT ||--o{ CLAIM : has
    CLAIM ||--|{ CLAIM_LINE : contains
    CLAIM ||--o{ STATUS_CHANGE : history
    CLAIM ||--o{ PATIENT_PAYMENT : "applied payments"
    DOCUMENT |o--o| CLAIM : "imports (by ClaimId / SourceDocumentId)"
    PAYMENT_LINK ||--o{ COLLECTED_PAYMENT : "paid through"
    PAYMENT_LINK }o--|| CLAIM : "for (ClaimId)"
    PATIENT_CONTACT |o--|| PATIENT : "same PatientId"
    OUTBOUND_MESSAGE }o--|| CLAIM : "about (ClaimId)"
    ASSISTANT_CONVERSATION ||--|{ ASSISTANT_MESSAGE : contains
```

- Cross-service links are plain ids (`ClaimId`, `PatientId`); there are no foreign keys across schemas, and each service reaches another only through its API.
- **Personal data** lives only in `claims.patients` (encrypted), `notifications.patient_contacts` (phone encrypted) and documents (file and extraction encrypted). Events, webhooks, logs and audit rows carry ids only.
- **Reporting views** (`claims` schema) give one row per claim without patient columns, for SQL reporting on all three databases.

## 7. Security architecture

| Concern | Design |
|---|---|
| Authentication | ASP.NET Identity; password policy 12+ chars; lockout 5 tries / 15 min; TOTP two-step sign-in for Admin and Biller with 8 one-time recovery codes; break-glass Admin account locked for 100 years and audited if used. |
| Tokens | HS256 JWT (issuer `claimsdesk`, audience `claimsdesk-api`, 15 min, 30 s skew). Refresh tokens stored as SHA-256 hashes, rotated on use, reuse revokes all sessions, session capped at 8 h. |
| Authorisation | Role policies in every service; minimum-necessary responses (patient block hidden from Viewers; documents and patients Edit-only; messaging and alert settings Admin-only). |
| Data at rest | AES-GCM field encryption for PHI columns and files; HMAC-SHA256 hashes for member id and phone lookups; SHA-256 integrity check on every file read. |
| Integrity of logs | Audit rows chained by hash (`PrevHash` → `Hash`) under a database lock; `/api/audit/verify` recomputes the chain. |
| Service-to-service | Shared secrets in headers (`X-Internal-Secret`, `X-Event-Secret`, `X-Intake-Key`, `X-Report-Key`, `X-Webhook-Secret`) compared in constant time; internal paths not routed by the gateway. |
| Third-party callbacks | Razorpay HMAC over the raw body plus event-id de-duplication; Twilio request signature validated against the configured public URL. |
| AI safety | Documents are data, not instructions; injection attempts are flagged and routed to review. Assistant can only call six read-only lookups, answers must cite claims returned this turn, patient identity never reaches the model. |
| Abuse | Per-visitor rate limits; daily document quota (100); assistant quotas. |
| Web | Strict CSP, HSTS, no-referrer, no caching of API responses, access token never in storage, screenshots mask `[data-private]` areas in the browser. |
| Supply chain | Dependabot, vulnerable-package build failure, `npm audit`, gitleaks, OWASP ZAP baseline scans (`docs/security/`). |

## 8. Cross-cutting concerns

- **Errors:** every service returns RFC 7807 ProblemDetails with a correlation id; unhandled errors are logged with Serilog to the console and to the schema's `error_log`.
- **Correlation:** `X-Correlation-Id` is set on every response; the web app remembers the last one and attaches it to problem reports.
- **Validation:** FluentValidation through an endpoint filter for claim create/status/import; hand-written checks elsewhere.
- **Concurrency:** optimistic concurrency on claims (`xmin` on Postgres); unique indexes make payments, webhook events and messages idempotent.
- **Configuration:** `appsettings.json` plus environment variables (`.env.example` lists them); secrets never committed.

## 9. Non-functional design decisions

| Need | Decision |
|---|---|
| Low cost | Free tiers: Vercel, Render (single container), Neon, Gemini, Razorpay test mode, Twilio trial. |
| Cold starts | Health ping every 10 minutes; DB connection timeout 60 s. |
| Region limit of the AI | Render Oregon. |
| Database choice by client | Claims service supports Postgres, SQL Server, MySQL via `Database:Provider`. |
| Auditability (HIPAA) | Hash-chained audit, integrity checks, encryption, minimum necessary, HIPAA document pack in `docs/hipaa/`. |

## 10. Known limits

See the README "Known limits" section. The main ones: free hosting sleeps; Twilio trial cannot deliver custom texts; WhatsApp is sandbox only; payments are Razorpay test mode; n8n flows (intake, Monday report, denial alerts) run on the local stack only; the claim does not move to Paid automatically when the patient pays in full (Phase 3).
