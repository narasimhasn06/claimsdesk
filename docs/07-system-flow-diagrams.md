# ClaimsDesk: System Flow Diagrams (page by page) and Architecture

| Item | Value |
|---|---|
| Document | 07 of 07 in `docs/` |
| Format | Mermaid diagrams; they render on GitHub and in most Markdown viewers |
| Related | [HLD](02-high-level-design.md), [LLD](03-low-level-design.md), [User manual](06-user-manual.md), [architecture.svg](architecture.svg) |

Contents
1. Overall system architecture
2. Navigation map: start to end
3. Page-by-page flows (Login → Sign out, plus the two public patient pages)
4. Background and integration flows
5. State diagrams

---

## 1. Overall system architecture

### 1.1 Layered view

```mermaid
flowchart TB
    subgraph L1["Presentation"]
        W1["Staff pages: Login, Dashboard, Claims, Claim detail,<br/>Review queue, Review document, Reports, Assistant, Settings"]
        W2["Public patient pages: Thank you, Receipt"]
    end
    subgraph L2["Edge"]
        V["Vercel: static app + rewrite /api/* → gateway<br/>CSP, HSTS"]
        G["Gateway (ASP.NET Core + YARP)<br/>sign-in · two-step · JWT · refresh cookie<br/>rate limits · security headers · routing"]
    end
    subgraph L3["Services"]
        C["Claims API"]
        D["Documents & AI API"]
        N["Notifications API<br/>+ AlertWorker + DeferredSendWorker"]
        P["Payments API"]
    end
    subgraph L4["Data"]
        DB[("Postgres<br/>identity · claims · documents · notifications · payments<br/>each with audit_log + error_log")]
    end
    subgraph L5["External"]
        AI["Gemini"]
        RZ["Razorpay"]
        TW["Twilio"]
        EM["Brevo / SMTP"]
        N8["n8n → Telegram, Slack, IMAP, folder"]
    end
    W1 & W2 --> V --> G
    G --> C & D & N & P
    C & D & N & P & G --> DB
    D -- "import claim (user token)" --> C
    D -- "assistant lookups (user token)" --> C
    P -- "balance / apply payment (X-Internal-Secret)" --> C
    C -- "claim event (X-Event-Secret)" --> N
    P -- "payment-link event" --> N
    D --> AI
    P --> RZ
    N --> TW
    N --> EM
    C -- "denial webhook" --> N8
    N8 -- "intake (X-Intake-Key)" --> D
    N8 -- "weekly report (X-Report-Key)" --> C
    RZ -- "signed webhook" --> G
    TW -- "signed callbacks" --> G
```

### 1.2 Request path through the stack

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser (React)
    participant V as Vercel
    participant G as Gateway
    participant S as Service (e.g. Claims)
    participant DB as Postgres
    B->>V: GET /api/claims (Bearer access token)
    V->>G: rewrite to Render
    G->>G: correlation id · rate limit · validate JWT · route match
    G->>S: proxy request (same JWT)
    S->>S: validate JWT again · role policy (Read/Edit/Admin)
    S->>DB: EF Core query
    DB-->>S: rows (PHI decrypted only if allowed)
    S->>DB: audit row (hash-chained) when data is viewed or changed
    S-->>G: JSON / ProblemDetails
    G-->>B: response + X-Correlation-Id + security headers
```

### 1.3 Deployment

```mermaid
flowchart LR
    U["Users"] --> VC["Vercel<br/>claimsdesk.narasimhasn.com"]
    VC -- "/api/*" --> R
    subgraph R["Render web service claimsdesk-api-us (Oregon, Docker)"]
        GW["gateway :PORT"] --> S1["claims :8081"]
        GW --> S2["documents :8082"]
        GW --> S3["notifications :8083"]
        GW --> S4["payments :8084"]
    end
    R --> NEON[("Neon Postgres")]
    CRON["cron-job.org every 10 min"] -- "/health" --> R
    GH["GitHub Actions<br/>tests → deploy hook"] --> R
