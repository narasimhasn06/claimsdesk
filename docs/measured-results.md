# Measured results

## Phase 1 (measured 2026-12-06)

Measured on 2026-12-06 on the Phase 1 build and the live site. `tests/eval/results.md` holds the per-document table of the latest evaluation run; the evaluation test rewrites that file on every run, so these figures are kept here.

| Measure | Result |
| --- | --- |
| Field accuracy (15 documents, 180 fields) | 100.0% (180/180) |
| Routing accuracy (auto vs review) | 100.0% (15/15) |
| Share sent to review | 20% (3 of 15, all intended) |
| Median AI extraction time | 1,811 ms (2,039 ms on the first run, 2026-12-03) |
| Median upload to saved claim, live site | 5,870 ms (5 uploads, range 5,120 to 15,599 ms) |
| Error alert sent after the error is logged | 18.5 s (worker checks every 30 s) |
| Automated tests | 68 passing across four test projects |

Notes:
- The evaluation set is 15 generated fake documents (clean PDFs, two scanned images, a totals mismatch, an unknown member, a prompt-injection attempt). It shows the pipeline works on clean and deliberately tricky input, not that it would reach 100% on messy real scans.
- Upload to saved is server time from file received to claim saved: AI call, checks, encryption and database write. Read from the audit log timestamps, not by stopwatch.
- AI timings vary by a few hundred milliseconds between runs.

## Phase 2 (measured 2026-12-10)

| Measure | Result |
| --- | --- |
| AI assistant evaluation (10 billing questions answered with cited claim ids, 5 off-topic questions refused) | 15/15 (`tests/eval/assistant-results.md`) |
| Live test payment (Razorpay test mode, INR) | Applied to the claim once through the signed webhook; a replayed webhook is ignored as a duplicate |
| Automated tests | 248 .NET tests plus 5 Playwright end-to-end tests, run in CI on every push |
| Databases the Claims service is tested on in CI | 3: Postgres 17, SQL Server 2022, MySQL 8.4 |
| CI pipeline | 7 jobs: api, api-sqlserver, api-mysql, web, e2e, secrets, deploy |
| OWASP ZAP baseline scan, web and API | 0 failures, 8 reviewed and accepted warnings each (`docs/security/zap-day17.md`) |
| Sign-in limit, live through Vercel | 5 wrong passwords get 401, the next attempt gets 429 |
| Secret scan of the full git history (gitleaks) | No leaks |

Notes:
- The assistant evaluation runs against the seeded fake claims with a live Gemini key; CI skips it because it needs the key.
- Phase 1 figures above were not re-measured in Phase 2: extraction code and prompts did not change.
