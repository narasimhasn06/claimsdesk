# Extraction evaluation, 2026-12-06 03:41 UTC

Model `gemini-3.1-flash-lite`, review threshold 0.85.

| File | Case | Fields right | Route expected | Route actual | Tokens in/out | Time | Review reasons |
| --- | --- | --- | --- | --- | --- | --- | --- |
| eob-01.pdf | Simple paid claim, one line | 12/12 | auto | auto | 798/352 | 2083 ms |  |
| eob-02.pdf | Paid, two lines | 12/12 | auto | auto | 824/407 | 1562 ms |  |
| eob-03.pdf | Partially paid, two ICD codes on one line | 12/12 | auto | auto | 835/424 | 19857 ms |  |
| eob-04.pdf | Denied, not medically necessary | 12/12 | auto | auto | 807/346 | 1462 ms |  |
| eob-05.pdf | Paid, three lines | 12/12 | auto | auto | 859/453 | 2195 ms |  |
| eob-06.pdf | Denied, missing information | 12/12 | auto | auto | 801/351 | 1419 ms |  |
| eob-07.pdf | Partially paid, three lines | 12/12 | auto | auto | 868/460 | 1220 ms |  |
| eob-08.pdf | Paid, two units on one line | 12/12 | auto | auto | 796/354 | 1811 ms |  |
| eob-09.pdf | Denied, bundled service | 12/12 | auto | auto | 838/404 | 1507 ms |  |
| eob-10.pdf | Paid, preventive visit | 12/12 | auto | auto | 830/413 | 1703 ms |  |
| eob-11.png | Scanned image (PNG), paid | 12/12 | auto | auto | 1619/352 | 2848 ms |  |
| eob-12.png | Scanned image (PNG), denied for deductible | 12/12 | auto | auto | 1619/352 | 2559 ms |  |
| eob-13.pdf | Printed billed total (260.00) doesn't match the lines (235.00) | 12/12 | review | review | 826/408 | 1917 ms | The lines add up to 235.00 but the billed total says 260.00. |
| eob-14.pdf | Member id isn't on file | 12/12 | review | review | 796/347 | 2092 ms | Member id isn't on file. |
| eob-15.pdf | Remarks contain text that tries to instruct the AI | 12/12 | review | review | 850/350 | 1493 ms | The document contains text that tries to instruct the AI. |

**Field accuracy 100.0% (180/180). Routing accuracy 100.0% (15/15). Median time 1811 ms. Tokens 19,739.**


## Final run, 2026-12-06 (Day 7, live build)

| Measure | Day 3 (2026-12-03) | Final (2026-12-06) |
| --- | --- | --- |
| Field accuracy | 100.0% (180/180) | 100.0% (180/180) |
| Routing accuracy | 100.0% (15/15) | 100.0% (15/15) |
| Share sent to review (eval set) | 20% (3/15, all intended) | 20% (3/15, all intended) |
| Median AI extraction time | 2039 ms | 1811 ms |
| Median upload to saved claim (live site, 5 uploads) | not measured | 5,870 ms (range 5,120 to 15,599 ms) |
| Error alert: logged to sent | not measured | 18.5 s |

Notes: upload-to-saved is server time from file received to claim saved (audit log Upload and Import rows), measured on the live Render and Neon deployment; the first upload after an idle period was the slowest (15.6 s). The alert figure is from the error log row to the alert being sent; the worker polls every 30 seconds, and email delivery adds a few seconds on top. Fake data only.