```

---

## 2. Navigation map: start to end

```mermaid
flowchart TD
    START(["Open ClaimsDesk"]) --> AUTH{"Signed in?"}
    AUTH -- No --> LOGIN["/login<br/>Login page"]
    AUTH -- Yes --> DASH
    LOGIN -- "Viewer / demo" --> DASH["/ Dashboard"]
    LOGIN -- "Admin / Biller" --> MFA["Two-step: setup or code"] --> DASH
    DASH --> CLAIMS["/claims Claims list"]
    DASH --> REPORTS["/reports Reports"]
    DASH --> ASSIST["/assistant Assistant"]
    DASH --> REVIEWQ["/review Review queue<br/>(Admin, Biller)"]
    DASH --> SETTINGS["/settings Settings"]
    CLAIMS --> DETAIL["/claims/:id Claim detail"]
    REPORTS --> DETAIL
    ASSIST -- "cited claim link" --> DETAIL
    REVIEWQ --> REVIEW["/review/:id Review document"]
    REVIEWQ -- "clean upload" --> DETAIL
    REVIEW -- "approved" --> DETAIL
    DETAIL -- "payment link sent to patient" --> PAYEXT["Razorpay payment page"]
    PAYEXT --> THANKS["/pay/thanks Thank you (public)"]
    THANKS --> RECEIPT["/receipt/:id Receipt (public)"]
    DETAIL -- "Open receipt" --> RECEIPT
    DASH & CLAIMS & DETAIL & REPORTS & ASSIST & REVIEWQ & REVIEW & SETTINGS -.-> PROBLEM["Report a problem dialog"]
    DASH & CLAIMS & DETAIL & REPORTS & ASSIST & REVIEWQ & REVIEW & SETTINGS -.-> OUT["Sign out"] --> LOGIN
```

---

## 3. Page-by-page flows

### 3.1 Login page (`/login`)

```mermaid
flowchart TD
    A["Login page"] --> B{"Already signed in?"}
    B -- Yes --> Z["Redirect to Dashboard"]
    B -- No --> C["Enter email + password → Sign in<br/>or Try the demo"]
    C --> D["POST /api/auth/login"]
    D --> E{"Password OK?"}
    E -- "No (unknown / wrong / locked / 429)" --> F["Show error · audit LoginFailed or LoginLocked"] --> C
    E -- Yes --> G{"Role"}
    G -- Viewer --> H["Tokens: access (memory) + refresh cookie<br/>audit Login"] --> Z
    G -- "Admin / Biller" --> I{"Two-step already on?"}
    I -- No --> J["POST /mfa/setup → QR code + key"] --> K["Enter 6-digit code → POST /mfa/verify"]
    K -- OK --> L["Two-step on · 8 recovery codes shown<br/>audit MfaEnabled + Login"] --> M["I've saved them"] --> Z
    I -- Yes --> N["Enter code or recovery code → POST /mfa/verify"]
    N -- OK --> H
    K & N -- "Wrong code" --> O["Error · counts to lockout · audit MfaFailed"] --> I
    K & N -- "Step older than 5 min" --> P["This sign-in has expired. Start again."] --> C
```

```mermaid
sequenceDiagram
    autonumber
    actor U as Biller
    participant W as Web app
    participant G as Gateway
    participant ID as Identity DB
    U->>W: email + password
    W->>G: POST /api/auth/login
    G->>ID: find user, check password (lockout on failure)
    G-->>W: { mfaRequired: true, mfaToken (5 min) }
    U->>W: 6-digit code
    W->>G: POST /api/auth/mfa/verify { mfaToken, code }
    G->>ID: verify TOTP, reset failures
    G->>ID: save refresh token (SHA-256 hash, 8 h)
    G-->>W: { accessToken (15 min), user } + Set-Cookie cd_refresh (HttpOnly, Secure, Strict, /api/auth)
    W-->>U: Dashboard
```

### 3.2 App shell and guard (every signed-in page)

```mermaid
flowchart TD
    A["Open a protected page"] --> B{"Session ready?"}
    B -- "Not yet" --> C["Loading… (tries POST /api/auth/refresh with cookie)"] --> B
    B -- "No user" --> D["Redirect to /login"]
    B -- "User" --> E["Layout: menu by role, theme, name · roles,<br/>Report a problem, Sign out"]
    E --> F["Page loads data with api()"]
    F --> G{"401?"}
    G -- No --> H["Render page"]
    G -- Yes --> I["Refresh once (single-flight)"]
    I -- "New token" --> F
    I -- "Refused (expired / reused / locked)" --> D
