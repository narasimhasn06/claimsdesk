# Measured results, final build

Measured on 2026-12-06 on the final build and the live site. `tests/eval/results.md` holds the per-document table of the latest evaluation run; the evaluation test rewrites that file on every run, so these figures are kept here.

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
