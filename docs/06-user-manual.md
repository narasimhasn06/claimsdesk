# ClaimsDesk: User Manual

| Item | Value |
|---|---|
| Document | 06 of 07 in `docs/` |
| For | Billing office staff (Admin, Biller, Viewer) and the people who run the system |
| Web address (demo) | https://claimsdesk.narasimhasn.com |
| Related | [Flow diagrams](07-system-flow-diagrams.md), [Requirements](01-requirements-use-cases.md) |

> ClaimsDesk uses fake data only. Never enter real patient details in the demo.

---

## 1. What ClaimsDesk does

ClaimsDesk reads insurance documents (explanations of benefits, or EOBs) for you. You upload a PDF or a photo, the AI fills in the claim, and the system checks the numbers. Clean documents become claims straight away; anything doubtful waits in a review queue for a person. You can then track claims, see reports, message patients, take patient payments and ask an assistant questions about your claims.

## 2. Who can do what

| Task | Admin | Biller | Viewer |
|---|:-:|:-:|:-:|
| Dashboard, Claims list, Reports, Assistant | ✓ | ✓ | ✓ |
| See patient name, date of birth, member ID | ✓ | ✓ | — |
| Upload documents, review queue | ✓ | ✓ | — |
| Change a claim's status | ✓ | ✓ | — |
| Create a patient payment link, see receipts | ✓ | ✓ | — |
| Payment ledger check on Reports | ✓ | ✓ | — |
| Alert e-mail settings and recipients | ✓ | — | — |
| Patient message settings (SMS / WhatsApp) | ✓ | — | — |
| Report a problem | ✓ | ✓ | ✓ |

Admins and Billers must use **two-step sign-in** (a code from an authenticator app on your phone). Viewers sign in with a password only.

## 3. Getting started

### 3.1 Signing in
1. Open ClaimsDesk. You see the **Sign in** box.
2. Enter your **Email** and **Password** and select **Sign in**.
3. Viewers go straight to the Dashboard. Admins and Billers continue below.

**First time as Admin or Biller (set up two-step sign-in):**
1. Install an authenticator app (Microsoft Authenticator, Google Authenticator or similar).
2. Scan the QR code on screen with the app. If you can't scan, type the key shown under "Can't scan? Enter this key".
3. Type the 6-digit code the app shows and select **Verify**.
4. ClaimsDesk shows **8 recovery codes**. Write them down or store them safely. Each one works once if you lose your phone.
5. Select **I've saved them**.

**Every time after that:** enter the 6-digit code from the app, or one recovery code, and select **Verify**.

**Trying the demo:** select **Try the demo (read-only)**. You are signed in as a Viewer. You can look around but not change anything.

### 3.2 If sign-in fails
| Message | What to do |
|---|---|
| Invalid email or password, or the account is locked. | Check your details. After 5 wrong tries the account is locked for 15 minutes. |
| That code didn't work. Check the time on your phone is set automatically and try again. | Turn on automatic date and time on your phone and use the newest code. |
| This sign-in has expired or the account is locked. Start again. | You took more than 5 minutes between the password and the code. Sign in again. |
| Too many requests (429) | Wait a minute and try again. |

### 3.3 The screen layout
- **Left menu (desktop)** or **bottom bar (phone):** Dashboard, Claims, Reports, Assistant, Review (Admin/Biller), Settings.
- **Top bar:** "Fake demo data only" badge, theme selector (System, Light, Dark), your name and role, **Report a problem**, **Sign out**.
- You stay signed in while you work. A session ends after 8 hours at most, or when you select **Sign out** (which signs you out on every device).

## 4. Dashboard

The Dashboard gives you the picture at a glance.

- **Tiles:** number of Claims, total Billed, total Paid, money Collected in the last 30 days, and (Admin/Biller) documents **Waiting for review**. Select a tile to jump to the related page.
- **Charts:**
  - Claims by status
  - Top denial reasons (codes such as CO-16 are grouped however they were written)
  - Billed vs paid by payer
  - Claims received per day (last 14 days)
  - Collections by day (last 30 days, insurers and patients)
  - Collected by payer (last 30 days)