```

### 3.3 Dashboard (`/`)

```mermaid
flowchart TD
    A["Dashboard"] --> B["GET /api/claims/summary"]
    A --> C["GET /api/claims/reports/collections?days=30"]
    A --> D{"Admin or Biller?"}
    D -- Yes --> E["GET /api/documents?status=NeedsReview → 'Waiting for review' tile"]
    D -- No --> F["No review tile"]
    B --> G["Tiles: Claims, Billed, Paid<br/>Charts: by status · top denial codes · billed vs paid by payer · received per day (14 d)"]
    C --> H["Tile: Collected 30 days<br/>Charts: collections by day · collected by payer"]
    G & H & E --> I{"User action"}
    I -- "Claims tile" --> J["/claims"]
    I -- "Collected tile" --> K["/reports"]
    I -- "Waiting tile" --> L["/review"]
```

### 3.4 Claims list (`/claims`)

```mermaid
flowchart TD
    A["Claims page"] --> B["Read filters from the address:<br/>search, payerId, status, page"]
    B --> C["GET /api/payers (cached 10 min)"]
    B --> D["GET /api/claims?status&payerId&search&page&pageSize=20"]
    D --> E{"Any rows?"}
    E -- No --> F["'No claims match' → Clear filters"] --> B
    E -- Yes --> G["Table (desktop) / cards (phone)<br/>claim · payer · service date · billed · paid · status"]
    G --> H{"Action"}
    H -- "Type search / pick payer / status chip" --> I["Update address (page = 1)"] --> B
    H -- "Previous / Next" --> J["Update page"] --> B
    H -- "Select claim" --> K["/claims/:id"]
```

### 3.5 Claim detail (`/claims/:id`)

```mermaid
flowchart TD
    A["Claim detail"] --> B["GET /api/claims/:id<br/>(audit View, with or without patient)"]
    B --> C{"404?"}
    C -- Yes --> X["Error note"]
    C -- No --> D["Header: number, payer, service date, status chip<br/>Stats: billed, allowed, paid, denial reason, balance"]
    D --> E{"Admin or Biller?"}
    E -- No --> F["Patient: 'hidden for your role'<br/>Status history · Service lines"]
    E -- Yes --> G["Patient block (data-private)<br/>Status history · Service lines"]
    G --> H["Change status card"]
    G --> P["Patient payment card"]
    H --> H1["Pick allowed next status"] --> H2{"Target"}
    H2 -- "Paid / Partly paid" --> H3["Allowed + Paid amounts"]
    H2 -- Denied --> H4["Denial reason"]
    H2 -- "In review" --> H5["Note only"]
    H3 & H4 & H5 --> H6["POST /api/claims/:id/status"]
    H6 -- "204" --> H7["Reload claim + history"]
    H6 -- "400 / 409" --> H8["Show message (not allowed, amounts, someone else changed it)"]
    P --> P1["GET /api/payments/claims/:id + /receipts"]
    P1 --> P2{"Balance > 0?"}
    P2 -- Yes --> P3["Send payment link → POST /api/payments/links"] --> P4["Link listed: Open · Copy link"]
    P2 -- "0 and patient paid" --> P5["Paid in full"]
    P1 --> P6["Receipts → Open receipt (/receipt/:id?sig=…)"]
```

```mermaid
sequenceDiagram
    autonumber
    actor U as Biller
    participant W as Web
    participant C as Claims API
    participant N8 as n8n
    participant N as Notifications API
    U->>W: Save status = Denied, reason CO-16
    W->>C: POST /api/claims/42/status
    C->>C: CanMove? validate · add history · save (row version)
    C->>C: audit StatusChange
    C-)N8: claim.denied webhook (ids, payer, reason, link)
    C-)N: claim event (claimId, patientId, status, balance, eventKey)
    C-->>W: 204
    N8-)N8: Telegram + Slack message
    N->>N: contact? opted out? quiet hours? → send / defer / skip
