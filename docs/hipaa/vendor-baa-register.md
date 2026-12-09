# Vendor and BAA register

Today ClaimsDesk handles **fake data only**, so no business associate agreement (BAA) is signed with any vendor. Before any real patient data, each vendor that would store, process or transmit it needs a signed BAA on a plan that offers one. Confirm plan and terms with the vendor; this table does not assume either.

| Vendor | Role | Data it touches today | BAA today | Before real data |
|---|---|---|---|---|
| Neon | Postgres database | All app data, fake | None | Confirm a plan with a BAA; keep encrypted fields |
| Render | API hosting (Oregon) | Requests and responses, fake | None | Paid plan with a BAA, or move to hosting that signs one |
| Vercel | Web hosting and proxy | Page assets; API requests pass through the rewrite | None | Plan with a BAA, or serve the web app elsewhere |
| Google (Gemini) | AI extraction and the staff assistant | Fake documents. For the assistant: the staff question, claim numbers, amounts, CPT codes, payer names, denial reasons and status dates. Never patient name, date of birth, member id or diagnosis codes | None; the free tier is for fake data only | Paid plan or a Google Cloud service covered by a BAA |
| Brevo | Alert and support email | Alert text with ids, support screenshots (masked), fake | None | BAA, or keep patient data out of all emails (current rule) |
| Slack | Support and denial alerts | Ids and counts only | None | No patient data in Slack; BAA if that ever changes |
| Telegram | Denial alerts (local n8n only) | Ids and counts only | None | Same rule; consider dropping it for real data |
| Twilio | SMS and WhatsApp (sandbox) to patients | Patient phone number (encrypted in our database) and a short text with the last 4 of the claim number and an amount; no name, diagnosis or payer. Trial account, fake numbers only | None | BAA on a plan that offers one before real data; keep the minimum-necessary text |
| GitHub | Source code and CI | Code and fake test data | None | No real data in the repo |
| Razorpay | payment links | test mode only, fake data only | no BAA | review before any live use |

Rule that applies to every row: no patient names, dates of birth, member ids or document text in logs, alerts, screenshots or chat messages.