## 5. Claims

### 5.1 Finding a claim
1. Select **Claims**.
2. Use any of these:
   - **Search** by claim number (for example `CLM-2026-01001`, or part of it).
   - **Payer** list: one payer or All payers.
   - **Status** chips: All, Submitted, In review, Paid, Partly paid, Denied.
3. Use **Previous** / **Next** to page through (20 claims a page, newest service date first).
4. If nothing matches, select **Clear filters**.

Your filters stay in the web address, so you can bookmark or share a filtered list.

### 5.2 Reading a claim
Select a claim number. You see:
- **Billed, Allowed, Paid** and **Denial reason**, the patient balance, and a "Patient paid in full" chip when the patient has paid everything.
- **Patient** (Admin/Biller only): name, date of birth, member ID. Viewers see "Patient details are hidden for your role."
- **Status history:** every change, who made it, when, and any note.
- **Service lines:** line number, CPT code, ICD-10 codes, units and charge per unit.

### 5.3 Changing a claim's status (Admin, Biller)
1. On the claim, find **Change status**.
2. Choose the new status. Only the moves that make sense are offered:

| From | You can move to |
|---|---|
| Submitted | In review, Denied |
| In review | Paid, Partly paid, Denied |
| Partly paid | Paid, In review |
| Denied | In review (appeal or resubmit) |
| Paid | — (final) |

3. Fill in what the status needs:
   - **Paid / Partly paid:** Allowed amount and Paid amount (paid can't be more than allowed; allowed can't be more than billed).
   - **Denied:** Denial reason, for example `CO-16 Missing information`.
   - **Note** (optional, up to 500 characters).
4. Select **Save status**.

What happens next: the change is added to the history and the audit log. A denial can alert the team in Telegram/Slack. If the patient has a message channel set up, they get a text (see section 9).

If you see "Someone else changed this claim. Reload it and try again.", a colleague saved first. Reload the page and repeat your change.

## 6. Documents and the review queue (Admin, Biller)

### 6.1 Uploading a document
1. Select **Review**.
2. Select **Choose a file** and pick a **PDF, PNG or JPEG** of up to **10 MB**.
3. Wait a few seconds while the AI reads it.
4. You see one of these:
   - **"Clean document: saved as a claim."** Select **Open the claim** to see it.
   - **Needs review.** Select **Review it now**.
   - An error, for example "Only PDF, PNG and JPEG files are accepted." or "This file was uploaded before." (with a link to the earlier one).

Documents can also arrive automatically from the intake e-mail inbox or the watched intake folder; they appear in the same queue.

### 6.2 Why a document needs a person
Common reasons shown under **Why this needs a person**:
- Member id, patient name or date of service is missing; the date of service is in the future.
- A CPT or ICD-10 code isn't valid, or a line has no units or charge.
- "The lines add up to X but the billed total says Y."
- The status doesn't match the amounts (for example Denied but a payment is shown).
- "Low AI confidence on …" for any field the AI wasn't sure about.
- "The document contains text that tries to instruct the AI."
- The PDF has no readable text (a scan), or the AI didn't answer.
- No patient on file with that member id, or the payer doesn't match the patient's plan.

### 6.3 Reviewing and approving
1. In **Review**, the **Needs review** tab lists waiting documents (use **Imported** or **All** to see others). Select one.
2. The **original document** is on the left; the fields the AI read are on the right. Fields marked **Check this** had low confidence.
3. Correct as needed:
   - **Patient and plan:** first name, last name, date of birth, member ID, payer, date of service.
   - **Service lines:** CPT, ICD-10 codes (comma separated), units, charge per unit. Use **Add a line** / **Remove**.
   - **Money and outcome:** status (Paid, Partly paid, Denied), denial reason, billed total, allowed, paid. **Use line total** fills the billed total from the lines.