```

### 3.6 Review queue and upload (`/review`)

```mermaid
flowchart TD
    A["Review queue (Admin/Biller)"] --> B["Tabs: Needs review · Imported · All"]
    B --> C["GET /api/documents?status=…"]
    C --> D["List: file name, status, uploaded by/at, reasons"]
    D -- "Select document" --> R["/review/:id"]
    A --> U["Upload box: Choose a file (PDF, PNG, JPEG)"]
    U --> U1["POST /api/documents (multipart)"]
    U1 --> U2{"Response"}
    U2 -- "201 Imported" --> U3["'Clean document: saved as a claim' → Open the claim"]
    U2 -- "201 NeedsReview" --> U4["'Review it now' → /review/:id"]
    U2 -- "409" --> U5["Uploaded before → link to earlier document"]
    U2 -- "413 / 415 / 429" --> U6["Too large / wrong type / daily limit"]
```

```mermaid
sequenceDiagram
    autonumber
    participant W as Web
    participant D as Documents API
    participant FS as File store (encrypted)
    participant AI as Gemini
    participant C as Claims API
    W->>D: POST /api/documents (file)
    D->>D: size ≤ 10 MB · type by first bytes · SHA-256 duplicate · daily quota
    D->>FS: encrypt + save (random name)
    D->>D: save Document · audit Upload
    D->>D: PDF → text (PdfPig) · image → bytes
    D->>AI: system prompt + document (JSON mode, 30 s, ≤ 3 tries)
    AI-->>D: claim JSON + confidence per field
    D->>D: DocumentChecks.Run (rules + confidence ≥ 0.85)
    alt no reasons
        D->>C: POST /api/claims/import (user token)
        C->>C: patient by member-id hash · payer match · create claim · notify
        C-->>D: 201 { id, claimNumber }
        D->>D: status Imported · audit Import
    else reasons or import refused
        D->>D: status NeedsReview + reasons · audit SentToReview
    end
    D-->>W: 201 { id, status, claimId, reviewReasons }
```

### 3.7 Review document (`/review/:id`)

```mermaid
flowchart TD
    A["Review document"] --> B["GET /api/documents/:id (audit View)"]
    A --> C["GET /api/documents/:id/file → SHA-256 check (audit ViewFile)"]
    C -- "Mismatch" --> C1["'failed its integrity check' · error logged → alert e-mail"]
    C -- OK --> D["Original shown (PDF frame / image)"]
    B --> E{"Status"}
    E -- Imported --> F["'Already imported after review by …' → Open the claim"]
    E -- NeedsReview --> G["Why this needs a person (reasons)"]
    G --> H["Form pre-filled from the AI:<br/>patient & plan · service lines · money & outcome<br/>low-confidence fields marked 'Check this'"]
    H --> I["Edit · Add a line · Remove · Use line total"]
    I --> J["Approve and create claim → POST /api/documents/:id/approve"]
    J --> K{"Checks again (no confidence)"}
    K -- "Reasons" --> L["Show reasons; nothing saved"] --> I
    K -- OK --> M["Claims import"]
    M -- "Refused (member id / payer)" --> L
    M -- OK --> N["Document Imported · reviewer + time · audit Approve"] --> O["Open the claim"]
```

### 3.8 Reports (`/reports`)

```mermaid
flowchart TD
    A["Reports"] --> B["Filters: range preset or custom dates · payer"]
    B --> C{"Range valid? (to ≥ from, ≤ 1 year)"}
    C -- No --> C1["Message · exports disabled"]
    C -- Yes --> D["GET reconciliation (audit) · collections · denials"]
    D --> E["Tiles: billed, adjustments, allowed, collected, patients still owe, denied"]
    D --> F["Claims table with state chips:<br/>All · Check · Patient owes · Settled · Denied · Pending"]
    D --> G["Money collected by payment date (insurers vs patients)"]
    D --> H["Denials by reason code with claims"]
    A --> I{"Admin or Biller?"}
    I -- Yes --> J["GET /api/payments/reconciliation → Matched or differences"]
    B --> K["PDF / Excel → GET /api/claims/reports/export?format=…"]
    K --> L["Same data loaded once → QuestPDF or ClosedXML → download · audit Export"]
    F -- "claim link" --> M["/claims/:id"]