4. Select **Approve and create claim**.
5. If something still doesn't add up, the reasons are listed and nothing is saved. Fix them and approve again.

## 7. Reports

1. Select **Reports**.
2. Choose a **Range** (Last 7 days, Last 30 days, Last 90 days, This month, Custom dates) and a **Payer**.
3. Read the page:
   - **Tiles:** Billed (with claim count), Contract adjustments (billed minus allowed on paid claims), Allowed, Collected (insurer and patients), Patients still owe, and Denied, not collected (with the amount still pending).
   - **Claims table** with a state for each claim. Filter with the chips:

| State | Meaning |
|---|---|
| Settled | Fully collected |
| Patient owes | The patient still has a balance |
| Check | Something is missing or doesn't add up (for example paid with no allowed amount, or overpaid) |
| Denied | Denied by the payer |
| Pending | Submitted or in review |

   - **Money collected, by payment date:** insurers and patients per day.
   - **Denials in the range, by reason code**, with the claims behind each reason.
   - **Payment ledgers** (Admin/Biller): shows **Matched** when the payment records and the claims agree, or lists each difference.
4. Select **PDF** or **Excel** to download the same report. The PDF has charts and up to 500 claims; the Excel file has four sheets (Summary, Claims, Collections, Denials) and up to 5,000 claims.

Rules: a range can be at most one year, and "To" can't be before "From". On the local setup, a PDF of the previous week is also e-mailed every Monday at 08:00.

## 8. Patient payments (Admin, Biller)

### 8.1 Sending a payment link
1. Open a claim with a patient balance (Paid or Partly paid, with an amount the patient owes).
2. In **Patient payment**, select **Send payment link**. The amount is always the balance from the claim.
3. The link appears in the list. Select **Open** to view it or **Copy link** to copy it and send it to the patient. If the patient has a message channel, they also get it by text.
4. Creating again for the same balance reuses the open link.

### 8.2 After the patient pays
- The patient pays on Razorpay's page and lands on a **Thank you** page with a **View your receipt** link.
- The claim's patient paid amount and balance update automatically. When the balance reaches zero you see **Paid in full**.
- **Receipts** appear under the payment card; select **Open receipt** to view or print one.

> Note: a claim's status follows the insurer. A claim can show "Partly paid" (the insurer paid part) while its patient payment shows "Paid in full".

### 8.3 What the patient sees
| Page | Shows |
|---|---|
| Thank you | "Thank you, your payment was received", or "Confirming your payment with the bank. Please keep this page open.", or "This payment link is no longer active." |
| Receipt | Receipt number, paid on, "Patient balance", amount, and **Print or save as PDF** |

## 9. Patient messages (Admin)

Patients can get a short text when their claim is paid, partly paid or denied, and when a payment link is sent. Texts contain only the last four characters of the claim number and an amount, never names or diagnoses.

**Set up a patient:**
1. Go to **Settings → Patient messages**.
2. Enter the **Patient id**, **Phone number** in international format (for example `+919876543210`) and the **Channel**: Text message (SMS), WhatsApp, or No messages.
3. Optional **Quiet hours**: From and To (0–23) and a **Time zone** (for example `Asia/Kolkata`). Messages that fall inside quiet hours wait until they end.
4. Select **Save**. The number is shown masked.

**Opt-out:** if the patient replies STOP, they show as **Opted out (STOP)** and get nothing more. START turns messages back on. Entering a new number clears the opt-out; the same number keeps it.

**Recent messages** lists each message with its kind, channel, claim, status (queued, deferred, sent, delivered, failed, skipped) and any error code.

## 10. Assistant

The assistant answers questions about your claims data. It can only read; it can't change anything, and it never sees patient identities.

1. Select **Assistant**.
2. Pick a suggestion or type a question, then select **Ask** (Enter sends; Shift+Enter makes a new line). Examples:
   - "What are the top denial reasons this month?"
   - "Which claims need a check or have a patient balance?"
   - "How much did we collect in the last 30 days?"