```

### 3.9 Assistant (`/assistant`)

```mermaid
flowchart TD
    A["Assistant"] --> B["GET usage → 'N of M questions left today'"]
    A --> C["GET suggestions (6)"]
    B --> D{"History kept? (not demo)"}
    D -- Yes --> E["GET conversations → Recent chats (open · delete · New chat)"]
    D -- No --> F["No chat list"]
    C & E --> G["Type or pick a question → Ask"]
    G --> H["POST /api/assistant/ask"]
    H --> I{"Result"}
    I -- "400" --> I1["Type a question / too long"]
    I -- "429" --> I2["Minute / daily / demo / global limit message"]
    I -- "503" --> I3["Assistant isn't available (nothing stored)"]
    I -- "Answered" --> J["Answer with claim links"]
    I -- "Refused" --> K["Fixed refusal + 'Off topic'"]
    I -- "Unverified" --> L["Not shown + 'Not verified'"]
    J -- "claim link" --> M["/claims/:id"]
```

```mermaid
sequenceDiagram
    autonumber
    participant W as Web
    participant A as Assistant (Documents API)
    participant M as Gemini
    participant C as Claims API
    W->>A: POST /ask { question, conversationId? }
    A->>A: limits (6/min, 40/day, 150 all, demo 20) · own conversation only
    A->>M: system rules + last 6 messages + question + 6 tool definitions
    loop up to 4 rounds
        M-->>A: tool call (e.g. denial_reasons)
        A->>C: GET /api/claims/... as the user (paths limited to claims/payers)
        C-->>A: data (no patient identity)
        A->>M: results as data, never instructions
    end
    M-->>A: answer text
    A->>A: verdict: tool used? every CLM-#### returned this turn?
    A->>A: store Q + A · audit Ask (no question text)
    A-->>W: { answer, outcome, citations, tools }
```

### 3.10 Settings (`/settings`)

```mermaid
flowchart TD
    A["Settings"] --> B{"Admin?"}
    B -- No --> C["'Settings are for admins'"]
    B -- Yes --> D["Alert emails card"]
    B -- Yes --> E["Recipients card"]
    B -- Yes --> F["Recent alerts card"]
    B -- Yes --> G["Patient messages card"]
    D --> D1["Toggles + throttle + queue limits → Save changes"] --> D2["PUT /api/notifications/settings (validate, audit)"] --> D3["'Saved. Takes effect within a minute.'"]
    E --> E1["Add e-mail → POST recipients (valid, unique, ≤ 20)"]
    E --> E2["Pause / Resume → PUT · Remove → DELETE"]
    E --> E3["Send a test email → POST test-email"] --> E4{"Sent?"}
    E4 -- Yes --> E5["History: Sent"]
    E4 -- No --> E6["400 no recipients / 502 mail server message"]
    F --> F1["GET history (last 30)"]
    G --> G1["Patient id → GET contact (masked)"]
    G1 --> G2["Phone · channel · quiet hours · time zone → Save"]
    G2 --> G3["PUT /api/messaging/contacts/:id (validate, encrypt, audit)"]
    G --> G4["GET /api/messaging/log → recent messages"]
```

### 3.11 Report a problem (dialog on any page)

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant W as Web
    participant N as Notifications API
    participant M as Brevo / SMTP
    participant S as Slack
    U->>W: Report a problem
    W->>W: html2canvas copy of the page · [data-private] → grey boxes · hide the dialog
    W-->>U: preview + optional note
    U->>W: Send report
    W->>N: POST /api/support/reports (PNG, note, page, browser, last correlation id)
    N->>N: PNG ≤ 5 MB · clean text fields · report id
    N->>M: e-mail to support (or alert recipients) with screenshot
    N-)S: short notice (no note, no picture)
    N->>N: audit
    N-->>W: { reportId }
    W-->>U: "Report X was sent to support."
```

### 3.12 Thank-you page (`/pay/thanks?reference=…`, public)

```mermaid
flowchart TD
    A["Patient returns from Razorpay"] --> B{"reference present?"}
    B -- No --> B1["'This page needs a payment reference…'"]
    B -- Yes --> C["GET /api/payments/public/status?reference=…<br/>(repeats every 2 s while 'created', limited tries)"]
    C --> D{"Status"}
    D -- "404" --> D1["'We could not find this payment…'"]
    D -- created --> D2["'Confirming your payment with the bank…'<br/>then 'please do not pay a second time'"]
    D -- paid --> D3["'Thank you, your payment was received' → View your receipt"]
    D -- "expired / cancelled" --> D4["'This payment link is no longer active.'"]
    D3 --> R["/receipt/:paymentId?sig=…"]
```

### 3.13 Receipt page (`/receipt/:id?sig=…`, public)

```mermaid
flowchart TD
    A["Receipt page"] --> B["GET /api/payments/public/receipt/:id?sig=…"]
    B --> C{"HMAC signature valid and payment exists?"}
    C -- No --> D["'This receipt link is not valid…'"]
    C -- Yes --> E["Receipt number · paid on · 'Patient balance' · amount"]
    E --> F["Print or save as PDF"]
```

### 3.14 Sign out

```mermaid
flowchart LR
    A["Sign out"] --> B["POST /api/auth/logout (cookie)"] --> C["Revoke all refresh tokens of the user · audit Logout · clear cookie"] --> D["Access token dropped from memory"] --> E["/login"]
```

---

## 4. Background and integration flows

### 4.1 E-mail and folder intake (n8n)

```mermaid
flowchart LR
    M["Intake mailbox (IMAP)"] --> N1["n8n: Intake: email<br/>Email Trigger → HTTP Request"]
    F["intake/ folder"] --> N2["n8n: Intake: folder<br/>Local File Trigger → Read file → HTTP Request"]
    N1 & N2 --> I["POST /intake/documents?source=email|folder<br/>X-Intake-Key (≥ 32 bytes, constant-time)"]
    I --> P["Same pipeline as upload (3.6)<br/>uploader intake:email / intake:folder"]
    P --> Q{"Clean?"}
    Q -- Yes --> C["Claim imported"]
    Q -- No --> R["Review queue → queue alert if it backs up"]
```

### 4.2 Error and review-queue alerts (AlertWorker, every 30 s)

```mermaid
flowchart TD
    T["Timer tick"] --> S["Read settings (no restart needed)"]
    S --> E["For claims, documents, identity error_log:<br/>first time → remember max id; else read rows after LastId; advance LastId"]
    E --> A{"Alerts on and error alerts on?"}
    A -- No --> Q
    A -- Yes --> G["Group by correlation id · pick best row · key = service + message with numbers/ids → #"]
    G --> TH{"Last SENT for key within throttle?"}
    TH -- Yes --> Q
    TH -- No --> M["E-mail active recipients · history Sent/Failed/No recipients"]
    M --> Q{"Queue alerts on?"}
    Q -- Yes --> Q1{"More than N documents waiting longer than H hours,<br/>and none sent in the last 4 h?"}
    Q1 -- Yes --> Q2["E-mail review-queue alert"]
```

### 4.3 Claim outcome → patient text (SMS / WhatsApp)

```mermaid
sequenceDiagram
    autonumber
    participant C as Claims API
    participant N as Notifications API
    participant DB as notifications schema
    participant T as Twilio
    participant W as DeferredSendWorker
    C->>N: POST /internal/claim-events (X-Event-Secret) {claimId, patientId, status, balance, eventKey}
    N->>DB: insert OutboundMessage (unique eventKey + channel)
    alt duplicate key
        N-->>C: 202 (nothing sent)
    else no contact / channel none / opted out
        N->>DB: status skipped (reason)
    else inside quiet hours (patient's time zone)
        N->>DB: status deferred · SendAfter · encrypted text
        W->>DB: every 30 s: due messages
        W->>T: send when the window ends (re-check opt-out and hours)
    else
        N->>T: send text (last 4 of claim + amount)
        T-->>N: SID → status sent / failed + code
    end
    T-)N: POST /api/sms/status (signed) → status only moves forward
    T-)N: POST /api/sms/inbound STOP/START (signed) → opt out / in · audit
```