3. Claim numbers in the answer are links. Open the claim before acting on a figure.

| Label | Meaning |
|---|---|
| Off topic | The question wasn't about claims data, so it was refused. |
| Not verified | The answer couldn't be checked against the data, so it isn't shown. Rephrase or open the claim. |

**Limits:** questions up to 500 characters; 6 a minute and 40 a day per person; the demo account has 20 a day shared by all visitors. The page shows "N of M questions left today".

**Chats:** your recent chats are listed on the left. Select one to continue it, its delete button to remove it (you are asked to confirm; this can't be undone), or **New chat**. Only you can see your chats. The demo account keeps no chat list.

## 11. Settings: alert e-mails (Admin)

1. Select **Settings**.
2. **Alert emails:**
   - **Send alert emails** (master switch).
   - **System errors**, with "At most one email per error type every (minutes)" (1–1440).
   - **Review queue backing up**, with "More than (documents)" (0–1000) "waiting longer than (hours)" (1–720).
   - Select **Save changes**. Changes apply within a minute.
3. **Recipients:** type an e-mail and select **Add** (up to 20). Use **Pause** / **Resume** or **Remove**. Select **Send a test email** to check delivery.
4. **Recent alerts:** the last 30 alert e-mails with their result (Sent, Failed, No recipients).

Billers and Viewers see "Settings are for admins".

## 12. Report a problem

1. Select **Report a problem** in the top bar on the page where the problem happened.
2. ClaimsDesk takes a picture of the page. Patient details are covered with grey boxes before anything leaves your browser.
3. Optionally describe what went wrong (don't type patient details).
4. Select **Send report**. You get a report id. Support receives the picture, the page address, your browser and a reference code that helps them find the error.

## 13. Messages you may see

| Message | Meaning |
|---|---|
| A claim can't move from X to Y. | That status change isn't allowed (see 5.3). |
| Allowed can't be more than billed. / Paid can't be more than allowed. | Check the amounts. |
| Files can be up to 10 MB. | Use a smaller file. |
| Only PDF, PNG and JPEG files are accepted. | The file's real type isn't allowed, whatever its name. |
| This file was uploaded before. | Open the earlier document from the link. |
| Today's document limit for this demo is reached. | Try again tomorrow. |
| This file failed its integrity check and can't be shown. | The stored file changed; support has been alerted. |
| This claim has no patient balance. | Nothing to collect from the patient. |
| The assistant isn't available right now. | The AI service is busy; try again in a minute. |

## 14. For administrators: running ClaimsDesk

### 14.1 Run locally
```
copy .env.example .env          # fill in the values (secrets, passwords, keys)
docker compose up -d --build    # Postgres, gateway, 4 services, Mailpit, GreenMail, n8n
cd web && npm install && npm run dev
```
- Web app: the Vite address shown in the terminal. API: http://localhost:8080. E-mail viewer (Mailpit): http://localhost:8025. n8n: http://localhost:5679.
- Import the four workflows from `n8n/` (Intake: email, Intake: folder, Weekly report, Alert: claim denied) and set their credentials.
- Simulate a payment: `scripts/simulate-payment.ps1`. Simulate a STOP reply: `scripts/simulate-stop.ps1`. Check the assistant: `scripts/assistant-smoke.ps1`.

### 14.2 Hosted setup
- Web on Vercel (`web/vercel.json` sends `/api/*` to the API; change it there if the API address changes).
- API on Render, one Docker service in a US region, health check `/health`, kept awake by a ping every 10 minutes.
- Database on Neon Postgres with SSL. E-mail through the Brevo API.
- A push to `main` runs all tests and deploys the API only if they pass.

### 14.3 Housekeeping
- Check `/api/audit/verify` (Admin) to confirm the audit log hasn't been altered.
- Keep at least one alert recipient active.
- The break-glass Admin account is locked; unlocking it is an emergency step and is audited.
- See `docs/hipaa/` for the safeguard checklist, risk analysis, vendor register, incident response and retention.