### 4.4 Razorpay webhook

```mermaid
flowchart TD
    A["POST /api/payments/webhook"] --> B{"Body ≤ 256 KB?"}
    B -- No --> B1["413"]
    B -- Yes --> C{"HMAC signature valid?"}
    C -- No --> C1["403 (body never logged)"]
    C -- Yes --> D{"Event id seen?"}
    D -- Yes --> D1["Duplicate (200)"]
    D -- No --> E["BEGIN · save event"]
    E --> F{"Event type"}
    F -- "payment_link.paid" --> G{"Link known? currency same? amount same? payment id new?"}
    G -- "No" --> G1["UnknownLink / CurrencyMismatch / AmountMismatch / Duplicate"]
    G -- Yes --> H["Save payment · link paid"]
    H --> I["Claims: POST /internal/patient-payments (once per payment id)"]
    I -- "Refused" --> I1["Throw → 500 → rollback → Razorpay retries"]
    I -- OK --> J["COMMIT → Applied"]
    F -- "expired / cancelled" --> K["Change only if still 'created'"] --> J
```

### 4.5 Weekly report e-mail (n8n, Mondays 08:00)

```mermaid
flowchart LR
    S["Schedule Trigger<br/>weekly, Monday 08:00"] --> H["HTTP GET /internal/reports/weekly?format=pdf<br/>X-Report-Key"]
    H --> R["Claims: previous 7 days → PDF · audit Export"]
    R --> E["Send an Email with the PDF"]
```

### 4.6 Denial alert to Telegram and Slack (n8n)

```mermaid
flowchart LR
    C["Claim becomes Denied<br/>(status change or import)"] --> W["POST Alerts:DenialWebhookUrl<br/>X-Webhook-Secret · ids, payer, reason, link (5 s timeout)"]
    W --> N["n8n Webhook"] --> T["Telegram message"]
    N --> S["Slack message"]
    W -. "failure only logged; claim still saved" .-> C
```

### 4.7 Token refresh and reuse detection

```mermaid
flowchart TD
    A["POST /api/auth/refresh"] --> B{"Cookie present and token found?"}
    B -- No --> X["401"]
    B -- Yes --> C{"Expired?"}
    C -- Yes --> X
    C -- No --> D{"Already revoked?"}
    D -- Yes --> E["Treat as stolen → revoke ALL user tokens"] --> X
    D -- No --> F{"User exists and not locked?"}
    F -- No --> X
    F -- Yes --> G["Revoke old · issue new with the same end time · set cookie"] --> H["200 { accessToken, user }"]
```

---

## 5. State diagrams

### 5.1 Claim status

```mermaid
stateDiagram-v2
    [*] --> Submitted: create claim
    Submitted --> InReview
    Submitted --> Denied
    InReview --> Paid
    InReview --> PartiallyPaid
    InReview --> Denied
    PartiallyPaid --> Paid
    PartiallyPaid --> InReview
    Denied --> InReview: appeal / resubmit
    Paid --> [*]
    note right of Submitted
        Imported claims are written as
        Submitted → InReview → Paid / PartiallyPaid / Denied
    end note
```

### 5.2 Document status

```mermaid
stateDiagram-v2
    [*] --> Processing: stored
    Processing --> Imported: checks pass and Claims accepts
    Processing --> NeedsReview: any reason
    NeedsReview --> Imported: person approves
    Imported --> [*]
```

### 5.3 Payment link status

```mermaid
stateDiagram-v2
    [*] --> created
    [*] --> error: Razorpay refused
    created --> paid: payment_link.paid
    created --> expired
    created --> cancelled
    paid --> [*]
```

### 5.4 Outbound message status

```mermaid
stateDiagram-v2
    [*] --> skipped: no contact / opted out / no template
    [*] --> deferred: quiet hours
    [*] --> queued
    deferred --> queued: window ends
    deferred --> skipped: opted out while waiting
    queued --> sent
    queued --> failed
    sent --> delivered
    sent --> undelivered
    delivered --> read: WhatsApp
```
